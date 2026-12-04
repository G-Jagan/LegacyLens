using System.Text.RegularExpressions;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;

namespace LegacyLens.Infrastructure.Assessment;

/// <summary>
/// Applies deterministic rules to metadata already collected by LegacyLens.
/// It does not evaluate MSBuild, inspect package feeds, or infer vulnerabilities.
/// </summary>
public sealed class ModernizationAssessor : IModernizationAssessor
{
    private static readonly Regex LegacyFrameworkPattern = new(
        @"^(?:v[1-4]\..*|net[1-4][0-9]{1,2})$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public ModernizationAssessment Assess(
        IReadOnlyList<ProjectInventory> projects,
        SolutionScanResult solutionResult)
    {
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(solutionResult);

        var findings = new List<ModernizationFinding>();
        var knownProjectPaths = projects
            .Select(project => Path.GetFullPath(project.ProjectPath))
            .ToHashSet(PathComparer());

        foreach (var project in projects)
        {
            if (string.Equals(project.ProjectFormat, "Legacy MSBuild", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new ModernizationFinding(
                    "LEGACY_PROJECT_FORMAT",
                    FindingSeverity.Warning,
                    "Legacy MSBuild project format",
                    "The project uses the non-SDK-style MSBuild format. This commonly requires more manual work during modernization.",
                    "Project format was identified as Legacy MSBuild from the project XML.",
                    "Review imported targets, build customizations, and project properties before converting to SDK-style format.",
                    project.ProjectPath));
            }

            var legacyFrameworks = project.TargetFrameworks
                .Where(framework => LegacyFrameworkPattern.IsMatch(framework))
                .ToArray();

            if (legacyFrameworks.Length > 0)
            {
                findings.Add(new ModernizationFinding(
                    "LEGACY_FRAMEWORK_TARGET",
                    FindingSeverity.Warning,
                    "Legacy .NET Framework target detected",
                    "The project declares a .NET Framework-style target. Compatibility requirements and replacement options should be assessed before migration.",
                    $"Declared target framework(s): {string.Join(", ", legacyFrameworks)}.",
                    "Confirm Windows-only dependencies, application model constraints, and supported target options before planning a framework migration.",
                    project.ProjectPath));
            }

            if (project.PackagesConfigDependencies.Count > 0)
            {
                findings.Add(new ModernizationFinding(
                    "PACKAGES_CONFIG_DEPENDENCIES",
                    FindingSeverity.Warning,
                    "Legacy packages.config dependency management",
                    "The project has dependencies declared in packages.config rather than exclusively using PackageReference.",
                    $"packages.config contains {project.PackagesConfigDependencies.Count} package ID(s): {string.Join(", ", project.PackagesConfigDependencies)}.",
                    "Review package compatibility and plan a controlled migration to PackageReference where supported.",
                    project.ProjectPath));
            }

            if (project.UnresolvedProjectReferences.Count > 0)
            {
                findings.Add(new ModernizationFinding(
                    "UNRESOLVED_PROJECT_REFERENCE_EXPRESSION",
                    FindingSeverity.Warning,
                    "Project references contain unresolved MSBuild expressions",
                    "Static XML inspection cannot resolve one or more project-reference paths that contain MSBuild properties.",
                    string.Join("; ", project.UnresolvedProjectReferences),
                    "Resolve the referenced properties and confirm the effective project paths in the original build environment.",
                    project.ProjectPath));
            }

            var missingReferences = project.ProjectReferences
                .Where(reference => !File.Exists(reference) && !knownProjectPaths.Contains(Path.GetFullPath(reference)))
                .ToArray();

            if (missingReferences.Length > 0)
            {
                findings.Add(new ModernizationFinding(
                    "MISSING_PROJECT_REFERENCE_TARGET",
                    FindingSeverity.Warning,
                    "Referenced project file not found",
                    "One or more concrete project-reference paths do not exist on disk at scan time.",
                    string.Join("; ", missingReferences),
                    "Check whether the referenced project was moved, omitted from the checkout, or is generated by a separate build step.",
                    project.ProjectPath));
            }

            if (project.UnresolvedHintPaths.Count > 0)
            {
                findings.Add(new ModernizationFinding(
                    "UNRESOLVED_HINT_PATH_EXPRESSION",
                    FindingSeverity.Warning,
                    "Assembly HintPath contains unresolved MSBuild expressions",
                    "Static XML inspection cannot determine the effective assembly location for one or more HintPath values.",
                    string.Join("; ", project.UnresolvedHintPaths),
                    "Resolve the referenced properties and verify the assembly locations in the original build environment.",
                    project.ProjectPath));
            }

            var missingHintPaths = project.DeclaredHintPaths
                .Where(hintPath => !Path.IsPathRooted(hintPath)
                    ? !File.Exists(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project.ProjectPath)!, hintPath)))
                    : !File.Exists(hintPath))
                .ToArray();

            if (missingHintPaths.Length > 0)
            {
                findings.Add(new ModernizationFinding(
                    "MISSING_HINT_PATH_TARGET",
                    FindingSeverity.Warning,
                    "Assembly HintPath target not found",
                    "One or more declared assembly HintPath values do not resolve to an existing file relative to the project directory.",
                    string.Join("; ", missingHintPaths),
                    "Verify the assembly is present, restore the expected dependency, or replace the file reference with a managed package reference where appropriate.",
                    project.ProjectPath));
            }

            if (project.TargetFrameworks.Count == 0)
            {
                findings.Add(new ModernizationFinding(
                    "TARGET_FRAMEWORK_NOT_DECLARED",
                    FindingSeverity.Info,
                    "Target framework not found in project XML",
                    "No TargetFramework, TargetFrameworks, or TargetFrameworkVersion value was found by static inspection.",
                    "The project inventory contains no declared target framework values.",
                    "Check imported props/targets and conditional properties; the effective target may be supplied outside this project file.",
                    project.ProjectPath));
            }
        }

        foreach (var cycle in solutionResult.CircularDependencies)
        {
            findings.Add(new ModernizationFinding(
                "CIRCULAR_PROJECT_DEPENDENCY",
                FindingSeverity.Warning,
                "Circular project dependency",
                "The declared project-reference graph contains a cycle, which can increase coupling and complicate build and migration sequencing.",
                string.Join(" -> ", cycle.Select(Path.GetFileNameWithoutExtension)),
                "Review project responsibilities and introduce a lower-level shared abstraction or component to break the cycle where practical.",
                cycle.FirstOrDefault()));
        }

        var orderedFindings = findings
            .OrderByDescending(finding => finding.Severity)
            .ThenBy(finding => finding.RuleId, StringComparer.Ordinal)
            .ThenBy(finding => finding.ProjectPath ?? string.Empty, PathComparer())
            .ToArray();

        return new ModernizationAssessment(projects.Count, orderedFindings);
    }

    private static StringComparer PathComparer() =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
