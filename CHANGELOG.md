# Changelog

All notable changes to `EricksonLopez.Xml.Validation` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [2.0.0] - 2026-12-26
### Breaking Changes

- **BC-001: Removal of `net8.0` and `net9.0` Target Frameworks (Pure `.NET 10 LTS` Floor)**
  - **Component**: `TargetFramework` (`Directory.Build.props:21`, `src/EricksonLopez.Xml.Validation/EricksonLopez.Xml.Validation.csproj:5`)
  - **Previous State**: `EricksonLopez.Xml.Validation` `1.0.0` multi-targeted `net8.0;net9.0;net10.0`.
  - **Current State**: `EricksonLopez.Xml.Validation` `2.0.0` targets exclusively `net10.0` with `<LangVersion>14.0</LangVersion>`, `<AnalysisLevel>10.0-recommended</AnalysisLevel>`, and `<ImplicitUsings>disable</ImplicitUsings>`.
  - **Impact**: Compile-time and NuGet restore breaking change (`NU1202`): projects targeting `net8.0` or `net9.0` cannot install or reference `EricksonLopez.Xml.Validation` `2.0.0`.
  - **Migration**: Upgrade consuming projects to `<TargetFramework>net10.0</TargetFramework>` before upgrading to `EricksonLopez.Xml.Validation` `2.0.0`. See [`docs/migration-v2.md`](docs/migration-v2.md).
    ```xml
    <!-- Before -->
    <TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>

    <!-- After -->
    <TargetFramework>net10.0</TargetFramework>
    ```

- **BC-002: Transitive `EricksonLopez.Result` `3.0.0` to `4.0.0` Major Dependency Upgrade**
  - **Component**: `IXmlSchemaValidator` (`src/EricksonLopez.Xml.Validation/IXmlSchemaValidator.cs:34-77`, `Directory.Packages.props:8`)
  - **Previous State**: `EricksonLopez.Xml.Validation` `1.0.0` depended on `EricksonLopez.Result` `3.0.0` for all `Result<bool>` return types across `Validate` and `ValidateAsync`.
  - **Current State**: `EricksonLopez.Xml.Validation` `2.0.0` upgrades its public dependency floor to `EricksonLopez.Result` `4.0.0`, propagating `4.0.0` `Result<T>` and `Error` contracts across `IXmlSchemaValidator` and `XmlSchemaValidator`.
  - **Impact**: Binary and compile-time breaking change for assemblies compiled against `EricksonLopez.Result` `3.0.0` or callers invoking removed `3.0.0` `Result<T>`/`Error` members.
  - **Migration**: Pin `EricksonLopez.Result` `4.0.0` in `Directory.Packages.props` and migrate any `Result<bool>`/`Error` consumers to `4.0.0` APIs.
    ```csharp
    // Before: EricksonLopez.Result 3.0.0 pin in consumer Directory.Packages.props
    // <PackageVersion Include="EricksonLopez.Result" Version="3.0.0" />
    using EricksonLopez.Result;
    using EricksonLopez.Xml.Validation;

    Result<bool> outcome = validator.Validate(xml, ns);

    // After: EricksonLopez.Result 4.0.0 pin alongside net10.0
    // <PackageVersion Include="EricksonLopez.Result" Version="4.0.0" />
    using EricksonLopez.Result;
    using EricksonLopez.Xml.Validation;

    Result<bool> outcome = validator.Validate(xml, ns);
    ```

