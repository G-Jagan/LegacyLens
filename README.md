# LegacyLens

A local-first .NET codebase discovery and modernization assessment tool.

LegacyLens scans a directory containing .NET projects and builds a deterministic inventory of project metadata, target frameworks, package references, and project-to-project dependencies. It is intended to help engineers understand legacy application portfolios before planning modernization work.

## Project status

**Early development.** The first milestone focuses on read-only repository discovery and project metadata extraction. Deeper static analysis and modernization recommendations will be added incrementally.

## Goals

- Run entirely on a developer's machine, with no cloud services or external APIs.
- Inspect repositories without building or executing the inspected code.
- Support SDK-style and older MSBuild project files where their XML can be parsed.
- Produce machine-readable reports suitable for engineering review and automation.
- Keep analysis rules deterministic, testable, and extensible.

## Planned capabilities

- Discover solution and C# project files.
- Read target frameworks and project references.
- Extract `PackageReference` and `packages.config` dependencies.
- Identify legacy project formats and modernization signals.
- Build a project dependency graph.
- Emit human-readable and JSON reports.

## Development

Prerequisite: .NET 10 SDK.

```powershell
dotnet build
dotnet test
dotnet run --project src/LegacyLens.Cli -- --help
```

## Architecture

- **LegacyLens.Core** — domain models and analysis abstractions.
- **LegacyLens.Infrastructure** — filesystem access and project-file parsing.
- **LegacyLens.Cli** — command-line entry point and dependency-injection composition.
- **LegacyLens.Tests** — automated tests.

## Design principles

1. Read-only by default: never modify scanned repositories.
2. Explicit findings: distinguish observed facts from heuristic recommendations.
3. Safe inspection: never execute scanned code; unsupported formats should be reported explicitly.
4. No hidden network activity or telemetry.
5. Small, composable analysis rules with focused tests.

## License

MIT. See [LICENSE](LICENSE).
