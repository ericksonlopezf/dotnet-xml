# API Reference — EricksonLopez.Xml.Validation

Comprehensive technical reference in the style of Microsoft Learn for every public type, constructor, property, method, overload, and extension method in **`EricksonLopez.Xml.Validation`** (`net10.0`, Native AOT compatible).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.RegisterSchema(string, string)`

### 1. Signature
```csharp
void RegisterSchema(string targetNamespace, string xsdContent);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `targetNamespace` | `string` | Target XML namespace key (`StringComparer.Ordinal`). | Non-null (`ArgumentNullException`). | Required |
| `xsdContent` | `string` | Raw XSD schema definition string (optional leading `U+FEFF` BOM is stripped). | Non-null (`ArgumentNullException`); well-formed XML without DTD (`DtdProcessing.Prohibit`). | Required |

### 3. Returns
`void` — Compiles the schema into an `XmlSchemaSet`, indexes global elements, and atomically updates the cache entry for `targetNamespace`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace` or `xsdContent` is `null`; `XmlException` if `xsdContent` is malformed XML or contains a prohibited DTD; `XmlSchemaException` if XSD compilation fails.
- Does not return `Result<T>` because schema registration is a startup configuration contract.

### 5. Remarks
Enforces `DtdProcessing.Prohibit` and `XmlResolver = null` unconditionally. Thread-safe for concurrent registration and validation; in-flight validations retain their prior `SchemaCacheEntry` snapshot.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", xsdString);
```

### 7. Advanced Example
```csharp
using System.IO;
using System.Reflection;
using System.Text;
using EricksonLopez.Xml.Validation;

Assembly assembly = typeof(IXmlSchemaCache).Assembly;
using Stream stream = assembly.GetManifestResourceStream("MyApp.Schemas.orders.xsd")!;
using var reader = new StreamReader(stream, Encoding.UTF8);
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", reader.ReadToEnd());
```

### 8. Best Practices
- Register schemas during host startup rather than inside per-request handlers.

### 9. Performance Profile
O(N) schema compilation cost (CPU and graph allocation) paid once at startup; subsequent lookups are O(1).

### 10. Common Errors
- Registering two different XSD strings sequentially under the same `targetNamespace` overwrites the first entry; use `RegisterSchemasFromDirectory` for multi-file same-namespace aggregation.

### 11. When to Use
When the XSD definition is already available as an in-memory `string` (embedded resource, configuration, or database record).

### 12. When NOT to Use
When reading `.xsd` files directly from disk (`RegisterSchemaFile` / `RegisterSchemasFromDirectory`) or UTF-8 buffers (`RegisterSchema(string, ReadOnlySpan<byte>)`).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.RegisterSchema(string, Stream)`

### 1. Signature
```csharp
void RegisterSchema(string targetNamespace, Stream xsdStream);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `targetNamespace` | `string` | Target XML namespace key (`StringComparer.Ordinal`). | Non-null (`ArgumentNullException`). | Required |
| `xsdStream` | `Stream` | Readable stream containing XSD data (`CloseInput = false`). | Non-null (`ArgumentNullException`); readable; well-formed XML without DTD (`DtdProcessing.Prohibit`). | Required |

### 3. Returns
`void` — Compiles and caches the XSD schema from `xsdStream` under `targetNamespace`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace` or `xsdStream` is `null`; `XmlException` on malformed XML or DTD; `XmlSchemaException` on XSD errors.

### 5. Remarks
Uses `XmlReader.Create(xsdStream, safeSettings)` with `DtdProcessing.Prohibit`, `XmlResolver = null`, and `CloseInput = false`. Caller retains ownership of `xsdStream`.

### 6. Basic Example
```csharp
using System.IO;
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
using FileStream stream = File.OpenRead("Schemas/orders.xsd");
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", stream);
```

### 7. Advanced Example
```csharp
using System.IO;
using System.Text;
using EricksonLopez.Xml.Validation;

byte[] xsdBytes = Encoding.UTF8.GetBytes(xsdString);
using var stream = new MemoryStream(xsdBytes);
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", stream);
stream.Position = 0; // Stream remains open because CloseInput = false
```

### 8. Best Practices
- Rewind seekable streams (`Position = 0`) before calling `RegisterSchema` if previously read.

### 9. Performance Profile
Avoids intermediate UTF-16 `string` allocation when reading XSD schemas from streams.

### 10. Common Errors
- Passing an already-consumed stream positioned at EOF causes `XmlException` (root element missing).

### 11. When to Use
When loading XSD content from file, network, or embedded resource streams.

### 12. When NOT to Use
When loading by filesystem path (`RegisterSchemaFile`) or contiguous UTF-8 memory (`RegisterSchema(string, ReadOnlySpan<byte>)`).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.RegisterSchema(string, ReadOnlySpan<byte>)`

### 1. Signature
```csharp
void RegisterSchema(string targetNamespace, ReadOnlySpan<byte> utf8Xsd);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `targetNamespace` | `string` | Target XML namespace key (`StringComparer.Ordinal`). | Non-null (`ArgumentNullException`). | Required |
| `utf8Xsd` | `ReadOnlySpan<byte>` | UTF-8 encoded XSD schema bytes. | Non-empty well-formed XSD; DTD prohibited (`DtdProcessing.Prohibit`). | Required |

### 3. Returns
`void` — Compiles the UTF-8 byte span into an `XmlSchemaSet` and updates the cache atomically.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace` is `null`; `XmlException` if empty or malformed XML / DTD; `XmlSchemaException` on XSD compilation errors.

