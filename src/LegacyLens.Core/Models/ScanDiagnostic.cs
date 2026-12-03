namespace LegacyLens.Core.Models;

public sealed record ScanDiagnostic(
    string Code,
    string Message,
    string? Path = null);
