namespace LegacyLens.Core.Models;

public sealed record ModernizationAssessment(
    int ProjectsAnalyzed,
    IReadOnlyList<ModernizationFinding> Findings);
