using LegacyLens.Infrastructure.Scanning;
using Xunit;

namespace LegacyLens.Tests;

public sealed class SolutionScannerTests
{
    [Fact]
    public void Scan_DiscoversSolutionBuildsDependencyGraphAndDetectsCircularReferences()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        var appDirectory = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
        var sharedDirectory = Directory.CreateDirectory(Path.Combine(root, "Shared")).FullName;

        try
        {
            File.WriteAllText(Path.Combine(appDirectory, "App.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><ProjectReference Include="..\Shared\Shared.csproj" /></ItemGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(sharedDirectory, "Shared.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><ProjectReference Include="..\App\App.csproj" /></ItemGroup>
                </Project>
                """);

            File.WriteAllText(Path.Combine(root, "Sample.sln"), """
                Microsoft Visual Studio Solution File, Format Version 12.00
                # Visual Studio Version 17
                Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "App", "App\App.csproj", "{11111111-1111-1111-1111-111111111111}"
                EndProject
                Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Shared", "Shared\Shared.csproj", "{22222222-2222-2222-2222-222222222222}"
                EndProject
                Global
                EndGlobal
                """);

            var projects = new ProjectScanner().Scan(root).Projects;
            var result = new SolutionScanner().Scan(root, projects);

            var solution = Assert.Single(result.Solutions);
            Assert.Equal("Sample", solution.SolutionName);
            Assert.Equal(2, solution.ProjectPaths.Count);
            Assert.Equal(2, result.DependencyEdges.Count);
            Assert.Single(result.CircularDependencies);
            Assert.Empty(result.Diagnostics);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // Best-effort temporary directory cleanup.
            }
        }
    }

    [Fact]
    public void Scan_ReturnsEmptyGraphWhenNoSolutionsOrProjectReferencesExist()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, "Standalone.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk" />
                """);

            var projects = new ProjectScanner().Scan(root).Projects;
            var result = new SolutionScanner().Scan(root, projects);

            Assert.Empty(result.Solutions);
            Assert.Empty(result.DependencyEdges);
            Assert.Empty(result.CircularDependencies);
            Assert.Empty(result.Diagnostics);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // Best-effort temporary directory cleanup.
            }
        }
    }
}
