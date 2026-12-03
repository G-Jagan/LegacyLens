using LegacyLens.Infrastructure.Scanning;
using Xunit;

namespace LegacyLens.Tests;

public sealed class ProjectScannerTests
{
    [Fact]
    public void Scan_ReadsSdkStyleProjectMetadata()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "Sample.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Example.Package" Version="1.2.3" />
                  </ItemGroup>
                </Project>
                """);

            var report = new ProjectScanner().Scan(root);

            var project = Assert.Single(report.Projects);
            Assert.Empty(report.Diagnostics);
            Assert.Equal("Sample", project.ProjectName);
            Assert.Equal("SDK-style", project.ProjectFormat);
            Assert.Contains("net8.0", project.TargetFrameworks);
            Assert.Contains("Example.Package", project.PackageReferences);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Scan_RecognizesLegacyMsbuildProjectAndTargetFrameworkVersion()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "Legacy.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup>
                    <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>
                  </PropertyGroup>
                </Project>
                """);

            var project = Assert.Single(new ProjectScanner().Scan(root).Projects);

            Assert.Equal("Legacy MSBuild", project.ProjectFormat);
            Assert.Contains("v4.7.2", project.TargetFrameworks);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Scan_ContinuesWhenAProjectFileContainsMalformedXml()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "A-Broken.csproj", "<Project><PropertyGroup>");
            WriteProject(root, "B-Valid.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                </Project>
                """);

            var report = new ProjectScanner().Scan(root);

            var project = Assert.Single(report.Projects);
            Assert.Equal("B-Valid", project.ProjectName);
            var diagnostic = Assert.Single(report.Diagnostics);
            Assert.Equal("PROJECT_PARSE_FAILED", diagnostic.Code);
            Assert.EndsWith("A-Broken.csproj", diagnostic.Path!);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Scan_SkipsGeneratedAndPackageDirectories()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "Root.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

            var excludedDirectories = new[]
            {
                "bin", "obj", "packages", ".git", ".vs", ".idea", "node_modules", "TestResults"
            };

            foreach (var name in excludedDirectories)
            {
                var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                var fileName = $"{name.TrimStart('.').Replace('.', '-')}.csproj";
                WriteProject(directory, fileName, """<Project Sdk="Microsoft.NET.Sdk" />""");
            }

            var report = new ProjectScanner().Scan(root);

            Assert.Equal("Root", Assert.Single(report.Projects).ProjectName);
            Assert.Empty(report.Diagnostics);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Scan_CollectsMultipleFrameworksAndDeduplicatesReferences()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "MultiTarget.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFrameworks>net8.0;net10.0;net8.0</TargetFrameworks></PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../Other/Other.csproj" />
                    <ProjectReference Include="../Other/Other.csproj" />
                    <PackageReference Include="Example.Package" Version="1.0.0" />
                    <PackageReference Include="Example.Package" Version="1.0.0" />
                  </ItemGroup>
                </Project>
                """);

            var project = Assert.Single(new ProjectScanner().Scan(root).Projects);

            Assert.Equal(new[] { "net10.0", "net8.0" }, project.TargetFrameworks);
            Assert.Single(project.ProjectReferences);
            Assert.EndsWith(Path.Combine("Other", "Other.csproj"), project.ProjectReferences[0]);
            Assert.Single(project.PackageReferences);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Scan_ThrowsForMissingDirectory()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        Assert.Throws<DirectoryNotFoundException>(() => new ProjectScanner().Scan(missing));
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void WriteProject(string directory, string fileName, string content) =>
        File.WriteAllText(Path.Combine(directory, fileName), content);
}
