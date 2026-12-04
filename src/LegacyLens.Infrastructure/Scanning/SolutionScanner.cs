using System.Security;
using System.Text.RegularExpressions;
using LegacyLens.Core.Abstractions;
using LegacyLens.Core.Models;

namespace LegacyLens.Infrastructure.Scanning;

public sealed class SolutionScanner : ISolutionScanner
{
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

    private static readonly Regex ProjectLine = new(
        "^\\s*Project\\(\\\"\\{[^}]+\\}\\\"\\)\\s*=\\s*\\\"[^\\\"]+\\\",\\s*\\\"([^\\\"]+\\.csproj)\\\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public SolutionScanResult Scan(string rootDirectory, IReadOnlyList<ProjectInventory> projects)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(projects);

        var root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Directory not found: {root}");

        var solutions = new List<SolutionInventory>();
        var diagnostics = new List<ScanDiagnostic>();
        var pending = new Stack<string>();
        var visited = new HashSet<string>(PathComparer);
        pending.Push(root);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            string key;
            try
            {
                key = ResolveDirectoryKey(directory);
            }
            catch (Exception ex) when (IsFileSystemException(ex))
            {
                diagnostics.Add(new ScanDiagnostic("SOLUTION_DIRECTORY_ACCESS_FAILED", ex.Message, directory));
                continue;
            }

            if (!visited.Add(key))
                continue;

            try
            {
                foreach (var solutionPath in Directory.EnumerateFiles(directory, "*.sln", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        solutions.Add(ParseSolution(solutionPath));
                    }
                    catch (Exception ex) when (IsFileSystemException(ex) || ex is InvalidDataException)
                    {
                        diagnostics.Add(new ScanDiagnostic("SOLUTION_PARSE_FAILED", ex.Message, solutionPath));
                    }
                }
            }
            catch (Exception ex) when (IsFileSystemException(ex))
            {
                diagnostics.Add(new ScanDiagnostic("SOLUTION_ENUMERATION_FAILED", ex.Message, directory));
            }

            try
            {
                foreach (var child in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!ExcludedDirectoryNames.Contains(Path.GetFileName(child)))
                        pending.Push(child);
                }
            }
            catch (Exception ex) when (IsFileSystemException(ex))
            {
                diagnostics.Add(new ScanDiagnostic("SOLUTION_DIRECTORY_ENUMERATION_FAILED", ex.Message, directory));
            }
        }

        var projectPaths = projects.Select(project => Path.GetFullPath(project.ProjectPath))
            .ToHashSet(PathComparer);

        var edges = projects
            .SelectMany(project => project.ProjectReferences
                .Where(projectPaths.Contains)
                .Select(target => new ProjectDependencyEdge(
                    Path.GetFullPath(project.ProjectPath), Path.GetFullPath(target))))
            .DistinctBy(edge => $"{edge.SourceProjectPath}\n{edge.TargetProjectPath}", PathComparer)
            .OrderBy(edge => edge.SourceProjectPath, PathComparer)
            .ThenBy(edge => edge.TargetProjectPath, PathComparer)
            .ToArray();

        var cycles = FindCycles(projectPaths, edges);

        return new SolutionScanResult(
            solutions.OrderBy(solution => solution.SolutionPath, PathComparer).ToArray(),
            edges,
            cycles,
            diagnostics.OrderBy(diagnostic => diagnostic.Path ?? string.Empty, PathComparer).ToArray());
    }

    private static SolutionInventory ParseSolution(string solutionPath)
    {
        var solutionDirectory = Path.GetDirectoryName(solutionPath)!;
        var projectPaths = new List<string>();

        foreach (var line in File.ReadLines(solutionPath))
        {
            var match = ProjectLine.Match(line);
            if (!match.Success)
                continue;

            var relativePath = match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
            projectPaths.Add(Path.GetFullPath(Path.Combine(solutionDirectory, relativePath)));
        }

        return new SolutionInventory(
            Path.GetFullPath(solutionPath),
            Path.GetFileNameWithoutExtension(solutionPath),
            projectPaths.Distinct(PathComparer).OrderBy(path => path, PathComparer).ToArray());
    }

    private static IReadOnlyList<IReadOnlyList<string>> FindCycles(
        HashSet<string> projectPaths,
        IReadOnlyList<ProjectDependencyEdge> edges)
    {
        var adjacency = projectPaths.ToDictionary(path => path, _ => new List<string>(), PathComparer);
        foreach (var edge in edges)
            adjacency[edge.SourceProjectPath].Add(edge.TargetProjectPath);

        var state = new Dictionary<string, int>(PathComparer);
        var stack = new List<string>();
        var cycles = new List<IReadOnlyList<string>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string project)
        {
            state[project] = 1;
            stack.Add(project);

            foreach (var dependency in adjacency[project])
            {
                if (!state.TryGetValue(dependency, out var dependencyState))
                {
                    Visit(dependency);
                }
                else if (dependencyState == 1)
                {
                    var start = stack.FindLastIndex(path => PathComparer.Equals(path, dependency));
                    if (start >= 0)
                    {
                        var cycle = stack.Skip(start).Append(dependency).ToArray();
                        var key = string.Join("|", cycle.Take(cycle.Length - 1)
                            .OrderBy(path => path, PathComparer));
                        if (seen.Add(key))
                            cycles.Add(cycle);
                    }
                }
            }

            stack.RemoveAt(stack.Count - 1);
            state[project] = 2;
        }

        foreach (var project in projectPaths.OrderBy(path => path, PathComparer))
        {
            if (!state.ContainsKey(project))
                Visit(project);
        }

        return cycles;
    }

    private static string ResolveDirectoryKey(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var target = new DirectoryInfo(fullPath).ResolveLinkTarget(returnFinalTarget: true);
        return target is null ? fullPath : Path.GetFullPath(target.FullName);
    }

    private static bool IsFileSystemException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or SecurityException;
}
