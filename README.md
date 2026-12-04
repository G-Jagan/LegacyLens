# LegacyLens

A local-first .NET codebase discovery and modernization assessment tool.

LegacyLens scans a directory containing .NET C# projects and builds an inventory of project metadata, target frameworks, package references, project-to-project dependencies, and selected legacy dependency signals. It then applies deterministic, explainable rules to surface modernization risks and next steps.

## Project status

**Early development.** The current milestone provides read-only project and solution discovery, static XML metadata extraction, dependency graph analysis, and an initial rule-based modernization assessment.

## Current capabilities

- Discover `.csproj` files and Visual Studio `.sln` files recursively.
- Identify SDK-style and legacy MSBuild project formats.
- Read `TargetFramework`, `TargetFrameworks`, and legacy `TargetFrameworkVersion` values from project XML, with a fallback to the nearest ancestor `Directory.Build.props` when the project has no direct declaration.
- Extract and deduplicate `ProjectReference` and `PackageReference` entries.
- Map solution membership for C# projects declared in classic `.sln` files.
- Build a project-to-project dependency graph from discovered project references.
- Detect circular project-reference chains.
- Separate project-reference paths containing unexpanded MSBuild expressions rather than treating them as filesystem paths.
- Read package IDs from a sibling legacy `packages.config` file when present.
- Extract declared assembly `Reference` / `HintPath` values, separating paths containing unexpanded MSBuild expressions.
- Skip generated and dependency directories: `bin`, `obj`, `packages`, `.git`, `.vs`, `.idea`, `node_modules`, and `TestResults`.
- Avoid repeatedly traversing directories that resolve to an already-visited directory target, including supported symlink/junction cases.
- Continue scanning when an individual project or `packages.config` file cannot be parsed, recording structured diagnostics.
- Apply deterministic modernization rules for legacy project formats, legacy .NET Framework targets, packages.config usage, unresolved or missing project references, unresolved or missing assembly HintPaths, missing framework declarations, and circular dependencies.
- Attach severity, evidence, and an actionable recommendation to every assessment finding.
- Produce human-readable or JSON reports.

## Usage

Prerequisite: .NET 10 SDK.

~~~powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build

# Show help
dotnet run --project src/LegacyLens.Cli -- --help

# Human-readable report (includes modernization assessment)
dotnet run --project src/LegacyLens.Cli -- scan samples

# JSON report
dotnet run --project src/LegacyLens.Cli -- scan samples --format json
~~~

The JSON output contains `Projects`, `Solutions`, `DependencyEdges`, `CircularDependencies`, `Assessment`, and `Diagnostics`. Finding severity values are serialized as strings (`Info`, `Warning`, `Critical`). Invalid commands or arguments return exit code 2; a scan-level failure, such as a missing root directory, returns exit code 1.

## Assessment design

Assessment rules are intentionally deterministic and evidence-backed. Each finding includes:
- A stable rule ID and severity.
- A concise title and explanation.
- The observed evidence from the scanned project or dependency graph.
- A practical recommendation.
- The affected project path when applicable.

The current assessor does **not** claim that a package is vulnerable, infer effective MSBuild values, or determine framework support status. Those require additional version data, external lifecycle/vulnerability sources, or build evaluation and are not silently guessed.

## Known limitations

- Project metadata discovery currently supports C# `.csproj` files. Solution membership parsing supports C# project entries in classic Visual Studio `.sln` files; `.slnx`, `.vbproj`, and `.fsproj` metadata are not yet supported.
- Project files and the nearest ancestor `Directory.Build.props` are read as XML; MSBuild is not evaluated. Conditional properties, imported targets, `Directory.Build.targets`, and MSBuild expressions may therefore not resolve to their effective build values. Unexpanded expressions in project references and hint paths are preserved separately.
- `packages.config` extraction records package IDs only; it does not resolve package installation locations or versions.
- `HintPath` extraction records the declared, separator-normalized value; it does not verify assembly identity or compatibility.
- The assessor reports static signals; it does not build or execute inspected projects, query package feeds, or perform vulnerability scanning.
- Filesystem path comparison follows a platform convention (case-insensitive on Windows and ordinal on other operating systems). It does not probe the underlying volume, so case-insensitive non-Windows volumes may differ from this convention.
- The scanner does not modify scanned repositories.

## Architecture

- **LegacyLens.Core** — domain models and analysis abstractions.
- **LegacyLens.Infrastructure** — filesystem discovery, project-file parsing, and deterministic assessment rules.
- **LegacyLens.Cli** — command-line parsing, dependency-injection composition, and report rendering.
- **LegacyLens.Tests** — automated tests.

## Design principles

1. Read-only by default: never modify scanned repositories.
2. Explicit findings: distinguish observed facts from heuristic recommendations.
3. Safe inspection: never execute scanned code; unsupported formats should be reported explicitly.
4. No hidden network activity or telemetry.
5. Small, composable analysis rules with focused tests.

## Planned capabilities

- Add support for additional .NET project types and solution formats.
- Improve dependency metadata, including package versions and transitive dependency visibility.
- Add optional, clearly sourced package vulnerability and framework lifecycle checks.
- Improve evaluation of imported MSBuild properties and conditional metadata without executing inspected projects.
- Produce portfolio-level modernization summaries and migration sequencing guidance.

## License

MIT. See `LICENSE`.