### 5. Remarks
`XmlSchemaCache` pins `utf8Xsd` via `fixed` and wraps it in `UnmanagedMemoryStream` (or an empty `MemoryStream` when `ptr == null`) with Anti-XXE settings.

### 6. Basic Example
```csharp
using System;
using System.Text;
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
ReadOnlySpan<byte> utf8Xsd = Encoding.UTF8.GetBytes(xsdString);
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", utf8Xsd);
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Xml.Validation;

ReadOnlySpan<byte> literalXsd = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='https://ericksonlopez.dev/schemas/orders'><xs:element name='Order' type='xs:string'/></xs:schema>"u8;
var cache = new XmlSchemaCache();
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", literalXsd);
```

### 8. Best Practices
- Use C# UTF-8 string literals (`"..."u8`) for embedded compile-time schemas in Native AOT tools and tests.

### 9. Performance Profile
Zero intermediate managed string or `byte[]` copy before `XmlReader` compilation.

### 10. Common Errors
- Passing `ReadOnlySpan<byte>.Empty` throws `XmlException` (root element missing).

### 11. When to Use
When schemas arrive as UTF-8 spans, memory-mapped slices, or `"..."u8` literals.

### 12. When NOT to Use
When loading schemas directly from disk files (`RegisterSchemaFile` / `RegisterSchemasFromDirectory`).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.ContainsSchema(string)`

### 1. Signature
```csharp
bool ContainsSchema(string targetNamespace);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `targetNamespace` | `string` | Target XML namespace to check (`StringComparer.Ordinal`). | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`bool` — `true` if a precompiled schema is registered for `targetNamespace`; otherwise `false`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace` is `null`.

### 5. Remarks
Lock-free O(1) dictionary lookup against the underlying `ConcurrentDictionary`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
bool exists = cache.ContainsSchema("https://ericksonlopez.dev/schemas/orders");
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

public static bool EnsureNamespaceReady(IXmlSchemaCache cache, string ns) =>
    cache.ContainsSchema(ns) && cache.Count > 0;
```

### 8. Best Practices
- Use for startup health checks or tenant capability discovery rather than before every `Validate` call.

### 9. Performance Profile
O(1) time complexity, exact `0 B` managed heap allocation (`~6.45 ns` measured in BenchmarkDotNet).

### 10. Common Errors
- Case mismatch or trailing slash mismatch on `targetNamespace` (lookup uses ordinal exact match).

### 11. When to Use
When checking whether a tenant or schema catalog namespace has already been loaded.

