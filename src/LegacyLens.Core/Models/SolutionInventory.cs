namespace LegacyLens.Core.Models;

public sealed record SolutionInventory(
    string SolutionPath,
    string SolutionName,
    IReadOnlyList<string> ProjectPaths);