- **BC-003: `AddXmlValidation(configure)` Fail-Fast Probe and `PostConfigure` Options Pipeline**
  - **Component**: `XmlValidationServiceCollectionExtensions.AddXmlValidation` (`src/EricksonLopez.Xml.Validation/XmlValidationServiceCollectionExtensions.cs:55-81`)
  - **Previous State**: When `configure` was non-null, `AddXmlValidation` mutated an isolated local `XmlValidationOptions` instance without registering into `IOptions<XmlValidationOptions>`, ignoring external `services.Configure<XmlValidationOptions>` calls and deferring validation until `IXmlSchemaValidator` resolution.
  - **Current State**: `AddXmlValidation(services, configure)` validates `configure` immediately against a temporary `XmlValidationOptions` probe at registration time (throwing `ArgumentOutOfRangeException` eagerly on invalid values), registers `configure` via `services.PostConfigure(configure)`, and resolves `IOptions<XmlValidationOptions>.Value` when constructing `XmlSchemaValidator`.
  - **Impact**: Configuration/DI and behavioral breaking change: invalid option callbacks throw immediately inside `AddXmlValidation`, `configure` executes twice (probe plus `IOptions` construction), and `IOptions<XmlValidationOptions>` now reflects `AddXmlValidation` configuration.
  - **Migration**: Keep `configure` delegates idempotent and side-effect-free, and handle invalid option exceptions around `AddXmlValidation` registration rather than container resolution.
    ```csharp
    // Before: Invalid option deferred until first GetRequiredService<IXmlSchemaValidator>()
    using EricksonLopez.Xml.Validation;
    using Microsoft.Extensions.DependencyInjection;

    var services = new ServiceCollection();
    services.AddXmlValidation(options => options.MaxErrors = 0); // did not throw here in v1.0.0

    // After: Fails fast at registration time and composes with IOptions<XmlValidationOptions>
    using EricksonLopez.Xml.Validation;
    using Microsoft.Extensions.DependencyInjection;

    var services = new ServiceCollection();
    services.AddXmlValidation(options =>
    {
        options.MaxErrors = 100;
        options.MaxCharactersInDocument = 10_000_000;
    });
    ```

- **BC-004: Construction-Time Immutable Snapshot of `XmlValidationOptions` in `XmlSchemaValidator`**
  - **Component**: `XmlSchemaValidator` (`src/EricksonLopez.Xml.Validation/XmlSchemaValidator.cs:29-33,63-78`)
  - **Previous State**: `XmlSchemaValidator` stored a live mutable reference to the caller-supplied `XmlValidationOptions` instance (`_options`) and re-read its properties on every validation invocation.
  - **Current State**: `XmlSchemaValidator` captures `IncludeWarnings`, `TreatWarningsAsErrors`, `MaxCharactersInDocument`, `MaxErrors`, and `ProcessInlineSchema` into immutable `readonly` fields at construction time.
  - **Impact**: Behavioral breaking change: mutating an `XmlValidationOptions` instance after constructing `new XmlSchemaValidator(cache, options)` no longer alters subsequent validations.
  - **Migration**: Configure all `XmlValidationOptions` properties prior to instantiating `XmlSchemaValidator`, or construct a new `XmlSchemaValidator` when option values change.
    ```csharp
    // Before: Post-construction mutation affected subsequent Validate calls
    using EricksonLopez.Xml.Validation;

    var options = new XmlValidationOptions { TreatWarningsAsErrors = false };
    var validator = new XmlSchemaValidator(cache, options);
    options.TreatWarningsAsErrors = true; // mutated live validator behavior in v1.0.0

    // After: Configure options before constructing XmlSchemaValidator
    using EricksonLopez.Xml.Validation;

    var options = new XmlValidationOptions { TreatWarningsAsErrors = true };
    var validator = new XmlSchemaValidator(cache, options);
    ```

- **BC-005: `Validate(ReadOnlySpan<byte>, string)` Precondition Precedence Reordering**
  - **Component**: `XmlSchemaValidator.Validate(ReadOnlySpan<byte>, string)` (`src/EricksonLopez.Xml.Validation/XmlSchemaValidator.cs:124-149`)
  - **Previous State**: Checked `utf8Xml.IsEmpty` before resolving the schema snapshot from `IXmlSchemaCache`, returning `XmlValidation.XmlMalformed` for an empty span even when `targetNamespace` was unregistered or the cache did not implement `IXmlSchemaSetProvider`.
  - **Current State**: Evaluates `TryGetSchemaSnapshot(targetNamespace, ...)` before checking `utf8Xml.IsEmpty`, returning `XmlValidation.SchemaNotRegistered` (EventId `1001`) or throwing `InvalidOperationException` on non-provider caches first, matching `string` and `Stream` overloads.
  - **Impact**: Behavioral breaking change: callers passing `ReadOnlySpan<byte>.Empty` with an unregistered namespace or custom `IXmlSchemaCache` receive `XmlValidation.SchemaNotRegistered` or `InvalidOperationException` instead of `XmlValidation.XmlMalformed`.
  - **Migration**: Ensure the target schema is registered in `XmlSchemaCache` before asserting `XmlValidation.XmlMalformed` on empty `ReadOnlySpan<byte>` payloads.
    ```csharp
    // Before: Empty span returned XmlValidation.XmlMalformed even when schema was unregistered
    using System;
    using EricksonLopez.Result;
    using EricksonLopez.Xml.Validation;

    Result<bool> r = validator.Validate(ReadOnlySpan<byte>.Empty, "https://example.com/missing");
    // v1.0.0: r.Error.Code == "XmlValidation.XmlMalformed"

    // After: Register schema first; unregistered namespaces consistently return SchemaNotRegistered
    using System;
    using EricksonLopez.Result;
    using EricksonLopez.Xml.Validation;

    cache.RegisterSchema("https://example.com/orders", ordersXsd);
    Result<bool> r = validator.Validate(ReadOnlySpan<byte>.Empty, "https://example.com/orders");
    // v2.0.0: r.Error.Code == "XmlValidation.XmlMalformed" (and SchemaNotRegistered if missing)
    ```

