using System.Security;
using System.Xml;
using System.Xml.Linq;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;

namespace LegacyLens.Infrastructure.Scanning;

public sealed class ProjectScanner : IProjectScanner
{
    // Uses the platform's conventional path comparison. This does not probe the
    // underlying volume, so case-insensitive non-Windows volumes (for example,
    // some macOS configurations) may not have their exact filesystem semantics.
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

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
        var packagesConfigCache = new Dictionary<string, string[]>(PathComparer);
        var visitedDirectories = new HashSet<string>(PathComparer);
        var pendingDirectories = new Stack<string>();

        visitedDirectories.Add(NormalizeDirectoryKey(root));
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
                        projects.Add(ParseProject(projectPath, diagnostics, packagesConfigCache));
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
                    var dirName = Path.GetFileName(childDirectory);
                    if (ExcludedDirectoryNames.Contains(dirName))
                        continue;

                    var childKey = NormalizeDirectoryKey(childDirectory);
                    if (!visitedDirectories.Add(childKey))
                    {
                        diagnostics.Add(new ScanDiagnostic(
                            "DIRECTORY_TARGET_ALREADY_VISITED",
                            "Skipped directory whose resolved target was already visited during traversal.",
                            childDirectory));
                        continue;
                    }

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
            .OrderBy(project => project.ProjectPath, PathComparer)
            .ToArray();

        var orderedDiagnostics = diagnostics
            .OrderBy(diagnostic => diagnostic.Path ?? string.Empty, PathComparer)
            .ThenBy(diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .ToArray();

        return new ScanReport(orderedProjects, orderedDiagnostics);
    }

    private static string NormalizeDirectoryKey(string directoryPath)
    {
        var fullPath = Path.GetFullPath(directoryPath);
        try
        {
            var info = new DirectoryInfo(fullPath);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target is not null
                ? Path.GetFullPath(target.FullName)
                : fullPath;
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            return fullPath;
        }
    }

