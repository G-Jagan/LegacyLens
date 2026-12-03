using LegacyLens.Cli;
using Xunit;

namespace LegacyLens.Tests;

public sealed class ScanCommandOptionsParserTests
{
    [Fact]
    public void TryParse_AcceptsFormatBeforeOrAfterDirectory()
    {
        var beforeDirectory = Parse("--format", "JSON", "samples");
        var afterDirectory = Parse("samples", "--format", "json");

        Assert.Equal("samples", beforeDirectory.Directory);
        Assert.Equal("json", beforeDirectory.Format);
        Assert.Equal("samples", afterDirectory.Directory);
        Assert.Equal("json", afterDirectory.Format);
    }

    [Fact]
    public void TryParse_DefaultsToTextWhenFormatIsNotSpecified()
    {
        var options = Parse("samples");

        Assert.Equal("samples", options.Directory);
        Assert.Equal("text", options.Format);
    }

    [Fact]
    public void TryParse_RejectsUnknownOptionsAndExtraDirectories()
    {
        AssertInvalid(new[] { "samples", "--verbose" }, "Unknown option");
        AssertInvalid(new[] { "samples", "another-directory" }, "Unexpected extra argument");
    }

    [Fact]
    public void TryParse_RejectsMissingOrUnsupportedFormat()
    {
        AssertInvalid(new[] { "samples", "--format" }, "requires a value");
        AssertInvalid(new[] { "samples", "--format", "xml" }, "Unsupported output format");
    }

    [Fact]
    public void TryParse_RejectsDuplicateFormatOptionsAndMissingDirectory()
    {
        AssertInvalid(new[] { "samples", "--format", "json", "--format", "text" }, "only be specified once");
        AssertInvalid(Array.Empty<string>(), "directory to scan is required");
    }

    private static ScanCommandOptions Parse(params string[] arguments)
    {
        var success = ScanCommandOptionsParser.TryParse(arguments, out var options, out var error);
        Assert.True(success, error);
        return options!;
    }

    private static void AssertInvalid(string[] arguments, string expectedMessage)
    {
        var success = ScanCommandOptionsParser.TryParse(arguments, out var options, out var error);

        Assert.False(success);
        Assert.Null(options);
        Assert.Contains(expectedMessage, error!);
    }
}
