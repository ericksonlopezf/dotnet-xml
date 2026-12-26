# Level 07: Scalability, Throughput & Memory Efficiency

## Overview

High-throughput systems processing tens of thousands of XML messages per minute require minimal Garbage Collection overhead and zero redundant schema compilation. This level provides empirical performance measurements comparing `EricksonLopez.Xml.Validation` against raw BCL APIs.

---

## 1. Precompiled Schema Cache vs Ad-Hoc BCL Compilation

In standard BCL usage, developers frequently construct and compile `XmlSchemaSet` instances per request:

```csharp
// ANTI-PATTERN: Recompiles schema graph on every incoming request (even with Anti-XXE enforced)
var adHocCache = new XmlSchemaCache();
adHocCache.RegisterSchema(targetNamespace, xsdContent);
var adHocValidator = new XmlSchemaValidator(adHocCache);
adHocValidator.Validate(sampleXml, targetNamespace); // ~14.0 us and ~79 KB allocated per call
```

With precompiled `IXmlSchemaCache`:
```csharp
// BEST PRACTICE: Compiled once at boot, lock-free O(1) concurrent reuse
cache.RegisterSchema(targetNamespace, xsdContent);
validator.Validate(sampleXml, targetNamespace); // ~1.6 us and ~6.1 KB on Stream/Span (~8.8x faster)
```

---

## 2. Reduced-Allocation Validation via `ReadOnlySpan<byte>`

When consuming raw UTF-8 payloads directly from network sockets, Kestrel pipes, or Kafka/RabbitMQ consumer buffers:

```csharp
ReadOnlySpan<byte> utf8Bytes = messageBuffer.Span;

// Directly tokenizes UTF-8 bytes without materializing an intermediate managed string on the heap.
// Payload buffer is pinned via `fixed` and wrapped in UnmanagedMemoryStream — no array copy.
Result<bool> result = validator.Validate(utf8Bytes, targetNamespace);
```

- **Heap Allocation Profile**: **0 B** managed-string or payload buffer copies on hot paths. BCL `XmlReader` internal parsing buffers (`~6.18 KB` Gen 0 on .NET 10 vs `~13.55 KB` for `Validate(string)`) still apply.
- **Large Object Heap (LOH)**: Prevents multi-megabyte XML payloads from fragmenting Gen 2 / LOH.

---

## Code Reference
- [`Level07ScalabilityAndThroughput.cs`](https://github.com/ericksonlopezf/dotnet-xml/blob/main/samples/EricksonLopez.Xml.Showcase/Levels/Level07ScalabilityAndThroughput.cs)
