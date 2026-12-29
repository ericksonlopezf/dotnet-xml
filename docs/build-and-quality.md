# Build, Quality Gates & CI/CD Specification — EricksonLopez.Xml.Validation

Comprehensive engineering specification for solution compilation, testing harness, automated quality gates, CI/CD pipelines, and supply chain security for `EricksonLopez.Xml.Validation`.

---

## 1. System Overview & Build Architecture

`EricksonLopez.Xml.Validation` implements a deterministic, zero-tolerance build and verification lifecycle. Compilation policies, Roslyn analyzer levels, warning escalation, and package dependencies are centrally controlled via MSBuild properties and Central Package Management (CPM).

```mermaid
flowchart TD
    subgraph CentralConfig ["1. Central Build & Dependency Governance"]
        Props["Directory.Build.props\n(WarningsAsErrors, Level 5, AOT, Strong Naming)"]
        CPM["Directory.Packages.props\n(Central Package Management - Locked Versions)"]
        Global["global.json\n(.NET SDK 10.0.100 pinned)"]
    end

    subgraph CIOrchestration ["2. GitHub Actions CI & Quality Gates"]
        Trigger["Triggers: push / pull_request / tags / dispatch"]
        CompGate["Compliance Gate\n(scripts/verify-compliance.ps1)"]
        BuildTest["Build & Test Reusable Workflow\n(Pure net10.0 LTS)"]
        AotSmoke["NativeAOT Smoke Test\n(Linux x64 native binary execution)"]
        StrykerGate["Mutation Testing Gate\n(Stryker.NET >= 95% threshold)"]
        BenchGate["Benchmark Regression Gate\n(0 B heap allocation, <= 5% latency delta)"]
    end

    subgraph PackagingAndRelease ["3. Packaging & Supply Chain Security"]
        Pack["dotnet pack -c Release\n(Package Generation & XML Documentation)"]
        Sign["Strong Name Signing\n(Committed EricksonLopez.snk, PublicSign=false)"]
        Sigstore["Sigstore Attestation\n(actions/attest-build-provenance v4.2.2)"]
        Oidc["NuGet OIDC Trusted Publishing\n(NuGet/login v1.2.0 - No static API keys)"]
        GhRel["GitHub Releases\n(Automated tag release & notes)"]
    end

    CentralConfig --> CIOrchestration
    CIOrchestration --> PackagingAndRelease
```

---

## 2. Central MSBuild Configuration (`Directory.Build.props`)

Every project across the repository inherits unified compilation rules from [`Directory.Build.props`](../Directory.Build.props):

| MSBuild Property | Configured Value | Architectural Rationale |
|---|---|---|
| `<TargetFramework>` | `net10.0` | Pure `.NET 10 LTS` runtime floor with zero legacy polyfills. |
| `<LangVersion>` | `14.0` | Pins C# 14 language features deterministically across all build targets. |
| `<Nullable>` | `enable` | Enforces non-nullable reference types and Roslyn static nullability analysis. |
| `<ImplicitUsings>` | `disable` | Enforces explicit namespace imports across all C# files for deterministic symbol resolution. |
| `<TreatWarningsAsErrors>` | `true` | Zero-tolerance compiler policy: any warning immediately fails the build. |
| `<WarningLevel>` | `5` | Enables highest standard Roslyn compiler diagnostic level. |
| `<AnalysisLevel>` | `10.0-recommended` | Pins .NET 10 recommended code quality and style analyzers deterministically. |
| `<IsAotCompatible>` | `true` | Validates Native AOT readiness during Roslyn compilation. |
| `<EnableTrimAnalyzer>` | `true` | Analyzes code paths for intermediate language (IL) trimming compatibility. |
| `<GenerateDocumentationFile>` | `true` | Emits XML documentation comments (`.xml`) for IDE IntelliSense on library projects. |
| `<ManagePackageVersionsCentrally>` | `true` | Activates NuGet Central Package Management (CPM). |
| `<NoWarn>` | *None* | Zero-tolerance warning policy; all compiler and analyzer diagnostics are remediated without suppression. |

---

## 3. Build & Test Process

### 3.1 Build Lifecycle: Restore → Build → Test → Coverage → Pack

The standard build lifecycle proceeds through deterministic phases:

```mermaid
sequenceDiagram
    autonumber
    participant Dev as Developer / CI Runner
    participant MSBuild as MSBuild Engine
    participant CPM as Directory.Packages.props
    participant Snk as Strong Name Key (EricksonLopez.snk)
    participant Tests as Test Assemblies (xUnit/Coverlet)
    participant Artifacts as Artifact Repository

    Dev->>MSBuild: dotnet restore EricksonLopez.Xml.slnx
    MSBuild->>CPM: Resolve pinned dependency versions
    Dev->>MSBuild: dotnet build EricksonLopez.Xml.slnx -c Release
    MSBuild->>Snk: Cryptographically sign assemblies (if key exists)
    MSBuild-->>Dev: Compiled binaries (net10.0)
    Dev->>Tests: dotnet test EricksonLopez.Xml.slnx -c Release --collect:"XPlat Code Coverage"
    Tests-->>Dev: trx test results + opencover/cobertura coverage
    Dev->>MSBuild: dotnet pack src/EricksonLopez.Xml.Validation -c Release
    MSBuild->>Artifacts: Emit EricksonLopez.Xml.Validation.<version>.nupkg
```

### 3.2 Debug vs. Release Configurations

- **`Debug`**:
  - Full debugging symbols (`portable` PDBs) with unoptimized code generation.
  - Used for local interactive debugging and stepping through schema compilation state machines.
- **`Release`**:
  - Full compiler optimization (`/optimize+`) enabled.
  - XML documentation file emitted (`EricksonLopez.Xml.Validation.xml`).
  - Strict warning escalation (`TreatWarningsAsErrors=true`) enforced.
  - Required for packaging, benchmarking, mutation testing, and production deployment.

### 3.3 Strong Name Signing Architecture (Standard 2A)

Assemblies are strong-name signed using the committed [`EricksonLopez.snk`](../EricksonLopez.snk) key pair (`596` bytes, `PublicKeyToken=f3a287785b2818a1`) governed by [`Directory.Build.props`](../Directory.Build.props):

```xml
<SignAssembly Condition="'$(STRYKER_MUTATION_RUN)' == 'true' or '$(StrykerMutationRun)' == 'true'">false</SignAssembly>
<SignAssembly Condition="'$(STRYKER_MUTATION_RUN)' != 'true' and '$(StrykerMutationRun)' != 'true' and Exists('$(MSBuildThisFileDirectory)EricksonLopez.snk')">true</SignAssembly>
<PublicSign>false</PublicSign>
<AssemblyOriginatorKeyFile Condition="'$(SignAssembly)' == 'true' and Exists('$(MSBuildThisFileDirectory)EricksonLopez.snk')">$(MSBuildThisFileDirectory)EricksonLopez.snk</AssemblyOriginatorKeyFile>
<AssemblyOriginatorKeyFile Condition="'$(SignAssembly)' != 'true'"></AssemblyOriginatorKeyFile>
<PublicKey Condition="'$(SignAssembly)' == 'true'">0024000004800000940000000602000000240000525341310004000001000100655c867cb6d2e3a8d53e10d858994a49ea6b428de6e1e2eec19c71f0409345a7bf1649e9208282982347d90153f237f1aef003468e4a913598faa0b96815de53ede401790587fef88c7869884cdbf4372e74a44facf7dd6995e9b832285f8c548f531e1886d6712632139b617cd4f13988021b7cc32b5c3af18f52e19ae2a6cc</PublicKey>
<PublicKey Condition="'$(SignAssembly)' != 'true'"></PublicKey>
<DefineConstants Condition="'$(SignAssembly)' == 'true'">$(DefineConstants);SIGN_ASSEMBLY</DefineConstants>
```

No `SNK_KEY` secret decoding step exists in any GitHub Actions workflow (`0` `SNK_KEY` references across `.github/workflows/*.yml`). Under `STRYKER_MUTATION_RUN=true`, strong-name signing is temporarily disabled to avoid Roslyn in-memory compilation failures during mutation analysis, while all standard local and CI builds produce full strong-name signatures (`PublicSign=false`) with deterministic `InternalsVisibleTo` key propagation.

---

## 4. GitHub Actions Workflows Inventory

The repository configures 10 specialized GitHub Actions workflows located in `.github/workflows/`:

| # | Workflow File | Workflow Name | Trigger(s) | Primary Purpose |
|---|---|---|---|---|
| 1 | [`ci.yml`](../.github/workflows/ci.yml) | `CI` | `push`, `pull_request` (branches: `main`, `develop`) | Master CI pipeline executing compliance, build/test, and AOT smoke gates. |
| 2 | [`dotnet-build-test.yml`](../.github/workflows/dotnet-build-test.yml) | `Reusable — .NET Build & Test` | `workflow_call` | Reusable `net10.0` compilation, test execution, SonarCloud analysis, and Codecov upload. |
| 3 | [`publish.yml`](../.github/workflows/publish.yml) | `Publish to NuGet` | `push` (tags: `v*.*.*`), `workflow_dispatch` | Release pipeline with mutation gate, Sigstore attestation, NuGet OIDC publishing, and GitHub Release. |
| 4 | [`aot-smoke-test.yml`](../.github/workflows/aot-smoke-test.yml) | `NativeAOT Smoke Test` | `workflow_call`, `workflow_dispatch` | Publishes and executes native Linux binary (called by `ci.yml`) to verify IL trimming and AOT runtime invariants. |
| 5 | [`mutation-testing.yml`](../.github/workflows/mutation-testing.yml) | `Mutation Testing (Stryker)` | `workflow_call`, `push`/`pull_request` (`main`), cron (`0 3 * * 0`), `workflow_dispatch` | Evaluates test suite mutation score via Stryker.NET (enforces $\ge 95\%$ quality gate). |
| 6 | [`benchmarks.yml`](../.github/workflows/benchmarks.yml) | `Benchmarks` | `workflow_call`, `workflow_dispatch` | On-demand BenchmarkDotNet execution with markdown step summaries and artifact persistence. |
| 7 | [`benchmark-regression-gate.yml`](../.github/workflows/benchmark-regression-gate.yml) | `Benchmark Regression Gate` | `pull_request` (`main`, `develop`), `workflow_dispatch` | Enforces zero-allocation (0 B) heap invariant and $\le 5\%$ latency regression gate against baseline. |
| 8 | [`weekly-benchmarks.yml`](../.github/workflows/weekly-benchmarks.yml) | `Weekly Benchmarks (Deep Review)` | cron (`0 2 * * 0` — Sundays 02:00 UTC), `workflow_dispatch` | Deep scheduled .NET 10 performance and memory benchmarking. |
| 9 | [`release-please.yml`](../.github/workflows/release-please.yml) | `Release Please` | `push` (`main`) | Automates semantic version bumps, CHANGELOG generation, and triggers `publish.yml` on release. |
| 10 | [`repo-compliance.yml`](../.github/workflows/repo-compliance.yml) | `Repository Compliance & Quality Gate` | `workflow_dispatch` | On-demand standalone validation of repository compliance, build diagnostics, test execution, and packing. |

---

## 5. Detailed Workflow Specifications

### 5.1 `ci.yml` (Continuous Integration Orchestrator)
- **File:** [`.github/workflows/ci.yml`](../.github/workflows/ci.yml)
- **Triggers:** `push` and `pull_request` to `main` and `develop`.
- **Jobs:**
  1. `compliance-gate`: Runs on `ubuntu-latest`. Checks out repository (`actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1`), sets up .NET SDK `10.0.x` (`actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0`), and executes `pwsh ./scripts/verify-compliance.ps1`. Fails immediately if any governance, file naming, or boundary violation is detected.
  2. `build-and-test`: Depends on `compliance-gate`. Invokes reusable workflow `./.github/workflows/dotnet-build-test.yml` with `artifact-name: test-results`.
  3. `aot-smoke-test`: Depends on `compliance-gate`. Invokes reusable workflow `./.github/workflows/aot-smoke-test.yml`.
- **Secrets Forwarded:** `CODECOV_TOKEN`, `SONAR_TOKEN`.

### 5.2 `dotnet-build-test.yml` (Reusable Build & Test)
- **File:** [`.github/workflows/dotnet-build-test.yml`](../.github/workflows/dotnet-build-test.yml)
- **Triggers:** `workflow_call`
- **Inputs:**
  - `dotnet-version` (string, default: `"10.0.x"`): Primary SDK version.
  - `test-filter` (string, default: `""`): Filter expression passed to `dotnet test`.
  - `test-project` (string, default: `""`): Specific test project path.
  - `upload-coverage` (boolean, default: `true`): Whether to upload coverage to Codecov.
  - `artifact-name` (string, default: `"test-results"`): Name for uploaded test artifacts.