- **BC-006: Unified `MaxErrors` Cap Across Root-Element Errors, Schema Errors, and Warnings**
  - **Component**: `XmlSchemaValidator.ValidateRootElement` / `AddError` / `CreateValidationSettings` (`src/EricksonLopez.Xml.Validation/XmlSchemaValidator.cs:274-303,369-379`)
  - **Previous State**: Root-element errors bypassed `MaxErrors`, and `errors` and `warnings` each maintained independent `MaxErrors` budgets (allowing up to `2 * MaxErrors + 1` total diagnostics).
  - **Current State**: `AddError` enforces `errors.Count < _maxErrors` and `errors.Count + warnings.Count < _maxErrors` (evicting trailing warnings when new errors arrive), and warnings are skipped once `errors.Count + warnings.Count >= _maxErrors`.
  - **Impact**: Behavioral breaking change: when warnings and schema errors co-occur near `MaxErrors`, fewer warnings are retained in `Error.Description` (warnings can no longer exceed the shared `MaxErrors` budget or starve fatal errors).
  - **Migration**: Increase `XmlValidationOptions.MaxErrors` if both full warning lists and multiple schema errors must be retained simultaneously.
    ```csharp
    // Before: MaxErrors = 1 still allowed 1 root error + 1 schema error + 1 warning
    using EricksonLopez.Xml.Validation;

    var options = new XmlValidationOptions { MaxErrors = 1, IncludeWarnings = true };

    // After: Increase MaxErrors to accommodate combined error + warning budget
    using EricksonLopez.Xml.Validation;

    var options = new XmlValidationOptions { MaxErrors = 10, IncludeWarnings = true };
    ```

- **BC-007: `[LoggerMessage]` Structured Property Key Renamed from `@namespace` to `Namespace`**
  - **Component**: `XmlSchemaValidator` `[LoggerMessage]` EventIds `1001`–`1005` (`src/EricksonLopez.Xml.Validation/XmlSchemaValidator.cs:384-403`)
  - **Previous State**: All five `[LoggerMessage]` partial methods declared parameter `string @namespace`, emitting structured log state key `"@namespace"`.
  - **Current State**: Parameter renamed to `string Namespace`, emitting structured log state key `"Namespace"` across EventIds `1001`–`1005`.
  - **Impact**: Behavioral/telemetry breaking change: structured log sinks, queries, or tests inspecting `StructuredState` for `"@namespace"` no longer match and receive `"Namespace"`.
  - **Migration**: Update log ingestion queries and test assertions from `"@namespace"` to `"Namespace"`.
    ```csharp
    // Before: Structured log state key included verbatim @ prefix
    using System;
    using System.Collections.Generic;
    using System.Linq;

    bool hasLegacyKey = structuredState.Any(kvp => string.Equals(kvp.Key, "@namespace", StringComparison.Ordinal));

    // After: Structured log state key uses canonical PascalCase name
    using System;
    using System.Collections.Generic;
    using System.Linq;

    bool hasCanonicalKey = structuredState.Any(kvp => string.Equals(kvp.Key, "Namespace", StringComparison.Ordinal));
    ```

