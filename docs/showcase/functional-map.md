# Functional Map & Invariant Model — EricksonLopez.Xml.Validation

> **Package:** `EricksonLopez.Xml.Validation` | **Architectural Archetype:** Archetype I (Functional Primitives & Compile/Runtime Validation Engine)
> **Source Authority:** [`api-inventory.md`](api-inventory.md)

This functional map models the end-to-end validation lifecycle of `EricksonLopez.Xml.Validation` under **Archetype I**, defining the five formal invariant axes, stage-by-stage transition contracts, and AST-grounded Mermaid 12 diagrams.

---

## 1. End-to-End Archetype I Lifecycle Stages

```mermaid
flowchart LR
    S1["1. Construction / Schema Precompilation & Anti-XXE Guard"] --> S2["2. Immutable Snapshot & Global-Element Index"]
    S2 --> S3["3. Multi-Modal Input Ingestion (string / Stream / ReadOnlySpan&lt;byte&gt; / async Stream)"]
    S3 --> S4["4. Streaming XSD Validation & Warning/Limit Evaluation"]
    S4 --> S5["5. Boundary Result&lt;bool&gt; & Diagnostic Event Mapping"]
    S5 --> S6["6. Deterministic Consumer Pattern Matching"]
```

1. **Stage 1 — Construction / Schema Precompilation & Anti-XXE Guard**: `XmlSchemaCache` or `XmlSchemaCacheExtensions` parses XSD inputs (`string`, `Stream`, `ReadOnlySpan<byte>`, file, or directory) with `DtdProcessing.Prohibit` and `XmlResolver = null`, strips leading UTF-8 BOM (`U+FEFF`) on strings, compiles `XmlSchemaSet`, and constructs an immutable `XmlValidationOptions` snapshot inside `XmlSchemaValidator`.
2. **Stage 2 — Immutable Snapshot & Global-Element Index**: `XmlSchemaCache` builds a `SchemaCacheEntry(XmlSchemaSet, HashSet<(string LocalName, string NamespaceUri)>)` and stores it atomically in `ConcurrentDictionary<string, SchemaCacheEntry>` (`StringComparer.Ordinal`). `XmlSchemaValidator` retrieves `(schemaSet, globalElements)` atomically via internal `IXmlSchemaSetProvider.TryGetSchemaSet`.
3. **Stage 3 — Multi-Modal Input Ingestion**: `IXmlSchemaValidator` accepts `string` (stripping optional leading `U+FEFF`), synchronous `Stream` (`CloseInput = false`), `ReadOnlySpan<byte>` (empty-span check followed by `fixed` + `UnmanagedMemoryStream`), or asynchronous `Stream` (`ValidateAsync` with cooperative `CancellationToken`).
4. **Stage 4 — Streaming XSD Validation & Warning/Limit Evaluation**: `XmlReader` streams nodes with `DtdProcessing.Prohibit`, `XmlResolver = null`, `MaxCharactersInDocument`, `AllowXmlAttributes`, `ProcessIdentityConstraints`, `ReportValidationWarnings`, and optional `ProcessInlineSchema`. Root element declaration is checked against `globalElements` on the first `XmlNodeType.Element` node, while errors and warnings obey the unified `_maxErrors` cap.
5. **Stage 5 — Boundary `Result<bool>` & Diagnostic Event Mapping**: Outcomes map deterministically to `Result<bool>.Success(true)` (EventId `1003`), `Error.NotFound("XmlValidation.SchemaNotRegistered", ...)` (EventId `1001`), `Error.Validation("XmlValidation.XmlMalformed", ...)` (EventId `1005`), or `Error.Validation("XmlValidation.SchemaViolation", ...)` (EventId `1002`), while cancellation throws `OperationCanceledException` (EventId `1004`).
6. **Stage 6 — Deterministic Consumer Pattern Matching**: Downstream APIs, queue consumers, and perimeter pipelines inspect `result.IsSuccess` / `result.Error.Code` without catching validation exceptions and rewind open `Stream` inputs (`Position = 0`) for safe typed deserialization.

---

## 2. The Five Formal Invariant Axes