- **Secrets:** `CODECOV_TOKEN` (optional), `SONAR_TOKEN` (optional).
- **Steps (all actions pinned by SHA-40):**
  1. Checkout with full history (`actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1`, `fetch-depth: 0`).
  2. .NET SDK setup (`actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0`, `10.0.x`).
  3. Restore dependencies for `EricksonLopez.Xml.slnx` (strong-name key `EricksonLopez.snk` is committed in-repo).
  4. Setup Java 17 Zulu (`actions/setup-java@d1374f8ac74474200d16ef8ecee22c7ae7a51880 # v6.3.0`) and install `dotnet-sonarscanner` (`10.1.2`) when `SONAR_TOKEN` is configured.
  5. Begin SonarCloud analysis (if `SONAR_TOKEN` present) with OpenCover report paths and coverage exclusions.
  6. Compile solution in `Release` mode (`--no-restore`).
  7. Execute tests on `net10.0` with Cobertura and OpenCover collectors.
  8. End SonarCloud analysis.
  9. Upload test results (`test-results.trx`) via `actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2`.
  10. Upload coverage report to Codecov via `codecov/codecov-action@303a32d7a59b442fa8d48b6a1cc6825c09c847a5 # v7.1.1`.
- **Artifacts Produced:** `./test-results/` (TRX files, `coverage.cobertura.xml`, `coverage.opencover.xml`).

### 5.3 `publish.yml` (Publish to NuGet & Release)
- **File:** [`.github/workflows/publish.yml`](../.github/workflows/publish.yml)
- **Triggers:**
  - `push` with tag pattern `v*.*.*`.
  - `workflow_dispatch` with optional `version` input (e.g., `2.0.0`, without `v` prefix).
- **Permissions:** `id-token: write`, `contents: write`, `attestations: write`, `statuses: read`, `actions: read`.
- **Jobs:**
  1. `mutation-gate-check`: Checks out via `actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1` and runs `scripts/verify-mutation-gate.js` via `actions/github-script@3a2844b7e9c422d3c10d287c895573f7108da1b3 # v9.0.0` to evaluate whether the commit on `main` has a verified passing Stryker mutation status. Outputs: `needs_stryker`, `can_proceed`, `evaluated_commit`, `mutation_score`.
  2. `stryker-gate`: Conditional job executed if `needs_stryker == 'true'`. Invokes `mutation-testing.yml` with `full-run: true`.
  3. `publish`: Executes only if mutation quality gates pass. Steps:
     - Resolve target version from dispatch input, tag name, or `Directory.Build.props` (`VersionPrefix` `2.0.0`).
     - Setup .NET SDK `10.0.x` (`actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0`) and run `./scripts/verify-compliance.ps1`.
     - Restore and build solution in `Release` configuration (signed via committed `EricksonLopez.snk`, `PublicSign=false`).
     - Execute pre-publish test suite and upload coverage report via `codecov/codecov-action@303a32d7a59b442fa8d48b6a1cc6825c09c847a5 # v7.1.1`.
     - Pack `src/EricksonLopez.Xml.Validation/EricksonLopez.Xml.Validation.csproj` into `./artifacts/`.
     - Generate cryptographic Sigstore Provenance Attestation via `actions/attest-build-provenance@4d101475d8b20a2381f78447822ac1eab6504dd8 # v4.2.2`.
     - Authenticate with NuGet.org via OpenID Connect (OIDC) using `NuGet/login@8d196754b4036150537f70ac539e15c2f1028841 # v1.2.0`.
     - Push package via `dotnet nuget push ./artifacts/*.nupkg --source https://api.nuget.org/v3/index.json --skip-duplicate`.
     - Create official GitHub Release (on tag-triggered runs) with release notes and attached `.nupkg` / `.snupkg` via `softprops/action-gh-release@b8fc24e13ab96efed5a0dd7ec0e96411a26065e3 # v3.1.0`.
- **Secrets Used:** `CODECOV_TOKEN`, `GITHUB_TOKEN`. (NuGet publishing uses OIDC `id-token` without static API keys, and strong-name signing uses the committed `EricksonLopez.snk`).

