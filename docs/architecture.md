# Architecture — EricksonLopez.Xml.Validation

> **Package:** `EricksonLopez.Xml.Validation` (`net10.0`) | **Dependencies:** `EricksonLopez.Result`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`

This document presents the AST-verified architecture of `EricksonLopez.Xml.Validation` using Mermaid 12 diagrams compliant with GitHub and Starlight parsers. For design rationale and system invariants, see [`architecture-guide.md`](architecture-guide.md) and [`showcase/functional-map.md`](showcase/functional-map.md).

---

## 1. Package & Layer Topology

```mermaid
flowchart TD
    Consumer["Consumer App / Showcase (net10.0)"] --> PubApi["EricksonLopez.Xml.Validation (src)"]
    PubApi --> ResultPkg["EricksonLopez.Result (4.0.0)"]
    PubApi --> MsDi["Microsoft.Extensions.DependencyInjection.Abstractions"]
    PubApi --> MsLog["Microsoft.Extensions.Logging.Abstractions"]
    PubApi --> MsOpt["Microsoft.Extensions.Options"]
    PubApi --> BclXml["System.Xml.XmlReader & System.Xml.Schema.XmlSchemaSet"]
```

---

## 2. End-to-End Archetype I Execution Pipeline

```mermaid
flowchart LR
    Startup["Host Startup / RegisterSchema / RegisterSchemasFromDirectory"] --> CacheStore["XmlSchemaCache (ConcurrentDictionary)"]
    CacheStore --> Snapshot["IXmlSchemaSetProvider.TryGetSchemaSet()"]
    Snapshot --> Validator["XmlSchemaValidator (Immutable Options Snapshot)"]
    Validator --> Reader["XmlReader (DtdProcessing.Prohibit, XmlResolver=null)"]
    Reader --> ResultOut["Result&lt;bool&gt; (Success / NotFound / Validation)"]
```

---

## 3. Runtime Validation Sequence

```mermaid
sequenceDiagram
    autonumber
    actor Client as "Application / API"
    participant Validator as "XmlSchemaValidator"
    participant Cache as "XmlSchemaCache"
    participant Reader as "XmlReader"
    participant Logger as "ILogger<XmlSchemaValidator>"

    Client->>Validator: "ValidateAsync(stream, targetNamespace, ct)"
    Validator->>Cache: "TryGetSchemaSet(targetNamespace)"
    alt "Schema Not Found"
        Cache-->>Validator: "false"
        Validator->>Logger: "LogSchemaNotRegistered (1001)"
        Validator-->>Client: "Error.NotFound (XmlValidation.SchemaNotRegistered)"
    else "Schema Found"
        Cache-->>Validator: "true (XmlSchemaSet + GlobalElements)"
        Validator->>Reader: "XmlReader.Create(stream, safeSettings)"
        loop "ReadAsync Loop"
            Validator->>Reader: "ReadAsync()"
            Reader-->>Validator: "XmlNodeType / ValidationEventHandler"
        end
        alt "Validation Failed"
            Validator->>Logger: "LogValidationFailed (1002)"
            Validator-->>Client: "Error.Validation (XmlValidation.SchemaViolation)"
        else "Validation Succeeded"
            Validator->>Logger: "LogValidationSucceeded (1003)"
            Validator-->>Client: "Result<bool>.Success(true)"
        end
    end
```

---

## 4. Request Lifecycle State Machine

```mermaid
stateDiagram-v2
    [*] --> Received: "Validate / ValidateAsync"
    Received --> CheckingCache: "Lookup targetNamespace"
    CheckingCache --> MissingSchema: "Not registered"
    MissingSchema --> [*]: "Error.NotFound"
    CheckingCache --> StreamingXml: "Snapshot resolved"
    StreamingXml --> Malformed: "XmlException / Empty span"
    StreamingXml --> Cancelled: "OperationCanceledException"
    StreamingXml --> Evaluating: "EOF reached"
    Malformed --> [*]: "XmlValidation.XmlMalformed"
    Cancelled --> [*]: "Task cancelled"
    Evaluating --> Invalid: "Errors > 0 or TreatWarningsAsErrors"
    Evaluating --> Valid: "Zero blocking errors"
    Invalid --> [*]: "XmlValidation.SchemaViolation"
    Valid --> [*]: "Result<bool>.Success(true)"
