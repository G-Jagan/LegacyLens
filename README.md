# LegacyLens

A local-first .NET codebase discovery and modernization assessment tool.

LegacyLens scans a directory containing .NET C# projects and builds an inventory of project metadata, target frameworks, package references, and project-to-project dependencies. It is intended to help engineers understand legacy application portfolios before planning modernization work.

## Project status

**Early development.** The current milestone provides resilient, read-only discovery of C# project files, basic project metadata extraction, and terminal or JSON reporting. Deeper dependency analysis and modernization recommendations will be added incrementally.

## Current capabilities

- Discover .csproj files recursively.
- Identify SDK-style and legacy MSBuild project formats.
- Read TargetFramework, TargetFrameworks, and legacy TargetFrameworkVersion values.
- Extract ProjectReference and PackageReference entries.
- Deduplicate and deterministically order discovered metadata.
- Skip generated and dependency directories: bin, obj, packages, .git, .vs, .idea, node_modules, and TestResults.
- Continue scanning when an individual project file cannot be parsed, recording structured diagnostics.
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

The JSON output contains two top-level arrays: Projects and Diagnostics. Invalid commands or arguments return exit code 2; a scan-level failure, such as a missing root directory, returns exit code 1.

## Known limitations

- Only C# .csproj files are currently discovered; .vbproj, .fsproj, and solution files are not yet supported.
- Legacy packages.config, assembly Reference / HintPath entries, and properties imported from Directory.Build.props are not yet analysed.
- Project files are read as XML; MSBuild is not evaluated. Conditional properties, imported targets, and MSBuild expressions may therefore not resolve to their effective build values.
- The scanner does not build or execute inspected projects.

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

- Read packages.config and assembly HintPath dependencies.
- Identify additional legacy project and framework signals.
- Build a project dependency graph.
- Emit actionable modernization findings and risk assessments.
- Add support for additional .NET project types.

## License

MIT. See LICENSE.