### 5.4 `aot-smoke-test.yml` (Native AOT Smoke Verification)
- **File:** [`.github/workflows/aot-smoke-test.yml`](../.github/workflows/aot-smoke-test.yml)
- **Triggers:** `workflow_call` (invoked by `ci.yml`), `workflow_dispatch`.
- **Steps:**
  1. Setup .NET SDK `10.0.x` (`actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0`).
  2. Install Linux native build prerequisites: `clang`, `lld`, `zlib1g-dev`.
  3. Compile solution in `Release` mode.
  4. Publish `tests/EricksonLopez.Xml.Validation.AotTest/` using `dotnet publish -c Release -r linux-x64 --self-contained -p:TrimmerSingleWarn=false -p:TreatWarningsAsErrors=true -p:WarningLevel=5 --output ./aot-output` (with `DOTNET_EnableAotCompilationWarningsAsErrors=true`).
  5. Execute `./aot-output/EricksonLopez.Xml.Validation.AotTest` directly as a native ELF binary.
  6. Verifies that Anti-XXE enforcement, synchronous validation, streaming, and span operations succeed across 39 assertions without JIT runtime or IL reflection warnings (uploads `./aot-output/` via `actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2` on failure).

### 5.5 `mutation-testing.yml` (Stryker.NET Mutation Analysis)
- **File:** [`.github/workflows/mutation-testing.yml`](../.github/workflows/mutation-testing.yml)
- **Triggers:** `workflow_call`, `push`/`pull_request` (`main` with path filters), Sunday cron (`0 3 * * 0`), `workflow_dispatch`.
- **Steps:**
  1. Checkout with full history.
  2. Setup .NET SDK 10.0.x and restore CPM dependencies.
  3. Install `dotnet-stryker` local or global tool.
  4. Execute `dotnet stryker --config-file stryker-config.json`.
  5. Enforces configured thresholds: High `100%`, Low `98%`, Break `95%`. A mutation score below 95% exits with non-zero status.
  6. Uploads Stryker HTML report as artifact `stryker-report-${{ github.run_id }}` (retention: 30 days).
  7. Sets GitHub commit status `Stryker Mutation Quality Gate` with score description.

### 5.6 `benchmark-regression-gate.yml` (Automated Performance Gate)
- **File:** [`.github/workflows/benchmark-regression-gate.yml`](../.github/workflows/benchmark-regression-gate.yml)
- **Triggers:** `pull_request` (`main`, `develop`) affecting `src/**` or `benchmarks/**`, `workflow_dispatch`.
- **Steps:**
  1. Setup .NET SDK `10.0.x` and restore dependencies.
  2. Compile solution in `Release` configuration.
  3. Run benchmarks on PR head:
     ```bash
     dotnet run --project benchmarks/EricksonLopez.Xml.Validation.Benchmarks/EricksonLopez.Xml.Validation.Benchmarks.csproj \
       --configuration Release --framework net10.0 -- --filter "*" --job short --exporters json --memory --artifacts ./benchmarks/pr-results
     ```
  4. Evaluate gate via `pwsh ./scripts/verify-benchmark-gate.ps1`:
     - Baseline comparison against `benchmarks/results/baseline.json`.
     - Zero-allocation verification: hot-path cache lookup operations (`CacheLookupContainsSchema`) must allocate **0 B**.
     - Mean latency regression must not exceed **5%** vs. baseline.
  5. Upload benchmark results artifact (`retention-days: 30`).

### 5.7 `benchmarks.yml` & `weekly-benchmarks.yml`
- **`benchmarks.yml`:** On-demand runner accepting `benchmark-filter` input. Emits markdown summaries directly into `$GITHUB_STEP_SUMMARY` and uploads artifact bundle.
- **`weekly-benchmarks.yml`:** Scheduled Sunday 02:00 UTC execution performing deep performance and allocation evaluation on the `.NET 10 LTS` runtime.

### 5.8 `release-please.yml` (Automated Versioning)
- **File:** [`.github/workflows/release-please.yml`](../.github/workflows/release-please.yml)
- **Trigger:** `push` to `main`.
- **Mechanism:**
  - Evaluates conventional commits via `googleapis/release-please-action@5c625bfb5d1ff62eadeeb3772007f7f66fdcf071 # v4.4.1`.
  - Maintains `.release-please-manifest.json` (currently `2.0.0`) and release configuration in `.release-please-config.json`.
  - When a release PR is merged, creates git tag `v*.*.*` and triggers `publish.yml` via GitHub REST API `createWorkflowDispatch` (`actions/github-script@3a2844b7e9c422d3c10d287c895573f7108da1b3 # v9.0.0`).

