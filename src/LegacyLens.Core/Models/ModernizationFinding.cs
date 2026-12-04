namespace LegacyLens.Core.Models;

public sealed record ModernizationFinding(
    string RuleId,
    FindingSeverity Severity,
    string Title,
    string Description,
    string Evidence,
    string Recommendation,
    string? ProjectPath = null);