```

---

## 5. Structural Contract Model

```mermaid
classDiagram
    class IXmlSchemaCache {
        <<interface>>
        +int Count
        +RegisterSchema(string, string)
        +RegisterSchema(string, Stream)
        +RegisterSchema(string, ReadOnlySpan~byte~)
        +ContainsSchema(string) bool
        +IsRootElementDeclared(string, string, string) bool
        +Clear()
    }
    class IXmlSchemaSetProvider {
        <<interface>>
        +TryGetSchemaSet(string, out XmlSchemaSet, out HashSet) bool
    }
    class XmlSchemaCache {
        +XmlSchemaCache()
    }
    class XmlSchemaCacheExtensions {
        <<static>>
        +RegisterSchemaFile(IXmlSchemaCache, string, string)
        +RegisterSchemasFromDirectory(IXmlSchemaCache, string, string) int
    }
    class IXmlSchemaValidator {
        <<interface>>
        +Validate(string, string) Result~bool~
        +Validate(Stream, string) Result~bool~
        +Validate(ReadOnlySpan~byte~, string) Result~bool~
        +ValidateAsync(Stream, string, CancellationToken) Task~Result~bool~~
    }
    class XmlSchemaValidator {
        +XmlSchemaValidator(IXmlSchemaCache)
        +XmlSchemaValidator(IXmlSchemaCache, XmlValidationOptions, ILogger)
    }
    class XmlValidationOptions {
        +bool IncludeWarnings
        +bool TreatWarningsAsErrors
        +long MaxCharactersInDocument
        +int MaxErrors
        +bool ProcessInlineSchema
    }
    class XmlValidationServiceCollectionExtensions {
        <<static>>
        +AddXmlValidation(IServiceCollection) IServiceCollection
        +AddXmlValidation(IServiceCollection, Action~XmlValidationOptions~) IServiceCollection
    }

    IXmlSchemaCache <|.. XmlSchemaCache
    IXmlSchemaSetProvider <|.. XmlSchemaCache
    XmlSchemaCacheExtensions ..> IXmlSchemaCache : "extends"
    IXmlSchemaValidator <|.. XmlSchemaValidator
    XmlSchemaValidator --> IXmlSchemaCache : "queries snapshot"
    XmlSchemaValidator --> XmlValidationOptions : "snapshots"
    XmlValidationServiceCollectionExtensions ..> XmlSchemaCache : "registers singleton"
    XmlValidationServiceCollectionExtensions ..> XmlSchemaValidator : "registers singleton"
```

---

## 6. Error & Decision Routing Tree

```mermaid
flowchart TD
    Input["Incoming XML Payload"] --> ProviderCheck{"Cache implements IXmlSchemaSetProvider?"}
    ProviderCheck -- "No" --> ThrowContract["Throw InvalidOperationException"]
    ProviderCheck -- "Yes" --> NsCheck{"targetNamespace registered?"}
    NsCheck -- "No" --> RetNotFound["Return XmlValidation.SchemaNotRegistered (404)"]
    NsCheck -- "Yes" --> EmptySpan{"Empty ReadOnlySpan&lt;byte&gt;?"}
    EmptySpan -- "Yes" --> RetMalformed["Return XmlValidation.XmlMalformed (400)"]
    EmptySpan -- "No" --> StreamCheck{"XmlReader parses cleanly?"}
    StreamCheck -- "XmlException / DTD" --> RetMalformed
    StreamCheck -- "OperationCanceledException" --> ThrowCancel["Propagate OperationCanceledException"]
    StreamCheck -- "EOF" --> ErrorEval{"Errors > 0 or TreatWarningsAsErrors?"}
    ErrorEval -- "Yes" --> RetViolation["Return XmlValidation.SchemaViolation (422)"]
    ErrorEval -- "No" --> RetSuccess["Return Result&lt;bool&gt;.Success(true) (200)"]
```