### 5.9 `repo-compliance.yml` (Standalone Compliance Gate)
- **File:** [`.github/workflows/repo-compliance.yml`](../.github/workflows/repo-compliance.yml)
- **Triggers:** `push`, `pull_request` (`main`, `develop`), `workflow_dispatch`.
- **Steps:**
  - Executes `./scripts/verify-compliance.ps1` enforcing zero violations.
  - Builds solution with `TreatWarningsAsErrors`.
  - Executes unit and architecture tests.
  - Verifies `dotnet pack` generates valid NuGet package archive without warnings.

---

## 6. Quality Gates & Enforcement Thresholds

| Quality Gate | Tool / Engine | Config File | Threshold / Standard | Action on Violation |
|---|---|---|---|---|
| **Repository Governance** | Custom PowerShell Verifier | [`scripts/verify-compliance.ps1`](../scripts/verify-compliance.ps1) | 0 violations (naming, links, boundary, CPM) | Job fails |
| **Compiler Diagnostics** | Roslyn / MSBuild | [`Directory.Build.props`](../Directory.Build.props) | WarningLevel 5, AnalysisLevel `10.0-recommended`, TreatWarningsAsErrors | Compilation fails |
| **Unit & Integration Tests** | xUnit 2.9.3 + AwesomeAssertions 9.6.0 | [`tests/EricksonLopez.Xml.Validation.Tests/`](../tests/EricksonLopez.Xml.Validation.Tests/) | 100% pass on `net10.0` (227 AST methods / 265 xUnit runtime cases) | Build fails |
| **Architectural Rules** | BCL `System.Reflection` + `System.Reflection.Metadata` | [`tests/EricksonLopez.Xml.Validation.ArchitectureTests/`](../tests/EricksonLopez.Xml.Validation.ArchitectureTests/) | 100% pass on `net10.0` (9 passes) | Build fails |
| **Code Coverage** | Coverlet 10.1.1 + Codecov | [`coverlet.runsettings`](../coverlet.runsettings) / [`.codecov.yml`](../.codecov.yml) | **100.00%** line, branch, and method coverage verified by Coverlet | PR warning / CI failure |
| **Mutation Testing** | Stryker.NET | [`stryker-config.json`](../stryker-config.json) | High: 100%, Low: 98%, Break: **$\ge 95\%$** (100.00% verified) | Pipeline break |
| **Static Code Analysis** | SonarCloud Scanner | [`.github/workflows/dotnet-build-test.yml`](../.github/workflows/dotnet-build-test.yml) | Sonar Way Quality Gate (conditional when `SONAR_TOKEN` is configured) | PR check failure |
| **Native AOT Trimming** | .NET Native AOT Compiler | [`tests/EricksonLopez.Xml.Validation.AotTest/`](../tests/EricksonLopez.Xml.Validation.AotTest/) | Binary executes 39 runtime assertions with 0 trim/AOT warnings | AOT job fails |
| **Allocation Invariant** | BenchmarkDotNet + Verifier | [`scripts/verify-benchmark-gate.ps1`](../scripts/verify-benchmark-gate.ps1) | **0 B** heap allocation on hot-path cache lookups (`CacheLookupContainsSchema`) | PR gate fails |
| **Latency Regression** | BenchmarkDotNet + Verifier | [`benchmarks/results/baseline.json`](../benchmarks/results/baseline.json) | Mean latency regression **$\le 5\%$** vs baseline | PR gate fails |
| **Dependency Scanning** | GitHub Dependabot | [`.github/dependabot.yml`](../.github/dependabot.yml) | Weekly checks on `nuget` and `github-actions` | Auto-generated security PR |

---

## 7. Branch & Environment Strategy

Based on GitHub Actions triggers and workflows, the repository follows a trunk-based development strategy with an integration branch:

```mermaid
gitGraph
    commit id: "v1.0.0" tag: "v1.0.0"
    branch develop
    checkout develop
    commit id: "feat: add schema directory compilation"
    commit id: "test: architecture tests"
    checkout main
    merge develop id: "PR #12 merged to main"
    commit id: "chore(main): release 2.0.0" tag: "v2.0.0"
```

