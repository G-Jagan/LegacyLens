using LegacyLens.Infrastructure.Scanning;
using Xunit;

namespace LegacyLens.Tests;

public sealed class ProjectScannerTests
{
    [Fact]
    public void Scan_ReadsSdkStyleProjectMetadata()
    {
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, "Sample.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Example.Package" Version="1.2.3" />
                  </ItemGroup>
                </Project>
                """);

            var result = new ProjectScanner().Scan(root);

            var project = Assert.Single(result);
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
        var root = Path.Combine(Path.GetTempPath(), $"LegacyLens-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            File.WriteAllText(Path.Combine(root, "Legacy.csproj"), """
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <PropertyGroup>
                    <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>
                  </PropertyGroup>
                </Project>
                """);

            var project = Assert.Single(new ProjectScanner().Scan(root));

            Assert.Equal("Legacy MSBuild", project.ProjectFormat);
            Assert.Contains("v4.7.2", project.TargetFrameworks);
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
}