### 12. When NOT to Use
Directly before `Validate(...)` on every request (`Validate` performs the snapshot lookup atomically itself).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.Count`

### 1. Signature
```csharp
int Count { get; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | `—` | Property getter takes no parameters. | Read-only snapshot count of distinct registered namespaces. | `—` |

### 3. Returns
`int` — Total number of precompiled namespace entries currently stored in the cache.

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
Reflects distinct `targetNamespace` keys registered; multiple files sharing a `targetNamespace` compiled via `RegisterSchemasFromDirectory` count as 1 entry.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
int count = cache.Count;
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Xml.Validation;

int loaded = cache.RegisterSchemasFromDirectory("./Schemas");
Console.WriteLine($"Files={loaded}, DistinctNamespaces={cache.Count}");
```

### 8. Best Practices
- Log `cache.Count` at host startup to verify schema catalog hydration.

### 9. Performance Profile
O(1) read on `ConcurrentDictionary.Count`, `0 B` allocation.

### 10. Common Errors
- Expecting `Count` to equal file count when multiple `.xsd` files share the same `targetNamespace`.

### 11. When to Use
Startup verification, health checks, and metrics gauges.

### 12. When NOT to Use
As a replacement for `ContainsSchema(targetNamespace)` to verify a specific namespace.

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.IsRootElementDeclared(string, string, string)`

### 1. Signature
```csharp
bool IsRootElementDeclared(string targetNamespace, string localName, string namespaceUri);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `targetNamespace` | `string` | Target XML namespace of the registered schema. | Non-null (`ArgumentNullException`). | Required |
| `localName` | `string` | Local name of the root element (without prefix). | Non-null (`ArgumentNullException`). | Required |
| `namespaceUri` | `string` | Namespace URI of the root element. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`bool` — `true` if `(localName, namespaceUri)` is declared as a global element in `targetNamespace`; otherwise `false`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace`, `localName`, or `namespaceUri` is `null`.

### 5. Remarks
Consults the pre-indexed `HashSet<(string LocalName, string NamespaceUri)>` built during schema registration. Returns `false` if `targetNamespace` is not registered.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

bool declared = cache.IsRootElementDeclared(
    "https://ericksonlopez.dev/schemas/orders",
    "Order",
    "https://ericksonlopez.dev/schemas/orders");
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

public static bool CanRouteDocument(IXmlSchemaCache cache, string ns, string rootLocalName) =>
    cache.ContainsSchema(ns) && cache.IsRootElementDeclared(ns, rootLocalName, ns);
```

### 8. Best Practices
- Pass `XmlReader.LocalName` (not `XmlReader.Name` with prefix) as `localName`.

### 9. Performance Profile
O(1) dictionary + `HashSet` tuple lookup, `0 B` allocation.

### 10. Common Errors
- Passing qualified prefix names such as `"ord:Order"` instead of local name `"Order"`.

### 11. When to Use
Preflight routing or root-element validation before downstream processing.

### 12. When NOT to Use
Instead of calling `Validate(...)` to check full document conformance.

---

## `EricksonLopez.Xml.Validation.IXmlSchemaCache.Clear()`

### 1. Signature
```csharp
void Clear();
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | `—` | Takes no parameters. | Thread-safe atomic clear; in-flight validations keep prior snapshot. | `—` |

### 3. Returns
`void` — Removes all entries from the cache.

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
Thread-safe: concurrent validations already holding a `(XmlSchemaSet, GlobalElements)` snapshot from `TryGetSchemaSet` complete cleanly without torn state; subsequent lookups see an empty cache.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
cache.Clear();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

public static void ReloadCatalog(IXmlSchemaCache cache, string schemasDirectory)
{
    cache.Clear();
    _ = cache.RegisterSchemasFromDirectory(schemasDirectory);
}
```

### 8. Best Practices
- Reserve `Clear()` for test teardown or controlled schema catalog reloads.

### 9. Performance Profile
Clears internal `ConcurrentDictionary` buckets cleanly with minimal contention.

### 10. Common Errors
- Calling `Clear()` on active production traffic without immediately repopulating causes transient `XmlValidation.SchemaNotRegistered` failures.

### 11. When to Use
Test isolation or full schema catalog refresh workflows.

### 12. When NOT to Use
Updating a single namespace schema (call `RegisterSchema(targetNamespace, ...)` directly for atomic replacement).

---

## `EricksonLopez.Xml.Validation.XmlSchemaCache.XmlSchemaCache()`

### 1. Signature
```csharp
public XmlSchemaCache();
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | `—` | Parameterless constructor. | Initializes empty `ConcurrentDictionary` with `StringComparer.Ordinal`. | `—` |

### 3. Returns
A new empty `XmlSchemaCache` instance implementing `IXmlSchemaCache` and internal `IXmlSchemaSetProvider`.

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
Allocates an empty `ConcurrentDictionary<string, SchemaCacheEntry>(StringComparer.Ordinal)`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
IXmlSchemaValidator validator = new XmlSchemaValidator(cache);
```

### 8. Best Practices
- Reuse a single `XmlSchemaCache` instance across the lifetime of the application (singleton).

### 9. Performance Profile
Single lightweight object + dictionary allocation at startup.

### 10. Common Errors
- Instantiating `new XmlSchemaCache()` per request, which defeats precompilation and incurs 8x–100x compilation overhead.

### 11. When to Use
Standalone non-DI usage or custom factory wiring.

### 12. When NOT to Use
Inside DI-hosted applications where `services.AddXmlValidation()` manages the singleton automatically.

---

## `EricksonLopez.Xml.Validation.XmlSchemaCacheExtensions.RegisterSchemaFile(IXmlSchemaCache, string, string)`

### 1. Signature
```csharp
public static void RegisterSchemaFile(this IXmlSchemaCache cache, string targetNamespace, string filePath);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `cache` | `IXmlSchemaCache` | Target schema cache. | Non-null (`ArgumentNullException`). | Required |
| `targetNamespace` | `string` | Target XML namespace. | Non-null (`ArgumentNullException`). | Required |
| `filePath` | `string` | Path to an existing `.xsd` file on disk. | Non-null (`ArgumentNullException`); file must exist (`FileNotFoundException`). | Required |

### 3. Returns
`void` — Opens `filePath` with `FileShare.Read` and delegates to `cache.RegisterSchema(targetNamespace, fileStream)`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if any argument is `null`; `FileNotFoundException` if `filePath` does not exist; `XmlException` / `XmlSchemaException` on invalid XML/XSD.

### 5. Remarks
Enforces Anti-XXE compilation settings through `cache.RegisterSchema`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
cache.RegisterSchemaFile("https://ericksonlopez.dev/schemas/orders", "Schemas/orders.xsd");
```

### 7. Advanced Example
```csharp
using System;
using System.IO;
using EricksonLopez.Xml.Validation;

string path = Path.Combine(AppContext.BaseDirectory, "Schemas", "invoice.xsd");
cache.RegisterSchemaFile("urn:oasis:names:specification:ubl:schema:xsd:Invoice-2", path);
```

### 8. Best Practices
- Resolve paths relative to `AppContext.BaseDirectory` in containerized or worker deployments.

### 9. Performance Profile
Single sequential file stream read + one-time `XmlSchemaSet.Compile()`.

### 10. Common Errors
- Relying on current working directory (`"Schemas/orders.xsd"`) when the process runs under a service manager or IDE test host.

### 11. When to Use
Loading specific known `.xsd` files at application startup.

### 12. When NOT to Use
Bulk-loading an entire folder tree of schemas (`RegisterSchemasFromDirectory`).

---

## `EricksonLopez.Xml.Validation.XmlSchemaCacheExtensions.RegisterSchemasFromDirectory(IXmlSchemaCache, string, string)`

### 1. Signature
```csharp
public static int RegisterSchemasFromDirectory(
    this IXmlSchemaCache cache,
    string directoryPath,
    string searchPattern = "*.xsd");
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `cache` | `IXmlSchemaCache` | Target schema cache. | Non-null (`ArgumentNullException`). | Required |
| `directoryPath` | `string` | Path to an existing directory containing `.xsd` files. | Non-null (`ArgumentNullException`); directory must exist (`DirectoryNotFoundException`). | Required |
| `searchPattern` | `string` | File search pattern used during recursive directory scan. | Non-null (`ArgumentNullException`). | `"*.xsd"` |

### 3. Returns
`int` — Number of matching schema files read, compiled, and registered (`0` if no files match). When multiple files share the same `targetNamespace` on `XmlSchemaCache`, all matching files are counted while being merged into one namespace entry.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if any argument is `null`; `DirectoryNotFoundException` if `directoryPath` does not exist; `XmlException` / `XmlSchemaException` on compilation errors.

### 5. Remarks
Recursively searches `SearchOption.AllDirectories` sorted with `StringComparer.Ordinal`. For `XmlSchemaCache`, compiles all namespace groups before mutating the cache (transactional all-or-nothing atomicity). For custom `IXmlSchemaCache` implementations, uses an AOT-safe LSP fallback calling `RegisterSchema(targetNs, fileStream)` per file.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
int fileCount = cache.RegisterSchemasFromDirectory("Schemas");
```

### 7. Advanced Example
```csharp
using System;
using System.IO;
using EricksonLopez.Xml.Validation;

string dir = Path.Combine(AppContext.BaseDirectory, "Schemas");
int count = cache.RegisterSchemasFromDirectory(dir, "*.xsd");
Console.WriteLine($"Registered {count} schema files across {cache.Count} namespaces.");
```

### 8. Best Practices
- Call once during host startup so partial/broken schema catalogs fail fast before accepting traffic.

### 9. Performance Profile
Linear in the number and size of `.xsd` files; zero AOT-unsafe reflection or `XmlSchema.Write()` usage.

### 10. Common Errors
- Using a custom `IXmlSchemaCache` implementation and expecting same-namespace multi-file merging without implementing custom merge logic (per ADR-003, LSP fallback calls `RegisterSchema` per file).

### 11. When to Use
Precompiling an entire folder hierarchy of self-contained or same-namespace-split XSD files at startup.

### 12. When NOT to Use
Inside request hot paths or when registering schemas from embedded strings/streams.

---

## `EricksonLopez.Xml.Validation.IXmlSchemaValidator.Validate(string, string)`

### 1. Signature
```csharp
Result<bool> Validate(string xml, string targetNamespace);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `xml` | `string` | XML document string (optional leading `U+FEFF` BOM is skipped). | Non-null (`ArgumentNullException`); DTD prohibited (`DtdProcessing.Prohibit`). | Required |
| `targetNamespace` | `string` | Target XML namespace of the precompiled schema. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`Result<bool>` — `Result<bool>.Success(true)` if valid; otherwise `Error.NotFound("XmlValidation.SchemaNotRegistered", ...)` or `Error.Validation("XmlValidation.XmlMalformed" | "XmlValidation.SchemaViolation", ...)`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `xml` or `targetNamespace` is `null`; `InvalidOperationException` if `IXmlSchemaCache` does not implement internal `IXmlSchemaSetProvider`.
- Expected validation/syntax/missing-schema failures return `Result<bool>.Failure(Error)` without throwing.

### 5. Remarks
Configures `XmlReaderSettings.Async = false`, `DtdProcessing.Prohibit`, `XmlResolver = null`, `AllowXmlAttributes`, `ReportValidationWarnings`, and `ProcessIdentityConstraints`.

### 6. Basic Example
```csharp
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

Result<bool> result = validator.Validate(xmlString, "https://ericksonlopez.dev/schemas/orders");
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

Result<bool> result = validator.Validate(xmlString, targetNamespace);
string status = result.IsSuccess ? "OK" : $"{result.Error.Code}: {result.Error.Description}";
Console.WriteLine(status);
```

### 8. Best Practices
- Use for small/medium payloads already materialized as `string`.

### 9. Performance Profile
`~1.66 µs` mean latency and `~13.55 KB` Gen 0 allocation in BenchmarkDotNet for a compact invoice XML.

### 10. Common Errors
- Passing `string` payloads converted unnecessarily from `byte[]` buffers (use `Validate(ReadOnlySpan<byte>, string)` instead).

### 11. When to Use
When the XML payload is already in memory as a `string`.

### 12. When NOT to Use
For binary UTF-8 socket/queue frames (`Validate(ReadOnlySpan<byte>, string)`) or large network streams (`ValidateAsync(Stream, string, CancellationToken)`).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaValidator.Validate(Stream, string)`

### 1. Signature
```csharp
Result<bool> Validate(Stream xmlStream, string targetNamespace);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `xmlStream` | `Stream` | Readable `Stream` containing the XML document (`CloseInput = false`). | Non-null (`ArgumentNullException`); `CanRead == true` (`ArgumentException`). | Required |
| `targetNamespace` | `string` | Target XML namespace of the precompiled schema. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`Result<bool>` — `Success(true)` or structured `Error` failure (`SchemaNotRegistered`, `XmlMalformed`, `SchemaViolation`).

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException`, `ArgumentException` (`!CanRead`), `ObjectDisposedException`, `IOException`, `InvalidOperationException` (non-provider cache).
- Validation and syntax errors return `Result<bool>.Failure`.

### 5. Remarks
Leaves `xmlStream` open (`CloseInput = false`). Rewind seekable streams (`xmlStream.Position = 0`) before downstream deserialization.

### 6. Basic Example
```csharp
using System.IO;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

using FileStream stream = File.OpenRead("order.xml");
Result<bool> result = validator.Validate(stream, "https://ericksonlopez.dev/schemas/orders");
```

### 7. Advanced Example
```csharp
using System.IO;
using System.Text;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xmlString));
Result<bool> result = validator.Validate(stream, targetNamespace);
if (result.IsSuccess && stream.CanSeek)
{
    stream.Position = 0; // Ready for downstream XML reader
}
```

### 8. Best Practices
- Rewind `Position = 0` when reusing the stream after validation.

### 9. Performance Profile
`~1.58 µs` mean latency and `~6.09 KB` Gen 0 `XmlReader` internal buffer allocation (sync `XmlReaderSettings.Async = false`).

### 10. Common Errors
- Forgetting `stream.Position = 0` before validation or after validation.

### 11. When to Use
Synchronous file streams or in-memory `MemoryStream` instances.

### 12. When NOT to Use
Asynchronous HTTP/network streams on Kestrel threads (`ValidateAsync`).

---

## `EricksonLopez.Xml.Validation.IXmlSchemaValidator.Validate(ReadOnlySpan<byte>, string)`

### 1. Signature
```csharp
Result<bool> Validate(ReadOnlySpan<byte> utf8Xml, string targetNamespace);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `utf8Xml` | `ReadOnlySpan<byte>` | UTF-8 encoded XML byte sequence. | Empty span returns `Error.Validation("XmlValidation.XmlMalformed", ...)` after schema check. | Required |
| `targetNamespace` | `string` | Target XML namespace of the precompiled schema. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`Result<bool>` — `Success(true)` or structured `Error` (`SchemaNotRegistered`, `XmlMalformed`, `SchemaViolation`).

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `targetNamespace` is `null`; `InvalidOperationException` if `IXmlSchemaCache` lacks `IXmlSchemaSetProvider`.
- Checks schema registration and provider contract **before** checking `utf8Xml.IsEmpty` (empty span returns `Error.Validation("XmlValidation.XmlMalformed", ...)`).

