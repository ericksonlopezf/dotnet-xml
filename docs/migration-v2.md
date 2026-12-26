# Migration Guide — Upgrading to `EricksonLopez.Xml.Validation` v2.0.0 (and Migrating from BCL `System.Xml.Schema`)

This guide covers upgrading from `EricksonLopez.Xml.Validation` **v1.0.0** to **v2.0.0**, as well as migrating legacy `System.Xml.Schema` code to `EricksonLopez.Xml.Validation`.

---

## 1. Upgrading from v1.0.0 to v2.0.0

### 1.1 Pure `.NET 10 LTS` (`net10.0`) Runtime Floor & `EricksonLopez.Result` `4.0.0`

`EricksonLopez.Xml.Validation` `2.0.0` adopts a pure `.NET 10 LTS` (`net10.0`) runtime floor (retiring `net8.0` and `net9.0` multi-targeting). In addition, because `IXmlSchemaValidator` exposes `EricksonLopez.Result.Result<bool>` in its public signatures (`Validate`, `ValidateAsync`), `EricksonLopez.Xml.Validation` `2.0.0` upgrades its direct dependency floor from `EricksonLopez.Result` `3.0.0` to `4.0.0`. Update your Central Package Management (`Directory.Packages.props`) pins to `EricksonLopez.Result` `4.0.0` and `EricksonLopez.Xml.Validation` `2.0.0` alongside your `net10.0` project references:

```xml
<ItemGroup>
  <PackageReference Include="EricksonLopez.Result" />
  <PackageReference Include="EricksonLopez.Xml.Validation" />
</ItemGroup>
```

### 1.2 Fail-Fast Options Validation & `IOptions<XmlValidationOptions>` Integration

In `v2.0.0`, `services.AddXmlValidation(configure)` validates the `configure` delegate immediately at registration time (throwing `ArgumentOutOfRangeException` on invalid `MaxErrors <= 0` or `MaxCharactersInDocument < 0`) and registers the delegate via `services.PostConfigure(configure)` in the standard `Microsoft.Extensions.Options` pipeline.

```csharp
// Throws ArgumentOutOfRangeException immediately at AddXmlValidation(...) if MaxErrors <= 0
services.AddXmlValidation(options =>
{
    options.MaxErrors = 100;
    options.MaxCharactersInDocument = 10_000_000;
    options.TreatWarningsAsErrors = true;
});
```

### 1.3 Immutable `XmlValidationOptions` Snapshot & Unified `MaxErrors` Cap

`XmlSchemaValidator` now snapshots all `XmlValidationOptions` properties at construction time; mutating the `XmlValidationOptions` instance after constructing `XmlSchemaValidator` no longer alters active validator behavior. Additionally, `MaxErrors` now caps the **combined total** of root-element errors, schema content errors, and warnings (so warnings never starve fatal schema errors).

### 1.4 Modality Precedence Parity for `Validate(ReadOnlySpan<byte>, string)`

`Validate(ReadOnlySpan<byte>, string)` now verifies cache registration (`XmlValidation.SchemaNotRegistered`) and internal `IXmlSchemaSetProvider` support (`InvalidOperationException`) **before** rejecting an empty span (`XmlValidation.XmlMalformed`), matching `Validate(string, string)` and `Validate(Stream, string)`.

### 1.5 Structured Logging Key & W3C `xml:*` Attributes

- `[LoggerMessage]` EventIds `1001`–`1005` emit the structured property key `"Namespace"` (previously `"@namespace"`).
- `XmlSchemaValidationFlags.AllowXmlAttributes` is enabled so standard W3C attributes (`xml:lang`, `xml:space`) validate cleanly.

---

## 2. Migrating from Direct BCL `System.Xml.Schema`

### Before: Legacy BCL Approach (Boilerplate, Error-Prone, Insecure Defaults)

```csharp
// LEGACY CODE:
// 1. Repetitive compilation of XmlSchemaSet on every invocation
var schemas = new XmlSchemaSet();
schemas.Add("https://example.com/orders", "orders.xsd");
schemas.Compile();

// 2. Anti-XXE security flags easily omitted
var settings = new XmlReaderSettings
{
    ValidationType = ValidationType.Schema,
    Schemas = schemas
};

// 3. Expensive runtime exceptions used for validation control flow
try
{
    using var reader = XmlReader.Create(new StringReader(xml), settings);
    while (reader.Read()) { }
    Console.WriteLine("Valid");
}
catch (XmlSchemaValidationException ex)
{
    Console.WriteLine($"Invalid: {ex.Message}");
}
catch (XmlException ex)
{
    Console.WriteLine($"Malformed: {ex.Message}");
}
```

### After: Modern Pattern with `EricksonLopez.Xml.Validation`

```csharp
using System;
using EricksonLopez.Xml.Validation;

// 1. Schema registered once in the thread-safe singleton cache
var cache = new XmlSchemaCache();
cache.RegisterSchemaFile("https://example.com/orders", "orders.xsd");

var validator = new XmlSchemaValidator(cache);

// 2. High-performance, XXE-protected validation without exceptions
var result = validator.Validate(xml, "https://example.com/orders");

if (result.IsSuccess)
{
    Console.WriteLine("Valid");
}
else
{
    // Clean, typed error handling
    Console.WriteLine($"Invalid [{result.Error.Code}]: {result.Error.Description}");
}
```

---

## 3. Step-by-Step BCL Migration Checklist

1. **Replace Ad-Hoc `XmlSchemaSet` Instantiations:** Add `services.AddXmlValidation()` to your dependency injection configuration during host startup.
2. **Remove `try/catch (XmlSchemaValidationException)` Blocks:** Convert conditional branches to check `if (result.IsFailure)`.
3. **Remove Manual Anti-XXE Sanitization Code:** The library enforces `DtdProcessing.Prohibit` and `XmlResolver = null` automatically on every code path.
4. **Update Endpoint Error Responses:** Map `result.Error.Code` to standard HTTP status codes (`400 Bad Request` for `XmlValidation.XmlMalformed`, `422 Unprocessable Entity` for `XmlValidation.SchemaViolation`, `404 Not Found` for `XmlValidation.SchemaNotRegistered`).