    private static ProjectInventory ParseProject(
        string projectPath,
        List<ScanDiagnostic> diagnostics,
        Dictionary<string, string[]> packagesConfigCache)
    {
        var document = XDocument.Load(projectPath, LoadOptions.None);
        var project = document.Root ?? throw new InvalidDataException(
            $"Project file has no root element: {projectPath}");

        var projectDirectory = Path.GetDirectoryName(projectPath)!;

        var declaredTargetFrameworks = Values(project, "TargetFrameworks")
            .Concat(Values(project, "TargetFramework"))
            .Concat(Values(project, "TargetFrameworkVersion"))
            .ToArray();

        // SDK-style projects commonly inherit TargetFramework from a shared
        // Directory.Build.props file. Inspect the nearest ancestor file when
        // the project itself has no framework declaration. This is static
        // inspection only; conditions and imported property evaluation remain
        // intentionally unsupported.
        var targetFrameworkValues = declaredTargetFrameworks.Length > 0
            ? declaredTargetFrameworks
            : ReadDirectoryBuildTargetFrameworks(projectDirectory);

        var targetFrameworks = targetFrameworkValues
            .SelectMany(value => value.Split(
                ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var rawProjectReferences = project.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToArray();

        var resolvedProjectReferences = new List<string>();
        var unresolvedProjectReferences = new List<string>();

        foreach (var rawRef in rawProjectReferences)
        {
            if (ContainsUnexpandedMsBuildExpression(rawRef))
            {
                unresolvedProjectReferences.Add(rawRef);
                continue;
            }

            var normalizedRef = NormalizeSeparators(rawRef);
            resolvedProjectReferences.Add(Path.GetFullPath(Path.Combine(projectDirectory, normalizedRef)));
        }

        var packageReferences = project.Descendants()
            .Where(element => element.Name.LocalName == "PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var rawHintPaths = project.Descendants()
            .Where(element => element.Name.LocalName == "Reference")
            .SelectMany(element => element.Elements()
                .Where(child => child.Name.LocalName == "HintPath")
                .Select(child => child.Value.Trim()))
            .Where(path => path.Length > 0)
            .ToArray();

        var declaredHintPaths = new List<string>();
        var unresolvedHintPaths = new List<string>();

        foreach (var rawHintPath in rawHintPaths)
        {
            if (ContainsUnexpandedMsBuildExpression(rawHintPath))
            {
                unresolvedHintPaths.Add(rawHintPath);
                continue;
            }

            declaredHintPaths.Add(NormalizeSeparators(rawHintPath));
        }

        var packagesConfigPath = Path.GetFullPath(Path.Combine(projectDirectory, "packages.config"));
        if (!packagesConfigCache.TryGetValue(packagesConfigPath, out var packagesConfigDependencies))
        {
            packagesConfigDependencies = ReadPackagesConfig(packagesConfigPath, diagnostics);
            packagesConfigCache.Add(packagesConfigPath, packagesConfigDependencies);
        }

        var isSdkStyle = project.Attribute("Sdk") is not null
            || project.Descendants().Any(element => element.Name.LocalName == "Sdk");

        return new ProjectInventory(
            Path.GetFullPath(projectPath),
            Path.GetFileNameWithoutExtension(projectPath),
            isSdkStyle ? "SDK-style" : "Legacy MSBuild",
            targetFrameworks,
            resolvedProjectReferences
                .Distinct(PathComparer)
                .OrderBy(value => value, PathComparer)
                .ToArray(),
            unresolvedProjectReferences
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray(),
            packageReferences,
            packagesConfigDependencies,
            declaredHintPaths
                .Distinct(PathComparer)
                .OrderBy(value => value, PathComparer)
                .ToArray(),
            unresolvedHintPaths
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray());
    }

    private static string[] ReadDirectoryBuildTargetFrameworks(string projectDirectory)
    {
        var directory = new DirectoryInfo(projectDirectory);

        while (directory is not null)
        {
            var propsPath = Path.Combine(directory.FullName, "Directory.Build.props");
            if (File.Exists(propsPath))
            {
                try
                {
                    var document = XDocument.Load(propsPath, LoadOptions.None);
                    if (document.Root is null)
                        return Array.Empty<string>();

                    return Values(document.Root, "TargetFrameworks")
                        .Concat(Values(document.Root, "TargetFramework"))
                        .Concat(Values(document.Root, "TargetFrameworkVersion"))
                        .ToArray();
                }
                catch (Exception exception) when (IsProjectReadException(exception))
                {
                    return Array.Empty<string>();
                }
            }

            directory = directory.Parent;
        }

        return Array.Empty<string>();
    }

    private static string[] ReadPackagesConfig(string packagesConfigPath, List<ScanDiagnostic> diagnostics)
    {
        if (!File.Exists(packagesConfigPath))
            return Array.Empty<string>();

        try
        {
            var doc = XDocument.Load(packagesConfigPath, LoadOptions.None);
            if (doc.Root is null)
            {
                diagnostics.Add(new ScanDiagnostic(
                    "PACKAGES_CONFIG_PARSE_FAILED",
                    "packages.config has no root element.",
                    packagesConfigPath));
                return Array.Empty<string>();
            }

            return doc.Root.Descendants()
                .Where(element => element.Name.LocalName == "package")
                .Select(element => (string?)element.Attribute("id"))
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception) when (IsProjectReadException(exception))
        {
            diagnostics.Add(new ScanDiagnostic(
                "PACKAGES_CONFIG_PARSE_FAILED",
                exception.Message,
                packagesConfigPath));
            return Array.Empty<string>();
        }
    }

    private static string NormalizeSeparators(string path) =>
        path.Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);

    private static bool ContainsUnexpandedMsBuildExpression(string value) =>
        value.Contains("$(", StringComparison.Ordinal);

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