### 5. Remarks
Pins `utf8Xml` via `fixed` and streams through `UnmanagedMemoryStream`, eliminating intermediate `string` and `byte[]` copies.

### 6. Basic Example
```csharp
using System;
using System.Text;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

ReadOnlySpan<byte> utf8Xml = Encoding.UTF8.GetBytes(xmlString);
Result<bool> result = validator.Validate(utf8Xml, "https://ericksonlopez.dev/schemas/orders");
```

### 7. Advanced Example
```csharp
using System;
using System.Buffers;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

byte[] rented = ArrayPool<byte>.Shared.Rent(4096);
try
{
    int written = System.Text.Encoding.UTF8.GetBytes(xmlString, rented);
    Result<bool> result = validator.Validate(rented.AsSpan(0, written), targetNamespace);
}
finally
{
    ArrayPool<byte>.Shared.Return(rented);
}
```

### 8. Best Practices
- Pair with `ArrayPool<byte>` or `"..."u8` UTF-8 literals for minimal managed heap pressure.

### 9. Performance Profile
`~1.60 µs` mean latency, `0 B` payload/string copy, `~6.18 KB` internal Gen 0 `XmlReader` decoding buffers.

### 10. Common Errors
- Assuming empty span is checked before `SchemaNotRegistered`; namespace registration is verified first.

