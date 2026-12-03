namespace LegacyLens.Core.Models;

public sealed record ScanReport(
    IReadOnlyList<ProjectInventory> Projects,
    IReadOnlyList<ScanDiagnostic> Diagnostics);
