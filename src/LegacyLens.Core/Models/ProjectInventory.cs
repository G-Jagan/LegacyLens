namespace LegacyLens.Core.Models;

public sealed record ProjectInventory(
    string ProjectPath,
    string ProjectName,
    string ProjectFormat,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> UnresolvedProjectReferences,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> PackagesConfigDependencies,
    IReadOnlyList<string> DeclaredHintPaths,
    IReadOnlyList<string> UnresolvedHintPaths);