| Invariant Axis | Exact Guarantee & Enforcement Mechanism |
|---|---|
| **a. Caller Preconditions** | Public methods reject `null` arguments immediately via `ArgumentNullException.ThrowIfNull`. `XmlValidationOptions` rejects `MaxCharactersInDocument < 0` and `MaxErrors <= 0` with `ArgumentOutOfRangeException` (and `AddXmlValidation(services, configure)` validates immediately via probe instance). `XmlSchemaCacheExtensions` throws `FileNotFoundException` / `DirectoryNotFoundException` for missing disk paths. `XmlSchemaValidator` requires `IXmlSchemaCache` to implement internal `IXmlSchemaSetProvider` (`InvalidOperationException` otherwise). |
| **b. Atomicity & Consistency Boundary** | Each `RegisterSchema` call compiles the full `XmlSchemaSet` and global-element `HashSet` before replacing `_cache[targetNamespace]`. `RegisterSchemasFromDirectory` compiles all namespace groups before committing any group to `XmlSchemaCache` (all-or-nothing transactional update). `XmlSchemaValidator` retrieves `(schemaSet, globalElements)` in a single atomic dictionary lookup (`TryGetSchemaSet`) and snapshots all 5 `XmlValidationOptions` properties at construction time, preventing mid-validation drift. |
| **c. Failure Model (`Result`/`Error` vs Guard Exceptions)** | Expected operational outcomes never throw exceptions: missing schema -> `Error.NotFound("XmlValidation.SchemaNotRegistered", ...)`; malformed XML, empty `ReadOnlySpan<byte>`, prohibited DTD, or `MaxCharactersInDocument` overflow -> `Error.Validation("XmlValidation.XmlMalformed", ...)`; root mismatch, XSD constraint violation, or escalated warning (`TreatWarningsAsErrors = true`) -> `Error.Validation("XmlValidation.SchemaViolation", ...)`. Guard/contract violations (`ArgumentNullException`, `ArgumentOutOfRangeException`, `InvalidOperationException`, `OperationCanceledException`, `IOException`, `XmlException`/`XmlSchemaException` during startup compilation) throw typed exceptions. |
| **d. Temporal & Resource Semantics** | No TTL/lease expiration: registered schemas remain cached until replaced by `RegisterSchema` or removed by `Clear()`. Document size is bounded by `MaxCharactersInDocument` (default `10_000_000`), and collected errors+warnings are bounded by `MaxErrors` (default `100`, where errors evict buffered warnings if needed so warnings never starve errors). Input and XSD streams remain caller-owned (`CloseInput = false`). `ValidateAsync` checks `CancellationToken` pre-flight and after every `await xmlReader.ReadAsync().ConfigureAwait(false)`. |
| **e. Safety & Liveness Under Concurrency** | `DtdProcessing.Prohibit` and `XmlResolver = null` are unconditionally enforced on every schema reader, schema set, and document reader (zero external network egress or XXE expansion). `ProcessInlineSchema` defaults to `false` to prevent inline schema poisoning. Concurrent `RegisterSchema`, `Clear`, `ContainsSchema`, `IsRootElementDeclared`, and `Validate`/`ValidateAsync` calls are lock-free on reads and snapshot-isolated so in-flight validations never observe torn `(SchemaSet, GlobalElements)` pairs. |

---

## 3. Per-Transition Contracts