### 11. When to Use
Queue messages, socket frames, and pooled UTF-8 buffers.

### 12. When NOT to Use
Asynchronous network I/O streams (`ValidateAsync`) or payloads already held as `string`.

---

## `EricksonLopez.Xml.Validation.IXmlSchemaValidator.ValidateAsync(Stream, string, CancellationToken)`

### 1. Signature
```csharp
Task<Result<bool>> ValidateAsync(
    Stream xmlStream,
    string targetNamespace,
    CancellationToken cancellationToken = default);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `xmlStream` | `Stream` | Readable stream containing the XML document (`CloseInput = false`). | Non-null (`ArgumentNullException`); `CanRead == true` (`ArgumentException`). | Required |
| `targetNamespace` | `string` | Target XML namespace of the precompiled schema. | Non-null (`ArgumentNullException`). | Required |
| `cancellationToken` | `CancellationToken` | Cooperative cancellation token checked pre-flight and on every `ReadAsync`. | Throws `OperationCanceledException` when canceled. | `default` |

### 3. Returns
`Task<Result<bool>>` — Completes with `Success(true)` or structured `Error` (`SchemaNotRegistered`, `XmlMalformed`, `SchemaViolation`).

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException`, `ArgumentException` (`!CanRead`), `ObjectDisposedException`, `IOException`, `InvalidOperationException`.
- Throws `OperationCanceledException` when `cancellationToken` is canceled (logs EventId `1004`).

### 5. Remarks
Uses `XmlReaderSettings.Async = true` and `CloseInput = false` with `await xmlReader.ReadAsync().ConfigureAwait(false)`.

### 6. Basic Example
```csharp
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

Result<bool> result = await validator.ValidateAsync(requestStream, targetNamespace, CancellationToken.None);
```

