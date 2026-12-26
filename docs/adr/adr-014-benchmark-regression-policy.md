# ADR-014: Continuous Benchmark Regression Policy

- **Status:** Accepted (Amended)
- **Date:** 2026-09-02 (Amended: 2026-09-13)
- **Deciders:** EricksonLopez.Xml.Validation Architecture Team

---

## Context

Performance degradation in foundational libraries cascades into all downstream consumer services. Without automated regression gates in CI, subtle performance regressions (such as accidental string allocations or unnecessary LINQ enumerations) easily escape into production releases.

## Decision

1. We establish a dedicated micro-benchmarks suite (`benchmarks/EricksonLopez.Xml.Validation.Benchmarks`) utilizing BenchmarkDotNet.
2. A CI gate (`benchmark-regression-gate.yml`) runs on PRs touching `src/**` or `benchmarks/**` and compares execution means against the baseline on `main` via `scripts/verify-benchmark-gate.ps1`.
3. If any benchmark exceeds the **5% latency regression threshold** vs. the baseline ceiling or violates the **0 B allocation invariant** for in-memory cache lookups (`CacheLookupContainsSchema`), the CI gate FAILS immediately. Benchmarks explicitly configured with `"ZeroAlloc": false` in `baseline.json` (such as `ValidateFromSpan`, which eliminates payload copies while still incurring internal BCL `XmlReader` Gen 0 buffers) are evaluated strictly against latency thresholds rather than `0 B` heuristics.
4. Deep scheduled weekly benchmarks run on .NET 10 with full memory diagnostics.

## Consequences

### Positive
- Prevents accidental performance or memory allocation regressions from merging.
- Maintains empirical transparency for library throughput and GC metrics.
- Forces architectural accountability on PR authors.

### Negative
- CI runs on shared cloud runners exhibit statistical variance; `baseline.json` maintains a calibrated CI latency ceiling alongside exact deterministic allocation counts (`AllocatedBytes`).
