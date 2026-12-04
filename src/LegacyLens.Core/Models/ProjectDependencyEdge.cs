namespace LegacyLens.Core.Models;

public sealed record ProjectDependencyEdge(
    string SourceProjectPath,
    string TargetProjectPath);
