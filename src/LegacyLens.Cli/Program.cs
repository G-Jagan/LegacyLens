using System.Security;
using System.Text.Json;
using LegacyLens.Cli;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;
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

using var host = builder.Build();

try
{
    var scanner = host.Services.GetRequiredService<IProjectScanner>();
    var report = scanner.Scan(scanOptions.Directory);

    if (scanOptions.Format == "json")
    {
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
    else
    {
        PrintTextReport(scanOptions.Directory, report);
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
    Console.WriteLine("LegacyLens - local .NET project inventory");
    Console.WriteLine("Usage: legacylens scan <directory> [--format <text|json>]");
}

static void PrintTextReport(string directory, ScanReport report)
{
    Console.WriteLine($"LegacyLens scan: {Path.GetFullPath(directory)}");
    Console.WriteLine($"Projects discovered: {report.Projects.Count}");
    Console.WriteLine($"Diagnostics: {report.Diagnostics.Count}");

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

    if (report.Diagnostics.Count == 0)
        return;

    Console.WriteLine();
    Console.WriteLine("Diagnostics:");
    foreach (var diagnostic in report.Diagnostics)
    {
        var location = string.IsNullOrWhiteSpace(diagnostic.Path)
            ? string.Empty
            : $" ({diagnostic.Path})";
        Console.WriteLine($"  [{diagnostic.Code}]{location} {diagnostic.Message}");
    }
}