- **`main`**:
  - Production-ready branch.
  - Protected: direct pushes restricted; merges require passing PR checks (`compliance-gate`, `build-and-test`, `aot-smoke-test`).
  - Triggers `release-please.yml` for automated release PR generation and changelog management.
  - Tags matching `v*.*.*` trigger the production `publish.yml` pipeline.
- **`develop`**:
  - Active integration branch for feature stabilization.
  - Validated by full CI matrix on every push and PR.
- **Feature / Fix Branches (`feat/*`, `fix/*`, `chore/*`)**:
  - PRs targeting `main` or `develop` trigger `ci.yml` and `benchmark-regression-gate.yml`.

---

## 8. Release Strategy & Supply Chain Security

### 8.1 Semantic Versioning & Release Flow
1. **Conventional Commits:** Developers follow Conventional Commits (`feat:`, `fix:`, `perf:`, `chore:`).
2. **Release Please:** Evaluates commit messages and creates/updates a release candidate PR containing updated `CHANGELOG.md` and version manifest.
3. **Merge to `main`:** When the release PR is merged, Release Please creates a git tag `vMAJOR.MINOR.PATCH`.
4. **Publish Trigger:** The tag creation triggers `publish.yml`. Pre-release suffixes (e.g. `-preview.1`) are detected automatically if present in tag names.

### 8.2 Supply Chain Security Pillars
- **Strong Name Signing:** Protects against assembly spoofing and allows consumption in strong-named enterprise environments.
- **Sigstore Provenance Attestation (`actions/attest-build-provenance` v4.2.2):** Emits cryptographic build attestations linked to GitHub Actions execution identity, satisfying SLSA provenance requirements.
- **NuGet Trusted Publishing (OIDC):** Authenticates directly to NuGet.org via short-lived OpenID Connect JWT tokens (`NuGet/login` v1.2.0, SHA-40 pinned), eliminating long-lived, static API keys.
- **Reproducible CPM Builds:** Dependency versions locked centrally in `Directory.Packages.props`, preventing supply chain transitive package hijacking.

---

## 9. End-to-End Delivery Pipeline Flow

```mermaid
flowchart TD
    PR["Developer creates Pull Request\n(branch -> develop or main)"]
    
    subgraph PRVerification ["Pull Request Verification"]
        GateComp["Repository Compliance Gate\n(verify-compliance.ps1)"]
        MatrixBuild["Build Solution Release\n(net10.0)"]
        UnitTests["Run 227 Test Methods\n(265 xUnit Cases + Coverage)"]
        ArchTests["Run 9 Architecture Tests\n(BCL System.Reflection)"]
        AotSmokeTest["Run Native AOT Binary\n(Linux x64)"]
        BenchGateCheck["Benchmark Regression Check\n(0 B alloc, <= 5% latency delta)"]
        SonarCheck["SonarCloud Quality Gate\n(Static Analysis)"]
        CodecovCheck["Codecov Upload\n(Coverage Target >= 80%)"]
    end

    PR --> GateComp
    GateComp --> MatrixBuild
    MatrixBuild --> UnitTests
    MatrixBuild --> ArchTests
    GateComp --> AotSmokeTest
    MatrixBuild --> BenchGateCheck
    UnitTests --> SonarCheck
    UnitTests --> CodecovCheck

    Merge["Merge PR to main"]
    ArchTests & UnitTests & AotSmokeTest & BenchGateCheck & SonarCheck --> Merge

    subgraph ReleasePipeline ["Automated Release & Publishing Pipeline"]
        RelPlease["Release Please Action\n(Creates Tag v*.*.*)"]
        MutCheck["Verify Mutation Quality Gate\n(Stryker.NET >= 95%)"]
        PackNupkg["dotnet pack -c Release\n(EricksonLopez.Xml.Validation.nupkg)"]
        Attest["Sigstore Build Attestation\n(attest-build-provenance v4.2.2)"]
        OidcAuth["NuGet OIDC Login\n(NuGet/login v1.2.0)"]
        PushNuget["dotnet nuget push\n(api.nuget.org - skip-duplicate)"]
        GhRelease["Create GitHub Release\n(Attach .nupkg + Release Notes)"]
    end

    Merge --> RelPlease
    RelPlease -->|Creates Tag v*.*.*| MutCheck
    MutCheck --> PackNupkg
    PackNupkg --> Attest
    Attest --> OidcAuth
    OidcAuth --> PushNuget
    PushNuget --> GhRelease
```
