using System.Text.Json;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;
using LegacyLens.Infrastructure.Scanning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton<IProjectScanner, ProjectScanner>();

using var host = builder.Build();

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

string? directory = null;
var format = "text";
var formatSpecified = false;

for (var index = 1; index < args.Length; index++)
{
    var argument = args[index];

    if (string.Equals(argument, "--format", StringComparison.OrdinalIgnoreCase))
    {
        if (formatSpecified)
        {
            Console.Error.WriteLine("The --format option can only be specified once.");
            PrintUsage();
            Environment.ExitCode = 2;
            return;
        }

        if (index + 1 >= args.Length)
        {
            Console.Error.WriteLine("The --format option requires a value: text or json.");
            PrintUsage();
            Environment.ExitCode = 2;
            return;
        }

        format = args[++index].ToLowerInvariant();
        if (format is not ("text" or "json"))
        {
            Console.Error.WriteLine($"Unsupported output format: {format}");
            PrintUsage();
            Environment.ExitCode = 2;
            return;
        }

        formatSpecified = true;
        continue;
    }

    if (argument.StartsWith("-", StringComparison.Ordinal))
    {
        Console.Error.WriteLine($"Unknown option: {argument}");
        PrintUsage();
        Environment.ExitCode = 2;
        return;
    }

    if (directory is not null)
    {
        Console.Error.WriteLine($"Unexpected extra argument: {argument}");
        PrintUsage();
        Environment.ExitCode = 2;
        return;
    }

    directory = argument;
}

if (string.IsNullOrWhiteSpace(directory))
{
    Console.Error.WriteLine("A directory to scan is required.");
    PrintUsage();
    Environment.ExitCode = 2;
    return;
}

try
{
    var scanner = host.Services.GetRequiredService<IProjectScanner>();
    var report = scanner.Scan(directory);

    if (format == "json")
    {
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
    else
    {
        PrintTextReport(directory, report);
    }
}
catch (Exception exception) when (
    exception is IOException
        or UnauthorizedAccessException
        or ArgumentException
        or NotSupportedException
        or System.Security.SecurityException)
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
        Console.WriteLine($"  Package references: {project.PackageReferences.Count}");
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
