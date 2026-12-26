# Architectural Boundary Specification: EricksonLopez.Xml.Validation

## 1. Purpose

`EricksonLopez.Xml.Validation` provides enterprise-grade, memory-efficient, Anti-XXE-enforced XSD schema validation and precompiled schema caching for modern .NET applications.

---

## 2. Invariants & Guardrails

1. **Anti-XXE by Default**: Inline DTD processing (`DtdProcessing.Prohibit`) and external entity resolution (`XmlResolver = null`) are mandatory across all execution paths and cannot be disabled via public API.
2. **Zero Exceptions for Schema Violations**: All validation, syntax, and schema errors are mapped functionally to `Result<bool>` with structured error descriptors (`Error.Validation`, `Error.NotFound`, etc.).
3. **Reduced Heap Allocation**: Direct validation of `ReadOnlySpan<byte>` eliminates intermediate string allocations when parsing XML from network buffers or UTF-8 byte streams.
4. **Native AOT & Trimming Safety**: Built with `IsAotCompatible=true` and `EnableTrimAnalyzer=true`. Zero reflection over arbitrary types.
5. **Thread Safety**: The precompiled schema cache (`XmlSchemaCache`) is internally backed by a thread-safe `ConcurrentDictionary` and supports concurrent read/write operations without external locking.

---

## 3. Explicit Boundary Exclusions

- **No Schematron / RelaxNG / W3C XSD 1.1 / XML 1.1 Support**: Confined strictly to W3C XML 1.0 (Fifth Edition) and W3C XML Schema Definition Language (XSD) 1.0 Part 1 & Part 2 supported by `System.Xml.Schema` (see ADR-005). XSD 1.1 constructs (`xs:assert`, `xs:alternative`, `xs:openContent`) are not supported by the .NET BCL XSD engine.
- **No In-Place DOM Mutation or XSLT**: Focuses purely on forward-only pull-streaming schema validation (`XmlReader` with `CloseInput = false`), not `XmlDocument`/`XDocument` manipulation, XPath querying, or `XslCompiledTransform` execution.
- **No XML Cryptography (XMLDSig / C14N / XAdES) or Object Serialization**: Does not sign, canonicalize, or deserialize XML payloads (`SignedXml`, `XmlSerializer`, `DataContractSerializer`); operates as a non-destructive read-only perimeter validator upstream of application deserializers.
