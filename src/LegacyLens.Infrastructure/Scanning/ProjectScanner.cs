using System.Xml.Linq;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;

namespace LegacyLens.Infrastructure.Scanning;

public sealed class ProjectScanner : IProjectScanner
{
    public IReadOnlyList<ProjectInventory> Scan(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        var root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Directory not found: {root}");

        return Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(ParseProject)
            .ToArray();
    }

    private static ProjectInventory ParseProject(string projectPath)
    {
        var document = XDocument.Load(projectPath, LoadOptions.None);
        var project = document.Root ?? throw new InvalidDataException(
            $"Project file has no root element: {projectPath}");

        var targetFrameworks = Values(project, "TargetFrameworks")
            .Concat(Values(project, "TargetFramework"))
            .Concat(Values(project, "TargetFrameworkVersion"))
            .SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var projectDirectory = Path.GetDirectoryName(projectPath)!;
        var projectReferences = project.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => Path.GetFullPath(Path.Combine(projectDirectory, value!)))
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
}
