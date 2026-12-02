namespace LegacyLens.Core.Models;

public sealed record ProjectInventory(
    string ProjectPath,
    string ProjectName,
    string ProjectFormat,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences);
