using System.Text.Json;
using LegacyLens.Core.Abstractions;
using LegacyLens.Infrastructure.Scanning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton<IProjectScanner, ProjectScanner>();

using var host = builder.Build();

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine("LegacyLens - local .NET project inventory");
    Console.WriteLine("Usage: legacylens scan <directory> [--format json]");
    return;
}

if (!string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase) || args.Length < 2)
{
    Console.Error.WriteLine("Invalid command. Run 'legacylens --help' for usage.");
    Environment.ExitCode = 2;
    return;
}

try
{
    var scanner = host.Services.GetRequiredService<IProjectScanner>();
    var projects = scanner.Scan(args[1]);

    if (args.Skip(2).Contains("--format", StringComparer.OrdinalIgnoreCase)
        && args.Skip(2).Contains("json", StringComparer.OrdinalIgnoreCase))
    {
        Console.WriteLine(JsonSerializer.Serialize(projects, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
    else
    {
        Console.WriteLine($"LegacyLens scan: {Path.GetFullPath(args[1])}");
        Console.WriteLine($"Projects discovered: {projects.Count}");
        foreach (var project in projects)
        {
            Console.WriteLine();
            Console.WriteLine($"{project.ProjectName} [{project.ProjectFormat}]");
            Console.WriteLine($"  Path: {project.ProjectPath}");
            Console.WriteLine($"  Target frameworks: {(project.TargetFrameworks.Count == 0 ? "(not declared)" : string.Join(", ", project.TargetFrameworks))}");
            Console.WriteLine($"  Project references: {project.ProjectReferences.Count}");
            Console.WriteLine($"  Package references: {project.PackageReferences.Count}");
        }
    }
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Xml.XmlException or ArgumentException)
{
    Console.Error.WriteLine($"Scan failed: {exception.Message}");
    Environment.ExitCode = 1;
}