### 7. Advanced Example
```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
Result<bool> result = await validator.ValidateAsync(networkStream, targetNamespace, cts.Token);
```

### 8. Best Practices
- Always pass the request or host `CancellationToken` on asynchronous I/O boundaries.

### 9. Performance Profile
Non-blocking async streaming I/O; avoids thread-pool starvation on slow network streams.

### 10. Common Errors
- Wrapping `ValidateAsync` in `Task.Run` unnecessarily or ignoring `OperationCanceledException`.

### 11. When to Use
ASP.NET Core request bodies, async file streams, and network streams.

### 12. When NOT to Use
In-memory synchronous `MemoryStream` or `ReadOnlySpan<byte>` buffers where sync overloads avoid async reader buffers.

---

## `EricksonLopez.Xml.Validation.XmlSchemaValidator.XmlSchemaValidator(IXmlSchemaCache)`

### 1. Signature
```csharp
public XmlSchemaValidator(IXmlSchemaCache schemaCache);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `schemaCache` | `IXmlSchemaCache` | Precompiled schema cache implementing internal `IXmlSchemaSetProvider`. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
A new `XmlSchemaValidator` configured with default `XmlValidationOptions` and `NullLogger<XmlSchemaValidator>.Instance`.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `schemaCache` is `null`.

### 5. Remarks
Equivalent to `new XmlSchemaValidator(schemaCache, new XmlValidationOptions(), NullLogger<XmlSchemaValidator>.Instance)`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
var validator = new XmlSchemaValidator(cache);
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
cache.RegisterSchema("https://ericksonlopez.dev/schemas/orders", xsdString);
IXmlSchemaValidator validator = new XmlSchemaValidator(cache);
```

### 8. Best Practices
- Prefer `services.AddXmlValidation()` in DI hosts; use this constructor for standalone utilities or tests.

### 9. Performance Profile
Zero logging overhead (`NullLogger`) and immutable readonly fields for JIT devirtualization.

### 10. Common Errors
- Supplying a custom `IXmlSchemaCache` wrapper rather than `XmlSchemaCache` (throws `InvalidOperationException` on `Validate`).

### 11. When to Use
Standalone console apps, libraries, or unit tests with default validation settings.

### 12. When NOT to Use
When custom `XmlValidationOptions` or `ILogger<XmlSchemaValidator>` diagnostics are required.

---

## `EricksonLopez.Xml.Validation.XmlSchemaValidator.XmlSchemaValidator(IXmlSchemaCache, XmlValidationOptions, ILogger<XmlSchemaValidator>?)`

### 1. Signature
```csharp
public XmlSchemaValidator(
    IXmlSchemaCache schemaCache,
    XmlValidationOptions options,
    ILogger<XmlSchemaValidator>? logger = null);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `schemaCache` | `IXmlSchemaCache` | Precompiled schema cache implementing internal `IXmlSchemaSetProvider`. | Non-null (`ArgumentNullException`). | Required |
| `options` | `XmlValidationOptions` | Options instance snapshotted immutably at construction time. | Non-null (`ArgumentNullException`). | Required |
| `logger` | `ILogger<XmlSchemaValidator>?` | Optional structured logger emitting EventIds `1001`–`1005`. | Falls back to `NullLogger<XmlSchemaValidator>.Instance` when `null`. | `null` |

### 3. Returns
A configured `XmlSchemaValidator` instance.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `schemaCache` or `options` is `null`.

### 5. Remarks
Snapshots all 5 `XmlValidationOptions` properties into immutable private fields so external mutations after construction cannot alter active behavior. Emits `[LoggerMessage]` EventIds `1001`–`1005`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { IncludeWarnings = true, MaxErrors = 25 };
var validator = new XmlSchemaValidator(cache, options);
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.Logging;

using ILoggerFactory factory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Debug));
ILogger<XmlSchemaValidator> logger = factory.CreateLogger<XmlSchemaValidator>();
var validator = new XmlSchemaValidator(cache, new XmlValidationOptions { TreatWarningsAsErrors = true }, logger);
```

### 8. Best Practices
- Forward `IOptions<XmlValidationOptions>.Value` and `ILogger<XmlSchemaValidator>` when decorating `IXmlSchemaValidator` in DI.

### 9. Performance Profile
`[LoggerMessage]` source-generated methods allocate `0 B` when `LogLevel.Debug` is disabled.

### 10. Common Errors
- Mutating the `options` object after passing it to the constructor and expecting the validator to change behavior.

### 11. When to Use
When configuring explicit DoS limits, warning escalation, inline schema policies, or structured logging outside DI.

### 12. When NOT to Use
When default options suffice (`XmlSchemaValidator(IXmlSchemaCache)`).

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.XmlValidationOptions()`

### 1. Signature
```csharp
public XmlValidationOptions();
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `None` | `—` | Parameterless constructor. | Initializes secure defaults (`MaxCharactersInDocument = 10_000_000`, `MaxErrors = 100`). | `—` |

### 3. Returns
A new `XmlValidationOptions` instance initialized with secure defaults (`IncludeWarnings = false`, `TreatWarningsAsErrors = false`, `MaxCharactersInDocument = 10_000_000`, `MaxErrors = 100`, `ProcessInlineSchema = false`).

### 4. Exceptions & Failure Contracts
- No exceptions thrown by the constructor.

