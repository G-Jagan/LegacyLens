namespace LegacyLens.Cli;

public sealed record ScanCommandOptions(string Directory, string Format);

public static class ScanCommandOptionsParser
{
    public static bool TryParse(
        IReadOnlyList<string> arguments,
        out ScanCommandOptions? options,
        out string? error)
    {
        string? directory = null;
        var format = "text";
        var formatSpecified = false;

        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];

            if (string.Equals(argument, "--format", StringComparison.OrdinalIgnoreCase))
            {
                if (formatSpecified)
                    return Fail("The --format option can only be specified once.", out options, out error);

                if (index + 1 >= arguments.Count)
                    return Fail("The --format option requires a value: text or json.", out options, out error);

                format = arguments[++index].ToLowerInvariant();
                if (format is not ("text" or "json"))
                    return Fail($"Unsupported output format: {format}", out options, out error);

                formatSpecified = true;
                continue;
            }

            if (argument.StartsWith("-", StringComparison.Ordinal))
                return Fail($"Unknown option: {argument}", out options, out error);

            if (directory is not null)
                return Fail($"Unexpected extra argument: {argument}", out options, out error);

            directory = argument;
        }

        if (string.IsNullOrWhiteSpace(directory))
            return Fail("A directory to scan is required.", out options, out error);

        options = new ScanCommandOptions(directory, format);
        error = null;
        return true;
    }

    private static bool Fail(
        string message,
        out ScanCommandOptions? options,
        out string? error)
    {
        options = null;
        error = message;
        return false;
    }
}
