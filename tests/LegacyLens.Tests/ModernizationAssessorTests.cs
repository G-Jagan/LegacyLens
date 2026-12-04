using LegacyLens.Core.Models;
using LegacyLens.Infrastructure.Assessment;
using Xunit;

namespace LegacyLens.Tests;

public sealed class ModernizationAssessorTests
{
    [Fact]
    public void Assess_ReportsEvidenceBackedLegacyProjectFindings()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            var projectPath = Path.Combine(root, "LegacyApp.csproj");
            File.WriteAllText(projectPath, "<Project />");

            var project = new ProjectInventory(
                projectPath,
                "LegacyApp",
                "Legacy MSBuild",
                new[] { "v4.7.2" },
                Array.Empty<string>(),
                new[] { "$(SolutionDir)\\Shared\\Shared.csproj" },
                Array.Empty<string>(),
                new[] { "Newtonsoft.Json" },
                new[] { @"..\lib\Vendor.dll" },
                new[] { "$(ThirdPartyDir)\\Missing.dll" });

            var assessment = new ModernizationAssessor().Assess(
                new[] { project },
                EmptySolutionResult());

            Assert.Equal(1, assessment.ProjectsAnalyzed);
            Assert.Contains(assessment.Findings, finding => finding.RuleId == "LEGACY_PROJECT_FORMAT");
            Assert.Contains(assessment.Findings, finding => finding.RuleId == "LEGACY_FRAMEWORK_TARGET");
            Assert.Contains(assessment.Findings, finding => finding.RuleId == "PACKAGES_CONFIG_DEPENDENCIES");
            Assert.Contains(assessment.Findings, finding => finding.RuleId == "UNRESOLVED_PROJECT_REFERENCE_EXPRESSION");
            Assert.Contains(assessment.Findings, finding => finding.RuleId == "UNRESOLVED_HINT_PATH_EXPRESSION");
            Assert.All(assessment.Findings, finding =>
            {
                Assert.False(string.IsNullOrWhiteSpace(finding.Evidence));
                Assert.False(string.IsNullOrWhiteSpace(finding.Recommendation));
            });
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Assess_ReportsCircularDependencies()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var projectA = Path.Combine(root, "A.csproj");
        var projectB = Path.Combine(root, "B.csproj");
        File.WriteAllText(projectA, "<Project />");
        File.WriteAllText(projectB, "<Project />");
        var projects = new[]
        {
            CreateProject(projectA, "A", new[] { projectB }),
            CreateProject(projectB, "B", new[] { projectA })
        };
        var solutionResult = new SolutionScanResult(
            Array.Empty<SolutionInventory>(),
            new[]
            {
                new ProjectDependencyEdge(projectA, projectB),
                new ProjectDependencyEdge(projectB, projectA)
            },
            new IReadOnlyList<string>[] { new[] { projectA, projectB, projectA } },
            Array.Empty<ScanDiagnostic>());

        try
        {
            var assessment = new ModernizationAssessor().Assess(projects, solutionResult);

            var finding = Assert.Single(assessment.Findings);
            Assert.Equal("CIRCULAR_PROJECT_DEPENDENCY", finding.RuleId);
            Assert.Equal(FindingSeverity.Warning, finding.Severity);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Assess_ReportsMissingTargetFrameworkAsInformation()
    {
        var project = new ProjectInventory(
            Path.Combine(Path.GetTempPath(), "LegacyLens-NoFramework.csproj"),
            "NoFramework",
            "SDK-style",
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>());

        var assessment = new ModernizationAssessor().Assess(
            new[] { project },
            EmptySolutionResult());

        var finding = Assert.Single(assessment.Findings);
        Assert.Equal("TARGET_FRAMEWORK_NOT_DECLARED", finding.RuleId);
        Assert.Equal(FindingSeverity.Info, finding.Severity);
    }

    private static ProjectInventory CreateProject(
        string path,
        string name,
        IReadOnlyList<string> references) =>
        new(
            path,
            name,
            "SDK-style",
            new[] { "net10.0" },
            references,
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>());

    private static SolutionScanResult EmptySolutionResult() =>
        new(
            Array.Empty<SolutionInventory>(),
            Array.Empty<ProjectDependencyEdge>(),
            Array.Empty<IReadOnlyList<string>>(),
            Array.Empty<ScanDiagnostic>());
}
