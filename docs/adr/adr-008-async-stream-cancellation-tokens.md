# ADR-008: Asynchronous Streaming Validation with Cooperative Cancellation

- **Status:** Accepted
- **Date:** 2026-09-02
- **Deciders:** EricksonLopez.Xml.Validation Architecture Team

---

## Context

Validating multi-megabyte XML files synchronously blocks calling threads, creating thread-pool starvation under high concurrent load in web applications. Furthermore, long-running validations must honor client disconnects and timeout bounds to prevent resource exhaustion attacks.

## Decision

We expose asynchronous stream validation that accepts a mandatory `CancellationToken`:

```csharp
public Task<Result<bool>> ValidateAsync(
    Stream xmlStream,
    string targetNamespace,
    CancellationToken cancellationToken = default);
```

The implementation configures `XmlReaderSettings.Async = true` exclusively on `ValidateAsync` (keeping `Async = false` on synchronous `Validate` overloads to avoid allocating 64 KB async reader buffers) and performs cooperative cancellation checks before schema lookup and after each `await xmlReader.ReadAsync().ConfigureAwait(false)` iteration. Note that while `XmlReader.ReadAsync()` itself does not accept a `CancellationToken` in the .NET BCL, callers reading untrusted network sockets should pair `CancellationToken` with transport-level read timeouts (e.g., Kestrel request body data-rate limits).

## Consequences

### Positive
- Non-blocking I/O execution suitable for ASP.NET Core request pipelines.
- Immediate resource reclaim when clients abort HTTP requests or timeouts trigger.
- Protects services against denial-of-service through oversized XML payloads.

### Negative
- Asynchronous XML reader state machines incur minor async state machine allocation overhead compared to raw synchronous readers.