### Changed
- **Synchronous `XmlReader` Allocation & Throughput Optimization**: Synchronous validation paths (`string`, `Stream`, `ReadOnlySpan<byte>`) configure `XmlReaderSettings.Async = false` (reserving `Async = true` exclusively for `ValidateAsync`), reducing per-validation heap allocations by **81%–94%** (`108.6 KB` down to `6.1 KB` on `Stream`/`Span`) and nearly doubling synchronous throughput.
- **Standard `xml:*` Attributes & Flags Cleanup**: Restored `XmlSchemaValidationFlags.AllowXmlAttributes` so W3C standard attributes (`xml:lang`, `xml:space`) validate cleanly, and removed no-op `ProcessSchemaLocation` under `XmlResolver = null`.
- **MSBuild, SDK & Architecture Test Governance**: Pinned pure `<TargetFramework>net10.0</TargetFramework>`, `<LangVersion>14.0</LangVersion>`, `<AnalysisLevel>10.0-recommended</AnalysisLevel>`, `<ImplicitUsings>disable</ImplicitUsings>`, and `global.json` (`10.0.100`, `latestFeature`, `allowPrerelease: false`), and migrated `EricksonLopez.Xml.Validation.ArchitectureTests` from `NetArchTest.Rules` to deterministic BCL `System.Reflection` and `System.Reflection.Metadata` assertions.

### Fixed
- **Concurrency Snapshot Isolation (`XML-CONC-001`)**: `XmlSchemaCache` and `XmlSchemaValidator` resolve `(XmlSchemaSet, GlobalElements)` atomically in a single dictionary lookup via `IXmlSchemaSetProvider`, eliminating false `XmlValidation.SchemaViolation` root-element errors when `Clear()` or `RegisterSchema()` executes concurrently with in-flight validations.
- **UTF-8 BOM Parity on String Overloads**: `Validate(string, string)` and `RegisterSchema(string, string)` skip a single leading `U+FEFF` BOM character for parity with `Stream` and `ReadOnlySpan<byte>`.
- **Transactional Directory Registration**: `RegisterSchemasFromDirectory` compiles all discovered namespace groups before mutating `XmlSchemaCache`, guaranteeing all-or-nothing atomicity if any `.xsd` file fails compilation.

### Security
- **Adversarial Corpus & Threat-Model Verification**: Added 23 curated fuzzing/security corpus vectors and regression tests verifying Anti-XXE (`DtdProcessing.Prohibit`, `XmlResolver = null`), zero TCP network egress, Billion Laughs/Quadratic Blowup rejection, malformed UTF-8 sequences, and reserved `xmlns` prefix rejections across all four input modalities.

## [1.0.0] - 2026-09-23

### Added
- **Core Schema Cache Engine (`IXmlSchemaCache`, `XmlSchemaCache`, `XmlSchemaCacheExtensions`):**
  - Thread-safe in-memory cache backed by `ConcurrentDictionary<string, SchemaCacheEntry>` with pre-indexed global elements for $O(1)$ root element declaration lookups (`IsRootElementDeclared`).
  - Strict Anti-XXE defense during compilation (`XmlSchemaSet.XmlResolver = null`, `DtdProcessing.Prohibit`).
  - Zero-allocation memory optimization in `RegisterSchema(string, ReadOnlySpan<byte>)` leveraging native memory pointers (`fixed`) and `UnmanagedMemoryStream`.
  - Overloads for registering schemas from `string`, `Stream`, and `ReadOnlySpan<byte>` (UTF-8).
  - High-level extension methods in `XmlSchemaCacheExtensions` for file registration (`RegisterSchemaFile`) and recursive directory scanning (`RegisterSchemasFromDirectory`) with multi-file namespace grouping.
  - Architectural boundary segregation per ADR-017: internal `IXmlSchemaSetProvider` isolates mutable `XmlSchemaSet` instances from external mutation while supplying precompiled schemas to the engine.
  - Cache lookup and query methods: `ContainsSchema`, `Count`, `IsRootElementDeclared`, and `Clear`.
- **Validation Engine (`IXmlSchemaValidator`, `XmlSchemaValidator`):**
  - High-performance XSD validation engine enforcing Anti-XXE (`DtdProcessing.Prohibit`, `XmlResolver = null`) across all code paths.
  - Multi-modal document validation: `string`, `Stream`, `ReadOnlySpan<byte>` (zero intermediate heap allocations via direct `UnmanagedMemoryStream`), and asynchronous streaming (`ValidateAsync` with `CancellationToken`).
  - Strict root element declaration verification (`ValidateRootElement`) before document body streaming.
  - Optimized stream validation path directly executing `XmlReader.Create(Stream)` with `leaveOpen: true` preserving XML encoding declarations.
  - Configurable schema warning event emission via `XmlSchemaValidationFlags.ReportValidationWarnings`.
  - Structured error reporting using `EricksonLopez.Result.Result<bool>` (no exceptions for schema violations, malformed XML, or missing schemas).
  - Fine-grained error metadata including line number and line position from `IXmlLineInfo`.
  - Zero-allocation diagnostic logging using C# compiler `[LoggerMessage]` partial methods (Event IDs 1001–1005).
