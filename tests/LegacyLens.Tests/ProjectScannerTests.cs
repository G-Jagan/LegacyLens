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
    public void Scan_ThrowsForMissingDirectory()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        Assert.Throws<DirectoryNotFoundException>(() => new ProjectScanner().Scan(missing));
    }
}
