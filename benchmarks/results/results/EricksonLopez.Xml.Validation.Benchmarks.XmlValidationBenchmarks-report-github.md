```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.99GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 10.0.404
  [Host]    : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  ShortRun  : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4


```
| Method                    | Job       | Runtime   | IterationCount | LaunchCount | WarmupCount | Mean         | Error        | StdDev     | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|-------------------------- |---------- |---------- |--------------- |------------ |------------ |-------------:|-------------:|-----------:|------:|--------:|-------:|-------:|----------:|------------:|
| ValidateFromString        | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |  8,951.44 ns |   132.245 ns | 117.232 ns |     ? |       ? | 0.9003 | 0.1678 |   75680 B |           ? |
| ValidateFromStream        | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     | 11,362.99 ns |   202.332 ns | 189.262 ns |     ? |       ? | 1.2817 | 0.3052 |  108528 B |           ? |
| ValidateFromSpan          | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     | 11,645.93 ns |   231.660 ns | 568.265 ns |     ? |       ? | 1.2817 | 0.2136 |  108616 B |           ? |
| CacheLookupContainsSchema | .NET 10.0 | .NET 10.0 | Default        | Default     | Default     |     12.00 ns |     0.024 ns |   0.022 ns |     ? |       ? |      - |      - |         - |           ? |
| ValidateFromString        | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromStream        | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromSpan          | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| CacheLookupContainsSchema | .NET 8.0  | .NET 8.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromString        | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromStream        | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromSpan          | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| CacheLookupContainsSchema | .NET 9.0  | .NET 9.0  | Default        | Default     | Default     |           NA |           NA |         NA |     ? |       ? |     NA |     NA |        NA |           ? |
| ValidateFromString        | ShortRun  | .NET 10.0 | 3              | 1           | 3           |  8,869.49 ns | 1,948.606 ns | 106.810 ns |     ? |       ? | 0.9003 | 0.1678 |   75680 B |           ? |
| ValidateFromStream        | ShortRun  | .NET 10.0 | 3              | 1           | 3           | 11,595.60 ns | 1,810.475 ns |  99.238 ns |     ? |       ? | 1.2817 | 0.3052 |  108528 B |           ? |
| ValidateFromSpan          | ShortRun  | .NET 10.0 | 3              | 1           | 3           | 11,407.26 ns | 2,454.015 ns | 134.513 ns |     ? |       ? | 1.2817 | 0.2136 |  108616 B |           ? |
| CacheLookupContainsSchema | ShortRun  | .NET 10.0 | 3              | 1           | 3           |     12.46 ns |     0.568 ns |   0.031 ns |     ? |       ? |      - |      - |         - |           ? |

Benchmarks with issues:
  XmlValidationBenchmarks.ValidateFromString: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  XmlValidationBenchmarks.ValidateFromStream: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  XmlValidationBenchmarks.ValidateFromSpan: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  XmlValidationBenchmarks.CacheLookupContainsSchema: .NET 8.0(Runtime=.NET 8.0, Toolchain=net8.0)
  XmlValidationBenchmarks.ValidateFromString: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  XmlValidationBenchmarks.ValidateFromStream: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  XmlValidationBenchmarks.ValidateFromSpan: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
  XmlValidationBenchmarks.CacheLookupContainsSchema: .NET 9.0(Runtime=.NET 9.0, Toolchain=net9.0)
