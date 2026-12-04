using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using LegacyLens.Cli;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;
using LegacyLens.Infrastructure.Assessment;
using LegacyLens.Infrastructure.Scanning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    PrintUsage();
    return;
}

if (!string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Invalid command. Run 'legacylens --help' for usage.");
    Environment.ExitCode = 2;
    return;
}

if (!ScanCommandOptionsParser.TryParse(args.Skip(1).ToArray(), out var options, out var error))
{
    Console.Error.WriteLine(error);
    PrintUsage();
    Environment.ExitCode = 2;
    return;
}

var scanOptions = options!;

var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton<IProjectScanner, ProjectScanner>();
builder.Services.AddSingleton<ISolutionScanner, SolutionScanner>();
builder.Services.AddSingleton<IModernizationAssessor, ModernizationAssessor>();

using var host = builder.Build();

try
{
    var scanner = host.Services.GetRequiredService<IProjectScanner>();
    var report = scanner.Scan(scanOptions.Directory);
    var solutionScanner = host.Services.GetRequiredService<ISolutionScanner>();
    var solutionResult = solutionScanner.Scan(scanOptions.Directory, report.Projects);
    var assessor = host.Services.GetRequiredService<IModernizationAssessor>();
    var assessment = assessor.Assess(report.Projects, solutionResult);
    var diagnostics = report.Diagnostics.Concat(solutionResult.Diagnostics).ToArray();

    if (scanOptions.Format == "json")
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            report.Projects,
            solutionResult.Solutions,
            solutionResult.DependencyEdges,
            solutionResult.CircularDependencies,
            Assessment = assessment,
            Diagnostics = diagnostics
        }, new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        }));
    }
    else
    {
        PrintTextReport(scanOptions.Directory, report, solutionResult, assessment, diagnostics);
    }
}
catch (Exception exception) when (
    exception is IOException
        or UnauthorizedAccessException
        or ArgumentException
        or NotSupportedException
        or SecurityException)
{
    Console.Error.WriteLine($"Scan failed: {exception.Message}");
    Environment.ExitCode = 1;
}

static void PrintUsage()
{
    Console.WriteLine("LegacyLens - local .NET project inventory and modernization assessment");
    Console.WriteLine("Usage: legacylens scan <directory> [--format <text|json>]");
}

static void PrintTextReport(
    string directory,
    ScanReport report,
    SolutionScanResult solutionResult,
    ModernizationAssessment assessment,
    IReadOnlyList<ScanDiagnostic> diagnostics)
{
    Console.WriteLine($"LegacyLens scan: {Path.GetFullPath(directory)}");
    Console.WriteLine($"Projects discovered: {report.Projects.Count}");
    Console.WriteLine($"Solutions discovered: {solutionResult.Solutions.Count}");
    Console.WriteLine($"Project dependencies: {solutionResult.DependencyEdges.Count}");
    Console.WriteLine($"Circular dependencies: {solutionResult.CircularDependencies.Count}");
    Console.WriteLine($"Modernization findings: {assessment.Findings.Count}");
    Console.WriteLine($"Diagnostics: {diagnostics.Count}");

    foreach (var solution in solutionResult.Solutions)
    {
        Console.WriteLine();
        Console.WriteLine($"Solution: {solution.SolutionName} ({solution.ProjectPaths.Count} projects)");
        foreach (var projectPath in solution.ProjectPaths)
            Console.WriteLine($"  {projectPath}");
    }

    if (solutionResult.DependencyEdges.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Project dependency graph:");
        foreach (var edge in solutionResult.DependencyEdges)
            Console.WriteLine($"  {Path.GetFileNameWithoutExtension(edge.SourceProjectPath)} -> {Path.GetFileNameWithoutExtension(edge.TargetProjectPath)}");
    }

    if (solutionResult.CircularDependencies.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Circular dependencies:");
        foreach (var cycle in solutionResult.CircularDependencies)
            Console.WriteLine($"  {string.Join(" -> ", cycle.Select(Path.GetFileNameWithoutExtension))}");
    }

    if (assessment.Findings.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Modernization assessment:");
        foreach (var finding in assessment.Findings)
        {
            Console.WriteLine($"  [{finding.Severity}] {finding.RuleId}: {finding.Title}");
            if (!string.IsNullOrWhiteSpace(finding.ProjectPath))
                Console.WriteLine($"    Project: {finding.ProjectPath}");
            Console.WriteLine($"    {finding.Description}");
            Console.WriteLine($"    Evidence: {finding.Evidence}");
            Console.WriteLine($"    Recommendation: {finding.Recommendation}");
        }
    }

    foreach (var project in report.Projects)
    {
        Console.WriteLine();
        Console.WriteLine($"{project.ProjectName} [{project.ProjectFormat}]");
        Console.WriteLine($"  Path: {project.ProjectPath}");
        Console.WriteLine($"  Target frameworks: {(project.TargetFrameworks.Count == 0 ? "(not declared)" : string.Join(", ", project.TargetFrameworks))}");
        Console.WriteLine($"  Project references: {project.ProjectReferences.Count}");
        if (project.UnresolvedProjectReferences.Count > 0)
            Console.WriteLine($"  Unresolved project references: {string.Join(", ", project.UnresolvedProjectReferences)}");
        Console.WriteLine($"  Package references: {project.PackageReferences.Count}");
        Console.WriteLine($"  packages.config entries: {project.PackagesConfigDependencies.Count}");
        Console.WriteLine($"  Declared hint paths: {project.DeclaredHintPaths.Count}");
        if (project.UnresolvedHintPaths.Count > 0)
            Console.WriteLine($"  Unresolved hint paths: {string.Join(", ", project.UnresolvedHintPaths)}");
    }

    if (diagnostics.Count == 0)
        return;

    Console.WriteLine();
    Console.WriteLine("Diagnostics:");
    foreach (var diagnostic in diagnostics)
    {
        var location = string.IsNullOrWhiteSpace(diagnostic.Path)
            ? string.Empty
            : $" ({diagnostic.Path})";
        Console.WriteLine($"  [{diagnostic.Code}]{location} {diagnostic.Message}");
    }
}
