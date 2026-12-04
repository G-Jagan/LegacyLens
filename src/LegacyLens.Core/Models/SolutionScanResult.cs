namespace LegacyLens.Core.Models;

public sealed record SolutionScanResult(
    IReadOnlyList<SolutionInventory> Solutions,
    IReadOnlyList<ProjectDependencyEdge> DependencyEdges,
    IReadOnlyList<IReadOnlyList<string>> CircularDependencies,
    IReadOnlyList<ScanDiagnostic> Diagnostics);
