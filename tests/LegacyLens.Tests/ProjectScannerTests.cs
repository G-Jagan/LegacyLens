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
            Assert.Empty(project.UnresolvedProjectReferences);
            Assert.Empty(project.PackagesConfigDependencies);
            Assert.Empty(project.DeclaredHintPaths);
            Assert.Empty(project.UnresolvedHintPaths);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_ReadsTargetFrameworkFromNearestDirectoryBuildProps()
    {
        var root = CreateTempDirectory();

        try
        {
            var projectDirectory = Directory.CreateDirectory(Path.Combine(root, "src", "App")).FullName;
            File.WriteAllText(Path.Combine(root, "Directory.Build.props"), """
                <Project>
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                </Project>
                """);
            WriteProject(projectDirectory, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

            var project = Assert.Single(new ProjectScanner().Scan(root).Projects);

            Assert.Equal(new[] { "net10.0" }, project.TargetFrameworks);
        }
        finally
        {
            TryDeleteDirectory(root);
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
            TryDeleteDirectory(root);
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
            TryDeleteDirectory(root);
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
            TryDeleteDirectory(root);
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
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_ThrowsForMissingDirectory()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        Assert.Throws<DirectoryNotFoundException>(() => new ProjectScanner().Scan(missing));
    }

    [Fact]
    public void Scan_SeparatesUnresolvedExpressionsAndPreservesDeclaredHintPaths()
    {
        var root = CreateTempDirectory();

        try
        {
            var projectDir = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
            WriteProject(projectDir, "App.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <ItemGroup>
                    <ProjectReference Include="$(SolutionDir)\Shared\Shared.csproj" />
                    <ProjectReference Include="..\Local\Local.csproj" />
                    <Reference Include="VendorLib">
                      <HintPath>..\lib\VendorLib.dll</HintPath>
                    </Reference>
                    <Reference Include="DynamicLib">
                      <HintPath>$(ThirdPartyDir)\DynamicLib.dll</HintPath>
                    </Reference>
                  </ItemGroup>
                </Project>
                """);

            var report = new ProjectScanner().Scan(root);
            var project = Assert.Single(report.Projects);

            Assert.Single(project.ProjectReferences);
            Assert.Equal(new[] { "$(SolutionDir)\\Shared\\Shared.csproj" }, project.UnresolvedProjectReferences);
            Assert.Equal(new[] { Path.Combine("..", "lib", "VendorLib.dll") }, project.DeclaredHintPaths);
            Assert.Equal(new[] { "$(ThirdPartyDir)\\DynamicLib.dll" }, project.UnresolvedHintPaths);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_MalformedPackagesConfigProducesDiagnosticAndRetainsProject()
    {
        var root = CreateTempDirectory();

        try
        {
            var projectDir = Directory.CreateDirectory(Path.Combine(root, "LegacyWeb")).FullName;
            WriteProject(projectDir, "LegacyWeb.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(projectDir, "packages.config"), "<packages><package id=\"Broken\"");

            var report = new ProjectScanner().Scan(root);

            var project = Assert.Single(report.Projects);
            Assert.Equal("LegacyWeb", project.ProjectName);
            Assert.Empty(project.PackagesConfigDependencies);

            var diagnostic = Assert.Single(report.Diagnostics);
            Assert.Equal("PACKAGES_CONFIG_PARSE_FAILED", diagnostic.Code);
            Assert.EndsWith("packages.config", diagnostic.Path!);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_MissingPackagesConfigLeavesDependenciesEmptyWithoutDiagnostics()
    {
        var root = CreateTempDirectory();

        try
        {
            WriteProject(root, "NoPackagesConfig.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.8</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);

            var report = new ProjectScanner().Scan(root);

            var project = Assert.Single(report.Projects);
            Assert.Empty(project.PackagesConfigDependencies);
            Assert.Empty(report.Diagnostics);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_MultipleProjectsSharingDirectoryReadSharedPackagesConfig()
    {
        var root = CreateTempDirectory();

        try
        {
            var sharedDir = Directory.CreateDirectory(Path.Combine(root, "SharedFolder")).FullName;
            WriteProject(sharedDir, "First.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);
            WriteProject(sharedDir, "Second.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(sharedDir, "packages.config"), """
                <?xml version="1.0" encoding="utf-8"?>
                <packages>
                  <package id="Newtonsoft.Json" version="13.0.3" targetFramework="net472" />
                  <package id="Serilog" version="3.1.1" targetFramework="net472" />
                </packages>
                """);

            var report = new ProjectScanner().Scan(root);

            Assert.Equal(2, report.Projects.Count);
            Assert.Empty(report.Diagnostics);
            Assert.All(report.Projects, project =>
                Assert.Equal(new[] { "Newtonsoft.Json", "Serilog" }, project.PackagesConfigDependencies));
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_MalformedSharedPackagesConfigProducesSingleDiagnostic()
    {
        var root = CreateTempDirectory();

        try
        {
            var sharedDir = Directory.CreateDirectory(Path.Combine(root, "SharedFolder")).FullName;
            WriteProject(sharedDir, "First.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);
            WriteProject(sharedDir, "Second.csproj", """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(sharedDir, "packages.config"), "<packages><package id=\"Broken\"");

            var report = new ProjectScanner().Scan(root);

            Assert.Equal(2, report.Projects.Count);
            var diagnostic = Assert.Single(report.Diagnostics);
            Assert.Equal("PACKAGES_CONFIG_PARSE_FAILED", diagnostic.Code);
            Assert.EndsWith("packages.config", diagnostic.Path!);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_SkipsCyclicDirectorySymlinkWhenSupportedByEnvironment()
    {
        var root = CreateTempDirectory();

        try
        {
            var subDir = Directory.CreateDirectory(Path.Combine(root, "Sub")).FullName;
            WriteProject(subDir, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

            var loopLinkPath = Path.Combine(subDir, "LoopToRoot");
            try
            {
                Directory.CreateSymbolicLink(loopLinkPath, root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // Symbolic link creation requires elevated privileges or Developer Mode on some environments.
                return;
            }

            var report = new ProjectScanner().Scan(root);

            var project = Assert.Single(report.Projects);
            Assert.Equal("App", project.ProjectName);
            var diagnostic = Assert.Single(report.Diagnostics);
            Assert.Equal("DIRECTORY_TARGET_ALREADY_VISITED", diagnostic.Code);
            Assert.Equal(loopLinkPath, diagnostic.Path);
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Scan_PreservesCaseDistinctDirectoriesOnCaseSensitiveFilesystems()
    {
        var root = CreateTempDirectory();

        try
        {
            var lowerDir = Directory.CreateDirectory(Path.Combine(root, "module")).FullName;
            var upperDir = Directory.CreateDirectory(Path.Combine(root, "Module")).FullName;

            var actualDirectoryNames = Directory.EnumerateDirectories(root)
                .Select(Path.GetFileName)
                .ToArray();
            if (actualDirectoryNames.Distinct(StringComparer.Ordinal).Count() < 2)
            {
                // The underlying volume treats these case variants as the same directory.
                return;
            }

            WriteProject(lowerDir, "Lower.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
            WriteProject(upperDir, "Upper.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");

            var report = new ProjectScanner().Scan(root);

            Assert.Equal(2, report.Projects.Count);
            Assert.Empty(report.Diagnostics);
            Assert.Equal(new[] { "Module", "module" },
                report.Projects.Select(p => Path.GetFileName(Path.GetDirectoryName(p.ProjectPath)!)).ToArray());
        }
        finally
        {
            TryDeleteDirectory(root);
        }
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void WriteProject(string directory, string fileName, string content) =>
        File.WriteAllText(Path.Combine(directory, fileName), content);

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }
}
