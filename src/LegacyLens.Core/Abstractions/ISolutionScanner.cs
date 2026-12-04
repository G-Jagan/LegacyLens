using LegacyLens.Core.Models;

namespace LegacyLens.Core.Abstractions;

public interface ISolutionScanner
{
    SolutionScanResult Scan(string rootDirectory, IReadOnlyList<ProjectInventory> projects);
}
