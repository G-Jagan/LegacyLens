using LegacyLens.Core.Models;

namespace LegacyLens.Core.Abstractions;

public interface IModernizationAssessor
{
    ModernizationAssessment Assess(
        IReadOnlyList<ProjectInventory> projects,
        SolutionScanResult solutionResult);
}