| Transition | Input Type | Responsible Component | Observable Mutation / Effect | Output Type |
|---|---|---|---|---|
| **T1: DI & Options Bootstrap** | `IServiceCollection`, `Action<XmlValidationOptions>?` | `XmlValidationServiceCollectionExtensions` | Fail-fast validates `configure` on probe options, registers `PostConfigure`, and registers singleton `IXmlSchemaCache` + `IXmlSchemaValidator` via `TryAddSingleton`. | `IServiceCollection` |
| **T2: Schema Compilation & Indexing** | `(string targetNamespace, string \| Stream \| ReadOnlySpan<byte>)` | `XmlSchemaCache` / `XmlSchemaCacheExtensions` | Compiles XSD with Anti-XXE settings, extracts `GlobalElements`, atomically writes `SchemaCacheEntry` into `ConcurrentDictionary`. | `void` / `int` (file count) |
| **T3: Snapshot Acquisition** | `string targetNamespace` | `XmlSchemaValidator` -> `IXmlSchemaSetProvider` | Single atomic dictionary lookup (`TryGetSchemaSet`); if absent, emits `[LoggerMessage]` EventId `1001`. | `(XmlSchemaSet, HashSet<(string, string)>)` or `Error.NotFound` |
| **T4: Streaming Anti-XXE Parse** | `string` \| `Stream` \| `ReadOnlySpan<byte>` | `XmlSchemaValidator` + `XmlReader` | Pins span (if span) or opens `XmlReader` (`CloseInput = false`), validates root element on first element node, collects errors/warnings up to `_maxErrors`. | `errors[]`, `warnings[]`, or `XmlException` / `OperationCanceledException` |
| **T5: Result Wrapping & Logging** | `errors[]`, `warnings[]`, `targetNamespace` | `XmlSchemaValidator.BuildResult` | Emits EventId `1002` (fail), `1003` (success), `1004` (cancel), or `1005` (malformed) via `[LoggerMessage]`; formats `" \| "`-joined diagnostics. | `Result<bool>` (`Task<Result<bool>>`) |
| **T6: Consumer Perimeter Handling** | `Result<bool>` | Caller / Gateway / Queue Consumer | Branches on `result.IsSuccess` or `result.Error.Code` (`400` / `404` / `422` / `200`), rewinds stream (`Position = 0`) before downstream deserialization. | Domain DTO / HTTP / Queue Decision |

---

## 4. Runtime Sequence & State Transitions (Mermaid 12)

```mermaid
sequenceDiagram
    autonumber
    participant Caller as "Consumer / Gateway"
    participant Validator as "XmlSchemaValidator"
    participant Cache as "XmlSchemaCache (IXmlSchemaSetProvider)"
    participant Reader as "XmlReader (DtdProcessing.Prohibit)"
    participant Logger as "ILogger<XmlSchemaValidator>"

    Caller->>Validator: "Validate(input, targetNamespace)"
    Validator->>Cache: "TryGetSchemaSet(targetNamespace)"
    alt "Schema Missing"
        Cache-->>Validator: "false"
        Validator->>Logger: "LogSchemaNotRegistered (EventId 1001)"
        Validator-->>Caller: "Result<bool>.Failure(Error.NotFound)"
    else "Schema Snapshot Acquired"
        Cache-->>Validator: "true (XmlSchemaSet, GlobalElements)"
        Validator->>Reader: "XmlReader.Create(input, safeSettings)"
        loop "Read XML Nodes"
            Reader-->>Validator: "Element / ValidationEventHandler"
        end
        alt "XmlException (Malformed / DTD / MaxChars)"
            Validator->>Logger: "LogMalformedXml (EventId 1005)"
            Validator-->>Caller: "Result<bool>.Failure(XmlValidation.XmlMalformed)"
        else "Errors > 0 or TreatWarningsAsErrors"
            Validator->>Logger: "LogValidationFailed (EventId 1002)"
            Validator-->>Caller: "Result<bool>.Failure(XmlValidation.SchemaViolation)"
        else "Valid Document"
            Validator->>Logger: "LogValidationSucceeded (EventId 1003)"
            Validator-->>Caller: "Result<bool>.Success(true)"
        end
    end
```

```mermaid
stateDiagram-v2
    [*] --> LookupSchema: "Validate / ValidateAsync"
    LookupSchema --> NotRegistered: "Missing targetNamespace"
    NotRegistered --> [*]: "Error.NotFound (SchemaNotRegistered)"
    LookupSchema --> StreamingParse: "Snapshot acquired"
    StreamingParse --> MalformedOrDtd: "XmlException or Empty Span"
    StreamingParse --> Canceled: "CancellationToken triggered"
    StreamingParse --> EvaluateDiagnostics: "EOF reached"
    MalformedOrDtd --> [*]: "Error.Validation (XmlMalformed)"
    Canceled --> [*]: "OperationCanceledException"
    EvaluateDiagnostics --> Failed: "Errors > 0 or escalated warnings"
    EvaluateDiagnostics --> Succeeded: "No blocking errors"
    Failed --> [*]: "Error.Validation (SchemaViolation)"
    Succeeded --> [*]: "Result<bool>.Success(true)"
```
