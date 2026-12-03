using System.Security;
using System.Xml;
using System.Xml.Linq;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;

namespace LegacyLens.Infrastructure.Scanning;

public sealed class ProjectScanner : IProjectScanner
{
    private static readonly HashSet<string> ExcludedDirectoryNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".git", ".vs", ".idea", "bin", "obj", "packages",
            "node_modules", "TestResults"
        };

    public ScanReport Scan(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        var root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Directory not found: {root}");

        var projects = new List<ProjectInventory>();
        var diagnostics = new List<ScanDiagnostic>();
        var pendingDirectories = new Stack<string>();
        pendingDirectories.Push(root);

        while (pendingDirectories.Count > 0)
        {
            var currentDirectory = pendingDirectories.Pop();

            try
            {
                foreach (var projectPath in Directory.EnumerateFiles(
                    currentDirectory, "*.csproj", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        projects.Add(ParseProject(projectPath));
                    }
                    catch (Exception exception) when (IsProjectReadException(exception))
                    {
                        diagnostics.Add(new ScanDiagnostic(
                            "PROJECT_PARSE_FAILED", exception.Message, projectPath));
                    }
                }
            }
            catch (Exception exception) when (IsFileSystemException(exception))
            {
                diagnostics.Add(new ScanDiagnostic(
                    "PROJECT_ENUMERATION_FAILED", exception.Message, currentDirectory));
            }

            try
            {
                foreach (var childDirectory in Directory.EnumerateDirectories(
                    currentDirectory, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!ExcludedDirectoryNames.Contains(new DirectoryInfo(childDirectory).Name))
                        pendingDirectories.Push(childDirectory);
                }
            }
            catch (Exception exception) when (IsFileSystemException(exception))
            {
                diagnostics.Add(new ScanDiagnostic(
                    "DIRECTORY_ENUMERATION_FAILED", exception.Message, currentDirectory));
            }
        }

        var orderedProjects = projects
            .OrderBy(project => project.ProjectPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var orderedDiagnostics = diagnostics
            .OrderBy(diagnostic => diagnostic.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .ToArray();

        return new ScanReport(orderedProjects, orderedDiagnostics);
    }

    private static ProjectInventory ParseProject(string projectPath)
    {
        var document = XDocument.Load(projectPath, LoadOptions.None);
        var project = document.Root ?? throw new InvalidDataException(
            $"Project file has no root element: {projectPath}");

        var targetFrameworks = Values(project, "TargetFrameworks")
            .Concat(Values(project, "TargetFramework"))
            .Concat(Values(project, "TargetFrameworkVersion"))
            .SelectMany(value => value.Split(
                ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var projectDirectory = Path.GetDirectoryName(projectPath)!;
        var projectReferences = project.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => Path.GetFullPath(Path.Combine(projectDirectory, value!)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var packageReferences = project.Descendants()
            .Where(element => element.Name.LocalName == "PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var isSdkStyle = project.Attribute("Sdk") is not null
            || project.Descendants().Any(element => element.Name.LocalName == "Sdk");

        return new ProjectInventory(
            Path.GetFullPath(projectPath),
            Path.GetFileNameWithoutExtension(projectPath),
            isSdkStyle ? "SDK-style" : "Legacy MSBuild",
            targetFrameworks,
            projectReferences,
            packageReferences);
    }

    private static IEnumerable<string> Values(XElement project, string elementName) =>
        project.Descendants()
            .Where(element => element.Name.LocalName == elementName)
            .Select(element => element.Value.Trim())
            .Where(value => value.Length > 0);

    private static bool IsProjectReadException(Exception exception) =>
        exception is XmlException
            or InvalidDataException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or SecurityException;

    private static bool IsFileSystemException(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or SecurityException;
}
