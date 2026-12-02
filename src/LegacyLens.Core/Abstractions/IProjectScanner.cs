using LegacyLens.Core.Models;

namespace LegacyLens.Core.Abstractions;

public interface IProjectScanner
{
    IReadOnlyList<ProjectInventory> Scan(string rootDirectory);
}