### 5. Remarks
Designed for object-initializer configuration, `IOptions<XmlValidationOptions>` binding, and `AddXmlValidation(Action<XmlValidationOptions>?)`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions
{
    IncludeWarnings = true,
    TreatWarningsAsErrors = true,
    MaxCharactersInDocument = 2_000_000,
    MaxErrors = 20,
    ProcessInlineSchema = false
};
```

### 8. Best Practices
- Treat default values as the secure baseline and relax limits only with documented justification.

### 9. Performance Profile
Single lightweight object allocation at configuration time.

### 10. Common Errors
- Assuming `XmlValidationOptions` can disable Anti-XXE (`DtdProcessing` is never exposed).

### 11. When to Use
Constructing options for `XmlSchemaValidator` or `IOptions<XmlValidationOptions>`.

### 12. When NOT to Use
When registering via `services.AddXmlValidation()` with default options.

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.IncludeWarnings`

### 1. Signature
```csharp
public bool IncludeWarnings { get; set; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `bool` | Whether non-fatal XSD warnings are recorded with `[Warning]` prefix. | Getter always returns `true` when `TreatWarningsAsErrors` is `true`. | `false` |

### 3. Returns
`bool` — Always returns `true` when `TreatWarningsAsErrors` is `true`; otherwise returns the configured flag (default `false`).

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
When `IncludeWarnings` is `true` and `TreatWarningsAsErrors` is `false`, valid documents still return `Result<bool>.Success(true)`; warnings are appended only when an error also fails validation.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { IncludeWarnings = true };
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { TreatWarningsAsErrors = true };
bool effectiveInclude = options.IncludeWarnings; // Always true
```

### 8. Best Practices
- Enable alongside `TreatWarningsAsErrors = false` during schema rollout diagnostics to observe warnings alongside errors.

### 9. Performance Profile
Zero runtime allocation unless warnings are actively captured into the warning list.

### 10. Common Errors
- Expecting a valid document with only lax warnings to fail when `IncludeWarnings = true` and `TreatWarningsAsErrors = false`.

### 11. When to Use
Capturing advisory schema warnings in error diagnostics.

