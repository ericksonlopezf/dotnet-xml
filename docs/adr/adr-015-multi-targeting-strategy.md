# ADR-015: Pure `.NET 10 LTS` (`net10.0`) Runtime Floor Strategy

- **Status:** Accepted (Amended for v2.0.0)
- **Date:** 2026-09-02 (Amended: 2026-12-20)
- **Deciders:** EricksonLopez.Xml.Validation Architecture Team

---

## Context

In `v1.0.0`, the library supported multiple runtime targets. Beginning with `v2.0.0`, the entire `EricksonLopez.*` ecosystem standardizes exclusively on `.NET 10 LTS` (`net10.0`) as a unified modern Long Term Support runtime floor to eliminate legacy conditional compilation branches, minimize build matrix complexity, and leverage C# 14 and `.NET 10` BCL primitives without polyfills.

## Decision

The core library and all verification suites target `.NET 10 LTS` exclusively:
```xml
<TargetFramework>net10.0</TargetFramework>
```
- All language features leverage C# 14 (`<LangVersion>14.0</LangVersion>`) and `<AnalysisLevel>10.0-recommended</AnalysisLevel>`.
- Package validation (`<EnablePackageValidation>true</EnablePackageValidation>`) and deterministic builds ensure strict binary reproducibility.
- Test, Native AOT smoke, and benchmark suites execute deterministically on `net10.0` in CI.

## Consequences

### Positive
- Zero legacy polyfills or `#if` conditional runtime forks.
- Faster, deterministic single-TFM CI, coverage, and mutation verification pipelines.
- Full access to `.NET 10 LTS` runtime, JIT, and Native AOT optimizations.

### Negative
- Consumers remaining on legacy pre-`.NET 10` runtimes continue using the `v1.x` release line until upgrading to `.NET 10 LTS`.
