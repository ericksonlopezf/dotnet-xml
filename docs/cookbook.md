# Cookbook — EricksonLopez.Xml.Validation

A collection of 10 production-tested recipes for solving real-world XML schema validation, security, and integration challenges in .NET 10 architectures, built 100% on the public API of `EricksonLopez.Xml.Validation`.

---

## Table of Contents

- [Recipe 1: ASP.NET Core Setup with DI and Structured Logging](#recipe-1-aspnet-core-setup-with-di-and-structured-logging)
- [Recipe 2: Asynchronous HTTP Stream Validation in Endpoints](#recipe-2-asynchronous-http-stream-validation-in-endpoints)
- [Recipe 3: Bulk Preloading a Schema Directory at Host Startup](#recipe-3-bulk-preloading-a-schema-directory-at-host-startup)
- [Recipe 4: Reduced-Allocation Validation with ReadOnlySpan&lt;byte&gt;](#recipe-4-reduced-allocation-validation-with-readonlyspanbyte)
- [Recipe 5: Strict XSD Warning Enforcement for Regulatory Compliance](#recipe-5-strict-xsd-warning-enforcement-for-regulatory-compliance)
- [Recipe 6: Neutralizing XXE Injections and XML Entity Expansion Attacks](#recipe-6-neutralizing-xxe-injections-and-xml-entity-expansion-attacks)
- [Recipe 7: Multi-Tenant Schema Handling &amp; Graceful Error Mapping](#recipe-7-multi-tenant-schema-handling--graceful-error-mapping)
- [Recipe 8: Decorator Pattern for Metrics and Telemetry Auditing](#recipe-8-decorator-pattern-for-metrics-and-telemetry-auditing)
- [Recipe 9: Safe Cancellation with CancellationToken on Large Payloads](#recipe-9-safe-cancellation-with-cancellationtoken-on-large-payloads)
- [Recipe 10: Railway-Oriented Programming with Result&lt;T&gt; in Endpoints](#recipe-10-railway-oriented-programming-with-resultt-in-endpoints)

---

## Recipe 1: ASP.NET Core Setup with DI and Structured Logging

### Problem
Integrate XSD schema validation into an ASP.NET Core or .NET Worker host, registering components as singletons and enabling zero-allocation diagnostic logging without per-request compilation overhead.

### Solution
Invoke `services.AddXmlValidation(Action<XmlValidationOptions>)` during host composition and preload schemas into the singleton `IXmlSchemaCache` before serving traffic.

### Complete Code
```csharp
using System;
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddLogging(logging =>
{
    logging.AddConsole();
    logging.SetMinimumLevel(LogLevel.Debug);
});

builder.Services.AddXmlValidation(options =>
{
    options.IncludeWarnings = true;
    options.TreatWarningsAsErrors = false;
    options.MaxCharactersInDocument = 10_000_000;
    options.MaxErrors = 100;
    options.ProcessInlineSchema = false;
});

var app = builder.Build();

var cache = app.Services.GetRequiredService<IXmlSchemaCache>();
cache.RegisterSchema(
    "https://ericksonlopez.dev/schemas/orders",
    """
    <?xml version="1.0" encoding="utf-8"?>
    <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
               targetNamespace="https://ericksonlopez.dev/schemas/orders"
               elementFormDefault="qualified">
      <xs:element name="Order" type="xs:string" />
    </xs:schema>
    """);

await app.RunAsync();
```

### Explanation
`AddXmlValidation` validates the `configure` delegate immediately (fail-fast) using a probe `XmlValidationOptions` instance, registers it via `PostConfigure`, and registers `IXmlSchemaCache` (`XmlSchemaCache`) and `IXmlSchemaValidator` (`XmlSchemaValidator`) with `TryAddSingleton`. `XmlSchemaValidator` snapshots all five option properties at construction time and emits `[LoggerMessage]` events (EventIds `1001`–`1005`) at `LogLevel.Debug`.

### Best Practices
- Register schemas at startup (or in an `IHostedService`) so runtime requests only perform O(1) dictionary lookups.
- Keep `ProcessInlineSchema = false` (default) on untrusted ingress endpoints to prevent inline schema poisoning.

### Common Pitfalls
- Mutating `XmlValidationOptions` after `IXmlSchemaValidator` has already been resolved from DI has no effect because options are snapshotted at validator construction time.

---

## Recipe 2: Asynchronous HTTP Stream Validation in Endpoints

### Problem
Validate an incoming XML payload directly from `HttpRequest.Body` without materializing the entire document into a heap-allocated `string`.

### Solution
Enable request buffering if downstream deserialization needs the stream, and invoke `IXmlSchemaValidator.ValidateAsync(Stream, string, CancellationToken)`.

### Complete Code
```csharp
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public sealed class XmlIngestionHandler
{
    private readonly IXmlSchemaValidator _validator;

    public XmlIngestionHandler(IXmlSchemaValidator validator)
    {
        _validator = validator;
    }

    public async Task<Result<bool>> HandleUploadAsync(
        Stream httpBodyStream,
        string schemaNamespace,
        CancellationToken cancellationToken)
    {
        Result<bool> validationResult = await _validator.ValidateAsync(
            httpBodyStream,
            schemaNamespace,
            cancellationToken);

        if (validationResult.IsFailure)
        {
            return validationResult;
        }

        if (httpBodyStream.CanSeek)
        {
            httpBodyStream.Position = 0;
        }

        return Result<bool>.Success(true);
    }
}
```

### Explanation
`ValidateAsync` creates an async `XmlReader` with `DtdProcessing.Prohibit`, `XmlResolver = null`, and `CloseInput = false`. After asynchronous validation succeeds, seekable streams remain open so callers can rewind (`Position = 0`) and deserialize safely.

### Best Practices
- Pass the HTTP `HttpContext.RequestAborted` token as `cancellationToken` so aborted client connections terminate parsing immediately.
- Rewind seekable streams before passing them to downstream deserializers.

### Common Pitfalls
- Attempting to read `httpBodyStream` downstream without resetting `Position = 0` causes unexpected end-of-file errors because validation advances the stream cursor to EOF.

---

## Recipe 3: Bulk Preloading a Schema Directory at Host Startup

### Problem
Your service maintains multiple `.xsd` files on disk and must compile and register all of them transactionally during application startup.

### Solution
Call the `RegisterSchemasFromDirectory(string directoryPath, string searchPattern = "*.xsd")` extension method on `IXmlSchemaCache`.

### Complete Code
```csharp
using System;
using System.IO;
using EricksonLopez.Xml.Validation;

public static class SchemaBootstrapper
{
    public static int Initialize(IXmlSchemaCache cache, string schemasDirectory)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(schemasDirectory);

        if (!Directory.Exists(schemasDirectory))
        {
            throw new DirectoryNotFoundException($"Schema directory not found: '{schemasDirectory}'.");
        }

        int registered = cache.RegisterSchemasFromDirectory(schemasDirectory, "*.xsd");
        Console.WriteLine($"[Startup] Compiled and registered {registered} XSD schema file(s).");
        return registered;
    }
}
```

### Explanation
`RegisterSchemasFromDirectory` recursively enumerates matching files in deterministic ordinal order, reads each file with Anti-XXE settings, groups schemas by `TargetNamespace`, compiles all groups into `XmlSchemaSet` instances, and atomically commits them to `XmlSchemaCache` only if every file compiles cleanly.

### Best Practices
- Execute bulk directory registration once at startup with fail-fast behavior so misconfigured schema catalogs abort deployment immediately.
- Split large single-namespace XSD definitions cleanly if needed; `XmlSchemaCache` automatically merges multiple files sharing the same `targetNamespace`.

### Common Pitfalls
- Calling `RegisterSchemasFromDirectory` inside request handlers triggers repeated disk I/O and CPU-intensive `XmlSchemaSet.Compile()` execution on every request.

---

## Recipe 4: Reduced-Allocation Validation with ReadOnlySpan&lt;byte&gt;

### Problem
Validate UTF-8 XML payloads arriving in binary network sockets, message broker frames, or pooled buffers (`ArrayPool<byte>`) without allocating intermediate `string` objects on the managed heap.

### Solution
Pass a `ReadOnlySpan<byte>` slice directly to `IXmlSchemaValidator.Validate(ReadOnlySpan<byte>, string)`.

### Complete Code
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public sealed class HighThroughputBufferValidator
{
    private readonly IXmlSchemaValidator _validator;

    public HighThroughputBufferValidator(IXmlSchemaValidator validator)
    {
        _validator = validator;
    }

    public Result<bool> ProcessFrame(byte[] buffer, int length, string targetNamespace)
    {
        ReadOnlySpan<byte> utf8XmlSpan = new ReadOnlySpan<byte>(buffer, 0, length);
        return _validator.Validate(utf8XmlSpan, targetNamespace);
    }
}
```

### Explanation
The `ReadOnlySpan<byte>` overload first checks schema snapshot existence and `IXmlSchemaSetProvider` contract compliance, rejects empty spans with `XmlValidation.XmlMalformed`, and pins the byte buffer via `fixed` to wrap it in an `UnmanagedMemoryStream` with zero managed payload array copying or UTF-16 `string` allocation.

### Best Practices
- Prefer `ReadOnlySpan<byte>` when incoming payloads are already UTF-8 encoded byte slices (such as `ArrayPool<byte>` rentals or Kafka/RabbitMQ frames).
- Avoid transcoding UTF-8 bytes into `string` solely for validation.

### Common Pitfalls
- Assuming `Validate(ReadOnlySpan<byte>.Empty, unregisteredNamespace)` returns `XmlMalformed`; schema registration (`XmlValidation.SchemaNotRegistered`) is checked first for parity with `string` and `Stream` overloads.

---

## Recipe 5: Strict XSD Warning Enforcement for Regulatory Compliance

### Problem
In regulated financial or electronic invoicing pipelines (such as UBL 2.1 or ISO 20022), even non-fatal XSD warnings (for example, from lax `xs:any` extensibility points) must fail validation deterministically.

### Solution
Set `TreatWarningsAsErrors = true` on `XmlValidationOptions` via `AddXmlValidation`.

### Complete Code
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();

services.AddXmlValidation(options =>
{
    options.TreatWarningsAsErrors = true; // Automatically implies IncludeWarnings == true
    options.MaxCharactersInDocument = 5_000_000;
    options.MaxErrors = 50;
    options.ProcessInlineSchema = false;
});

using ServiceProvider sp = services.BuildServiceProvider();
IXmlSchemaCache cache = sp.GetRequiredService<IXmlSchemaCache>();
IXmlSchemaValidator validator = sp.GetRequiredService<IXmlSchemaValidator>();

cache.RegisterSchema(
    "https://ericksonlopez.dev/schemas/warnings",
    """
    <?xml version="1.0" encoding="utf-8"?>
    <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
               targetNamespace="https://ericksonlopez.dev/schemas/warnings"
               elementFormDefault="qualified">
      <xs:element name="ExtensibleMessage">
        <xs:complexType>
          <xs:sequence>
            <xs:any processContents="lax" minOccurs="0" maxOccurs="unbounded" />
          </xs:sequence>
        </xs:complexType>
      </xs:element>
    </xs:schema>
    """);

Result<bool> result = validator.Validate(
    "<ExtensibleMessage xmlns=\"https://ericksonlopez.dev/schemas/warnings\"><Unknown /></ExtensibleMessage>",
    "https://ericksonlopez.dev/schemas/warnings");
Console.WriteLine($"Completed with IsSuccess={result.IsSuccess}");
```

### Explanation
When `TreatWarningsAsErrors` is `true`, `XmlValidationOptions.IncludeWarnings` always evaluates to `true` so warnings cannot be silently dropped, and `XmlSchemaValidator` returns `Error.Validation("XmlValidation.SchemaViolation", ...)` if any warning is recorded. Meanwhile, `MaxErrors` bounds combined errors and warnings, allowing fatal errors to evict buffered warnings if the cap is reached.

### Best Practices
- Set `MaxErrors` to a sensible cap (e.g., `25`–`100`) to protect memory against adversarial payloads generating thousands of schema errors.
- Keep `TreatWarningsAsErrors = true` in strict B2B compliance gateways.

### Common Pitfalls
- Configuring `MaxErrors <= 0` or `MaxCharactersInDocument < 0`, which causes `AddXmlValidation` to throw `ArgumentOutOfRangeException` immediately at startup.

---

## Recipe 6: Neutralizing XXE Injections and XML Entity Expansion Attacks

### Problem
Defend application APIs against XML External Entity (XXE) exfiltration, SSRF, and Billion Laughs exponential entity expansion payloads without relying on caller discipline.

### Solution
Validate all untrusted XML payloads through `IXmlSchemaValidator` prior to deserialization; Anti-XXE (`DtdProcessing.Prohibit`, `XmlResolver = null`) is unconditionally enforced.

### Complete Code
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

var cache = new XmlSchemaCache();
cache.RegisterSchema(
    "https://ericksonlopez.dev/schemas/orders",
    """
    <?xml version="1.0" encoding="utf-8"?>
    <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
               targetNamespace="https://ericksonlopez.dev/schemas/orders"
               elementFormDefault="qualified">
      <xs:element name="Order" type="xs:string" />
    </xs:schema>
    """);

var validator = new XmlSchemaValidator(cache);

string maliciousXml = """
    <?xml version="1.0" encoding="utf-8"?>
    <!DOCTYPE Order [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
    <Order xmlns="https://ericksonlopez.dev/schemas/orders">&xxe;</Order>
    """;

Result<bool> result = validator.Validate(maliciousXml, "https://ericksonlopez.dev/schemas/orders");

if (result.IsFailure && result.Error.Code == "XmlValidation.XmlMalformed")
{
    Console.WriteLine($"XXE payload neutralized: {result.Error.Description}");
}
```

### Explanation
Every internal `XmlReaderSettings` created by `XmlSchemaCache`, `XmlSchemaCacheExtensions`, and `XmlSchemaValidator` sets `DtdProcessing = DtdProcessing.Prohibit` and `XmlResolver = null` (and also clears `schemaSet.XmlResolver = null` before reader creation). Any `<!DOCTYPE ...>` declaration fails immediately with `XmlValidation.XmlMalformed` before entity resolution occurs.

### Best Practices
- Always run `IXmlSchemaValidator` as a perimeter gate before calling `XmlSerializer`, `DataContractSerializer`, or `XDocument.Load`.
- Monitor EventId `1005` (`MalformedXml`) in security logs to detect probing attacks.

### Common Pitfalls
- Trying to parse XML with a permissive `XmlReader` first and only validating afterward; this exposes the parser to XXE before the validator runs.

---

## Recipe 7: Multi-Tenant Schema Handling &amp; Graceful Error Mapping

### Problem
In a multi-tenant integration platform where tenants submit documents targeting different namespaces or schema versions, requests for unsupported namespaces must produce structured HTTP responses without exception overhead.

### Solution
Inspect `result.Error.Code` (`XmlValidation.SchemaNotRegistered`, `XmlValidation.XmlMalformed`, `XmlValidation.SchemaViolation`) and map deterministically to status codes.

### Complete Code
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public sealed class TenantXmlGateway
{
    private readonly IXmlSchemaCache _cache;
    private readonly IXmlSchemaValidator _validator;

    public TenantXmlGateway(IXmlSchemaCache cache, IXmlSchemaValidator validator)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    public (int StatusCode, string Message) ProcessTenantPayload(string tenantNamespace, string xml)
    {
        if (!_cache.ContainsSchema(tenantNamespace))
        {
            return (404, $"Tenant schema '{tenantNamespace}' is not registered.");
        }

        Result<bool> result = _validator.Validate(xml, tenantNamespace);
        if (result.IsSuccess)
        {
            return (200, "Document accepted.");
        }

        return result.Error.Code switch
        {
            "XmlValidation.SchemaNotRegistered" => (404, result.Error.Description),
            "XmlValidation.XmlMalformed" => (400, result.Error.Description),
            "XmlValidation.SchemaViolation" => (422, result.Error.Description),
            _ => (500, result.Error.Description)
        };
    }
}
```

### Explanation
`IXmlSchemaCache.ContainsSchema` provides a zero-allocation O(1) preflight check, while `IXmlSchemaValidator.Validate` returns canonical `Error` descriptors (`Error.NotFound` for `SchemaNotRegistered` and `Error.Validation` for `XmlMalformed` / `SchemaViolation`) ready for RFC 9457 Problem Details mapping.

### Best Practices
- Key tenant-specific schema versions by distinct target namespace URIs (e.g., `https://api.example.com/tenants/{tenant}/v2`).
- Use `IsRootElementDeclared` when multiple root documents share a single namespace and require early root routing.

### Common Pitfalls
- Registering two different XSD documents under the same `targetNamespace` via sequential `RegisterSchema` calls; each call replaces the previous entry for that namespace.

---

## Recipe 8: Decorator Pattern for Metrics and Telemetry Auditing

### Problem
Collect latency histograms and failure counters around XML validation without modifying library internals or violating Native AOT compatibility.

### Solution
Decorate `IXmlSchemaValidator` (never wrap `IXmlSchemaCache` for validator injection, per ADR-017) and register the decorator in DI.

### Complete Code
```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public sealed class TelemetryXmlValidatorDecorator : IXmlSchemaValidator
{
    private readonly IXmlSchemaValidator _inner;

    public TelemetryXmlValidatorDecorator(IXmlSchemaValidator inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    public Result<bool> Validate(string xml, string targetNamespace)
    {
        long start = Stopwatch.GetTimestamp();
        Result<bool> result = _inner.Validate(xml, targetNamespace);
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        Console.WriteLine($"[Telemetry] Validate(string) ns={targetNamespace} success={result.IsSuccess} elapsedMs={elapsed.TotalMilliseconds:F3}");
        return result;
    }

    public Result<bool> Validate(Stream xmlStream, string targetNamespace) =>
        _inner.Validate(xmlStream, targetNamespace);

    public Result<bool> Validate(ReadOnlySpan<byte> utf8Xml, string targetNamespace) =>
        _inner.Validate(utf8Xml, targetNamespace);

    public Task<Result<bool>> ValidateAsync(
        Stream xmlStream,
        string targetNamespace,
        CancellationToken cancellationToken = default) =>
        _inner.ValidateAsync(xmlStream, targetNamespace, cancellationToken);
}
```

### Explanation
`IXmlSchemaValidator` is the public extensibility seam (ADR-017). Because `XmlSchemaValidator` requires its injected `IXmlSchemaCache` to implement the assembly-internal `IXmlSchemaSetProvider`, telemetry, resilience, and metrics decorators should wrap `IXmlSchemaValidator`.

### Best Practices
- Use `Stopwatch.GetTimestamp()` / `Stopwatch.GetElapsedTime()` instead of allocating `Stopwatch` instances on high-throughput paths.
- Forward `IOptions<XmlValidationOptions>` and `ILogger<XmlSchemaValidator>` when manually constructing the inner `XmlSchemaValidator` in DI.

### Common Pitfalls
- Wrapping `XmlSchemaCache` in a custom `IXmlSchemaCache` decorator and passing it to `XmlSchemaValidator`; this throws `InvalidOperationException` at validation time because custom wrappers do not implement internal `IXmlSchemaSetProvider`.

---

## Recipe 9: Safe Cancellation with CancellationToken on Large Payloads

### Problem
Validate large XML streams while aborting promptly when a request timeout expires or a caller disconnects, releasing reader handles cleanly.

### Solution
Pass a `CancellationToken` to `IXmlSchemaValidator.ValidateAsync` and handle `OperationCanceledException` separately from `Result<bool>` failures.

### Complete Code
```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public static class TimeoutValidationHelper
{
    public static async Task<Result<bool>> ValidateWithTimeoutAsync(
        IXmlSchemaValidator validator,
        Stream xmlStream,
        string targetNamespace,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(xmlStream);

        using var cts = new CancellationTokenSource(timeout);

        try
        {
            return await validator.ValidateAsync(xmlStream, targetNamespace, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return Error.Validation("XmlValidation.Cancelled", "XML validation was canceled due to timeout.");
        }
    }
}
```

### Explanation
`ValidateAsync` evaluates `cancellationToken.ThrowIfCancellationRequested()` before acquiring the schema snapshot and again after every `await xmlReader.ReadAsync().ConfigureAwait(false)`. When canceled, it logs EventId `1004` (`LogValidationCancelled`) and propagates `OperationCanceledException`.

### Best Practices
- Always pass `CancellationToken` in async web endpoints and background workers to keep thread-pool and I/O resources bounded under load.
- Catch `OperationCanceledException` at the application boundary when translating cancellations into HTTP `499`/`408` or structured errors.

### Common Pitfalls
- Expecting cancellation to return a failed `Result<bool>`; `ValidateAsync` intentionally throws `OperationCanceledException` per standard .NET async cancellation contracts.

---

## Recipe 10: Railway-Oriented Programming with Result&lt;T&gt; in Endpoints

### Problem
Compose XML schema validation cleanly with downstream domain processing without nested `try/catch` blocks or throwing exceptions for invalid inputs.

### Solution
Evaluate `Result<bool>` returned by `IXmlSchemaValidator` and short-circuit failures into typed `Result<T>` domain responses.

### Complete Code
```csharp
using System;
using EricksonLopez.Result;
using EricksonLopez.Xml.Validation;

public sealed class OrderSubmissionService
{
    private readonly IXmlSchemaValidator _validator;

    public OrderSubmissionService(IXmlSchemaValidator validator)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    public Result<string> SubmitOrder(string xmlPayload, string targetNamespace)
    {
        Result<bool> validationResult = _validator.Validate(xmlPayload, targetNamespace);
        if (validationResult.IsFailure)
        {
            return Result<string>.Failure(validationResult.Error);
        }

        string orderId = $"ORD-{Guid.NewGuid():N}"[..12];
        return Result<string>.Success(orderId);
    }
}
```

### Explanation
Because `IXmlSchemaValidator` models missing schemas, syntax errors, and XSD violations as `Result<bool>` failures, application services can propagate `validationResult.Error` directly across layers without exception unwinding.

### Best Practices
- Keep domain deserialization strictly behind `if (validationResult.IsFailure) return Result<T>.Failure(validationResult.Error);` guards.
- Preserve `validationResult.Error.Code` across service boundaries so presentation layers can map HTTP status codes uniformly.

### Common Pitfalls
- Accessing `validationResult.Value` without checking `validationResult.IsSuccess` first.
