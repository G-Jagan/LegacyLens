# LegacyLens

A local-first .NET codebase discovery and modernization assessment tool.

LegacyLens scans a directory containing .NET C# projects and builds an inventory of project metadata, target frameworks, package references, project-to-project dependencies, and selected legacy dependency signals. It is intended to help engineers understand legacy application portfolios before planning modernization work.

## Project status

**Early development.** The current milestone provides resilient, read-only discovery of C# project files, static XML metadata extraction, and terminal or JSON reporting. Deeper dependency analysis and modernization recommendations will be added incrementally.

## Current capabilities

- Discover `.csproj` files and Visual Studio `.sln` files recursively.
- Identify SDK-style and legacy MSBuild project formats.
- Read `TargetFramework`, `TargetFrameworks`, and legacy `TargetFrameworkVersion` values.
- Extract and deduplicate `ProjectReference` and `PackageReference` entries.\n- Map solution membership for C# projects declared in `.sln` files.\n- Build a project-to-project dependency graph from discovered project references.\n- Detect circular project-reference chains.
- Separate project-reference paths containing unexpanded MSBuild expressions rather than treating them as filesystem paths.
- Read package IDs from a sibling legacy `packages.config` file when present.
- Extract declared assembly `Reference` / `HintPath` values, separating paths containing unexpanded MSBuild expressions.
- Skip generated and dependency directories: `bin`, `obj`, `packages`, `.git`, `.vs`, `.idea`, `node_modules`, and `TestResults`.
- Avoid repeatedly traversing directories that resolve to an already-visited directory target, including supported symlink/junction cases.
- Continue scanning when an individual project or `packages.config` file cannot be parsed, recording structured diagnostics.
- Produce human-readable or JSON reports.

## Usage

Prerequisite: .NET 10 SDK.

~~~powershell
dotnet build
dotnet test

# Show help
dotnet run --project src/LegacyLens.Cli -- --help

# Human-readable report
dotnet run --project src/LegacyLens.Cli -- scan samples

# JSON report
dotnet run --project src/LegacyLens.Cli -- scan samples --format json
~~~

The JSON output contains two top-level arrays: `Projects` and `Diagnostics`. Invalid commands or arguments return exit code 2; a scan-level failure, such as a missing root directory, returns exit code 1.

## Known limitations

- Project metadata discovery currently supports C# `.csproj` files. Solution membership parsing supports C# project entries in classic Visual Studio `.sln` files; `.slnx`, `.vbproj`, and `.fsproj` metadata are not yet supported.
- Project files are read as XML; MSBuild is not evaluated. Conditional properties, imported targets, and MSBuild expressions may therefore not resolve to their effective build values. Unexpanded expressions in project references and hint paths are preserved separately.
- `packages.config` extraction records package IDs only; it does not resolve package installation locations or versions.
- `HintPath` extraction records the declared, separator-normalized value; it does not verify that the referenced assembly exists.
- Filesystem path comparison follows a platform convention (case-insensitive on Windows and ordinal on other operating systems). It does not probe the underlying volume, so case-insensitive non-Windows volumes may differ from this convention.
- The scanner does not build or execute inspected projects and does not modify scanned repositories.

## Architecture

- **LegacyLens.Core** — domain models and analysis abstractions.
- **LegacyLens.Infrastructure** — filesystem discovery and project-file parsing.
- **LegacyLens.Cli** — command-line parsing, dependency-injection composition, and report rendering.
- **LegacyLens.Tests** — automated tests.

## Design principles

1. Read-only by default: never modify scanned repositories.
2. Explicit findings: distinguish observed facts from heuristic recommendations.
3. Safe inspection: never execute scanned code; unsupported formats should be reported explicitly.
4. No hidden network activity or telemetry.
5. Small, composable analysis rules with focused tests.

## Planned capabilities

- Build a project dependency graph.
- Emit actionable modernization findings and risk assessments.
- Add support for additional .NET project types.
- Improve evaluation of imported MSBuild properties and conditional metadata without executing inspected projects.

## License

MIT. See `LICENSE`.
