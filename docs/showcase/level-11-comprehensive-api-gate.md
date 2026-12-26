# Level 11: Comprehensive Public API Coverage Gate (`FEAT027`)

## Overview

`Level 11` serves as the executable semantic verification gate complementing `ShowcaseCoverageScanner`. While `Levels 00–10` focus on progressive pedagogy and production scenarios, `Level 11` deterministically exercises every remaining overload, constructor variant, `XmlValidationOptions` boundary, DI fail-fast guard, BOM parity path, multi-file namespace merge, custom `IXmlSchemaCache` LSP fallback, and Native AOT `JsonSerializerContext` serialization.

---

## 1. Options Bounds, Snapshot Immutability & `ProcessInlineSchema`

- Verifies all 5 default property values on `new XmlValidationOptions()`.
- Asserts `ArgumentOutOfRangeException` on `MaxCharactersInDocument = -1` and `MaxErrors = 0`.
- Exercises `MaxCharactersInDocument = 0` (unlimited) and `new XmlSchemaValidator(cache, options, logger: null)`.
- Demonstrates `XmlSchemaValidator` construction-time snapshot immutability by mutating options post-construction.
- Contrasts `ProcessInlineSchema = false` (default inline schema poisoning defense) vs `ProcessInlineSchema = true` (evaluates inline `<xs:schema>` and rejects invalid inline elements with `XmlValidation.SchemaViolation`), serialized via Native AOT `ShowcaseJsonContext`.

---

## 2. DI Overloads & Fail-Fast Options Probe

- Exercises `services.AddXmlValidation(configure: null)` to verify default singleton registration.
- Exercises `services.AddXmlValidation(options => options.MaxErrors = -5)` to confirm immediate `ArgumentOutOfRangeException` fail-fast validation at registration time.

---

## 3. BOM Parity, Precedence, Root Guard & `CloseInput = false`

- Registers and validates BOM-prefixed (`\uFEFF`) XSD and XML strings.
- Confirms `RegisterSchema(ns, ReadOnlySpan<byte>.Empty)` throws `XmlException`.
- Confirms `Validate(ReadOnlySpan<byte>.Empty, unregisteredNs)` returns `XmlValidation.SchemaNotRegistered` before `XmlValidation.XmlMalformed`.
- Verifies undeclared root elements fail with `XmlValidation.SchemaViolation` and `ValidateAsync(stream, ns)` (omitting default `CancellationToken`) leaves streams open (`CanRead == true`).

---

## 4. `RegisterSchemasFromDirectory` Merge & Custom Cache LSP Fallback

- Calls `concreteCache.RegisterSchemasFromDirectory(tempDir)` (default `searchPattern = "*.xsd"`) on two `.xsd` files sharing the same `targetNamespace`, verifying return count `2`, `Count == 1`, and both global root elements declared.
- Calls `customCache.RegisterSchemasFromDirectory(tempDir, "*.xsd")` on a custom `IXmlSchemaCache` implementation to verify the Liskov Substitution Principle stream-registration fallback.

---

## Code Reference
- [`Level11ComprehensiveApiGate.cs`](https://github.com/ericksonlopezf/dotnet-xml/blob/main/samples/EricksonLopez.Xml.Showcase/Levels/Level11ComprehensiveApiGate.cs)