### 12. When NOT to Use
When warnings must reject the document (`TreatWarningsAsErrors = true`).

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.TreatWarningsAsErrors`

### 1. Signature
```csharp
public bool TreatWarningsAsErrors { get; set; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `bool` | Whether XSD warnings escalate to `XmlValidation.SchemaViolation`. | Forces `IncludeWarnings` getter to return `true` when enabled. | `false` |

### 3. Returns
`bool` — Current escalation setting.

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
Setting `TreatWarningsAsErrors = true` automatically forces `IncludeWarnings` getter to return `true`, preventing silent warning drops.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { TreatWarningsAsErrors = true };
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

services.AddXmlValidation(o => o.TreatWarningsAsErrors = true);
```

### 8. Best Practices
- Enable in regulated financial or tax messaging gateways.

### 9. Performance Profile
Negligible boolean evaluation at `BuildResult`.

### 10. Common Errors
- Leaving `TreatWarningsAsErrors = false` in strict compliance pipelines.

### 11. When to Use
Zero-tolerance XSD validation policies.

### 12. When NOT to Use
Extensible schemas intentionally relying on lax `xs:any` elements where warnings are informational.

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.MaxCharactersInDocument`

### 1. Signature
```csharp
public long MaxCharactersInDocument { get; set; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `long` | Maximum character ceiling (`0` = unlimited). | Must be `>= 0` (`ArgumentOutOfRangeException`). | `10_000_000` |

### 3. Returns
`long` — Configured document character limit.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentOutOfRangeException` if `value < 0`.

### 5. Remarks
Enforces CWE-400 XML DoS protection via `XmlReaderSettings.MaxCharactersInDocument`. Exceeding the limit during parsing fails with `XmlValidation.XmlMalformed`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { MaxCharactersInDocument = 1_000_000 };
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

// Trusted internal batch pipeline with upstream transport size limits
var batchOptions = new XmlValidationOptions { MaxCharactersInDocument = 0 };
```

### 8. Best Practices
- Align with Kestrel `MaxRequestBodySize` on public HTTP ingress endpoints.

### 9. Performance Profile
Enforced incrementally inside `XmlReader` without buffering the whole payload.

### 10. Common Errors
- Setting `MaxCharactersInDocument = 0` on untrusted public endpoints (CWE-400 risk).

### 11. When to Use
Tuning payload size ceilings per endpoint or batch pipeline.

### 12. When NOT to Use
Passing negative values (`< 0`), which throws `ArgumentOutOfRangeException`.

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.MaxErrors`

### 1. Signature
```csharp
public int MaxErrors { get; set; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `int` | Combined maximum number of errors and warnings collected. | Must be `> 0` (`ArgumentOutOfRangeException`). | `100` |

### 3. Returns
`int` — Configured combined diagnostic cap.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentOutOfRangeException` if `value <= 0`.

### 5. Remarks
Applied across root-element errors, schema content errors, and warnings. When full, incoming errors evict previously buffered warnings so warnings never starve fatal schema errors.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { MaxErrors = 25 };
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

var failFastOptions = new XmlValidationOptions { MaxErrors = 1 };
```

### 8. Best Practices
- Use smaller caps (e.g., `10`–`50`) on public APIs to keep error payloads compact.

### 9. Performance Profile
Caps diagnostic `List<string>` growth to `O(MaxErrors)`.

### 10. Common Errors
- Setting `MaxErrors = 0`, which throws `ArgumentOutOfRangeException`.

### 11. When to Use
Preventing memory amplification on deeply invalid documents.

### 12. When NOT to Use
Setting to `0` or negative values.

---

## `EricksonLopez.Xml.Validation.XmlValidationOptions.ProcessInlineSchema`

### 1. Signature
```csharp
public bool ProcessInlineSchema { get; set; }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `value` | `bool` | Whether inline `xs:schema` elements inside XML documents are processed. | Should remain `false` for untrusted XML inputs. | `false` |

### 3. Returns
`bool` — Current inline schema processing setting.

### 4. Exceptions & Failure Contracts
- No exceptions thrown.

### 5. Remarks
Defaults to `false` to prevent inline schema poisoning on untrusted XML payloads. Controls `XmlSchemaValidationFlags.ProcessInlineSchema`.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;

var options = new XmlValidationOptions { ProcessInlineSchema = false };
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;

// Only for trusted internal payloads embedding self-describing xs:schema blocks
var trustedOptions = new XmlValidationOptions { ProcessInlineSchema = true };
```

### 8. Best Practices
- Keep `false` on all external/untrusted endpoints.

### 9. Performance Profile
When `true`, incurs per-document inline schema compilation cost if an inline `xs:schema` is present.

### 10. Common Errors
- Enabling `ProcessInlineSchema = true` for untrusted internet-facing webhooks.

### 11. When to Use
Trusted internal integration envelopes carrying embedded XSD fragments.

### 12. When NOT to Use
Untrusted partner, browser, or public webhook payloads.

---

## `EricksonLopez.Xml.Validation.XmlValidationServiceCollectionExtensions.AddXmlValidation(IServiceCollection)`

### 1. Signature
```csharp
public static IServiceCollection AddXmlValidation(this IServiceCollection services);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `services` | `IServiceCollection` | DI service collection. | Non-null (`ArgumentNullException`). | Required |

### 3. Returns
`IServiceCollection` — The same `services` instance for fluent chaining.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `services` is `null`.

### 5. Remarks
Delegates to `AddXmlValidation(services, configure: null)`. Uses `TryAddSingleton` for `IXmlSchemaCache` (`XmlSchemaCache`) and `IXmlSchemaValidator` (`XmlSchemaValidator`), resolving `IOptions<XmlValidationOptions>` and `ILogger<XmlSchemaValidator>` when available.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddXmlValidation();
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.Configure<XmlValidationOptions>(o => o.MaxErrors = 25);
services.AddXmlValidation();
```

### 8. Best Practices
- Pair with `services.Configure<XmlValidationOptions>(...)` when binding from `IConfiguration`.

### 9. Performance Profile
Registers singleton factories once at host startup.

### 10. Common Errors
- Calling `AddXmlValidation()` after already registering a custom `IXmlSchemaValidator` expects override (`TryAddSingleton` preserves prior registrations).

### 11. When to Use
Standard DI bootstrapping with default or configuration-bound `XmlValidationOptions`.

### 12. When NOT to Use
When inline programmatic `XmlValidationOptions` validation at startup is desired (use `AddXmlValidation(services, configure)`).

---

## `EricksonLopez.Xml.Validation.XmlValidationServiceCollectionExtensions.AddXmlValidation(IServiceCollection, Action<XmlValidationOptions>?)`

### 1. Signature
```csharp
public static IServiceCollection AddXmlValidation(
    this IServiceCollection services,
    Action<XmlValidationOptions>? configure);
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `services` | `IServiceCollection` | DI service collection. | Non-null (`ArgumentNullException`). | Required |
| `configure` | `Action<XmlValidationOptions>?` | Optional configuration delegate validated immediately via probe instance and registered via `PostConfigure`. | When non-null, must satisfy `XmlValidationOptions` invariants (`ArgumentOutOfRangeException`). | `null` |

### 3. Returns
`IServiceCollection` — The same `services` instance for fluent chaining.

### 4. Exceptions & Failure Contracts
- Guard exceptions: `ArgumentNullException` if `services` is `null`; `ArgumentOutOfRangeException` immediately at registration time if `configure` sets invalid `MaxCharactersInDocument` or `MaxErrors`.

### 5. Remarks
Fail-fast probe validation ensures invalid options crash at startup rather than lazily at first DI resolution.

### 6. Basic Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddXmlValidation(options =>
{
    options.IncludeWarnings = true;
    options.TreatWarningsAsErrors = false;
});
```

### 7. Advanced Example
```csharp
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddXmlValidation(options =>
{
    options.TreatWarningsAsErrors = true;
    options.MaxCharactersInDocument = 2_500_000;
    options.MaxErrors = 25;
    options.ProcessInlineSchema = false;
});
```

### 8. Best Practices
- Use this overload to catch invalid options immediately during service registration.

### 9. Performance Profile
Single probe options validation + singleton DI registration at host startup.

### 10. Common Errors
- Assuming `configure` runs lazily on first request; it executes once immediately as a probe and again via `PostConfigure` when `IOptions<XmlValidationOptions>` materializes.

### 11. When to Use
Programmatic DI setup requiring fail-fast option validation.

### 12. When NOT to Use
Standalone non-DI utilities (`new XmlSchemaCache()` + `new XmlSchemaValidator(...)`).