- **Configuration & Dependency Injection:**
  - `XmlValidationOptions` class supporting `IncludeWarnings`, `TreatWarningsAsErrors`, DoS mitigation controls `MaxCharactersInDocument` (default 10M characters) and `MaxErrors` (default 100 errors), and `ProcessInlineSchema` (default `false`).
  - `IServiceCollection.AddXmlValidation()` extension methods using `TryAddSingleton` for registering `IXmlSchemaCache` and `IXmlSchemaValidator`.
- **Reference Implementation & Showcase (`samples/EricksonLopez.Xml.Showcase`):**
  - 11 progressive executable levels (Levels 00 to 10) demonstrating threat modeling, quick start, DI, enterprise schema patterns (schemas inspired by UBL 2.1 e-Invoice & ISO 20022 `pain.001` — simplified for demonstration purposes), advanced modalities, concurrency, error handling, micro-benchmarks, decorators, queue boundaries, and perimeter defensive pipelines.
  - Matching technical documentation for all showcase levels in `docs/showcase/`.
- **Automated Verification & Quality Gates:**
  - 193 unit and integration tests per target framework (579 total) covering concurrent reads/writes, cancellation, DI, warning reporting, DoS prevention limits, adversarial security attacks, and malformed XML.
  - Dedicated Architecture Testing suite (`tests/EricksonLopez.Xml.Validation.ArchitectureTests`) enforcing naming, sealing, and dependency boundaries via NetArchTest (6 tests per framework, 18 total).
  - Comprehensive Benchmark suite (`benchmarks/EricksonLopez.Xml.Validation.Benchmarks`) evaluating throughput, allocations, and schema cache latency under BenchmarkDotNet.
  - Automated benchmark regression gate script (`scripts/verify-benchmark-gate.ps1`) and GitHub Actions workflow (`.github/workflows/benchmark-regression-gate.yml`) asserting zero heap allocations and $\le 5\%$ latency variance.
  - Automated zero-tolerance repository compliance verification suite (`scripts/verify-compliance.ps1`).
  - Mutation testing quality gate verification scripts and automated Stryker reporting (`scripts/verify-mutation-gate.js`, `scripts/record-stryker-result.js`).
  - Native AOT publish smoke verification project (`tests/EricksonLopez.Xml.Validation.AotTest`).
  - Comprehensive testing and mutation testing roadmap guide `docs/testing-roadmap.md`.
- **Build, Security & Packaging:**
  - Strongly named assembly signed with `EricksonLopez.snk` (`PublicKeyToken=f3a287785b2818a1`).
  - Multi-targeting for `net8.0`, `net9.0`, and `net10.0`.
  - Native AOT compatibility (`IsAotCompatible=true`, `EnableTrimAnalyzer=true`).
  - Deterministic builds and SourceLink integration.
  - Official NuGet package branding icon (`icon.png`) and MSBuild packaging integration (`<PackageIcon>icon.png</PackageIcon>`).
  - Central Package Management (`Directory.Packages.props`).
  - Sigstore Provenance Attestation (`actions/attest-build-provenance`) and NuGet Trusted Publishing via OIDC (`NuGet/login`) configured in `publish.yml`.
- **Architectural Documentation:**
  - Formal Architecture Decision Records (ADR-001 through ADR-017) in `docs/adr/`.
  - Dedicated engineering guide `docs/build-and-quality.md` and package specification `docs/package-ecosystem.md`.
  - Complete architecture, API reference, performance, best practices, cookbook, and troubleshooting guides in `docs/`.

[Unreleased]: https://github.com/ericksonlopezf/dotnet-xml/compare/v2.0.0...HEAD
[2.0.0]: https://github.com/ericksonlopezf/dotnet-xml/compare/v1.0.0...v2.0.0
[1.0.0]: https://github.com/ericksonlopezf/dotnet-xml/releases/tag/v1.0.0
