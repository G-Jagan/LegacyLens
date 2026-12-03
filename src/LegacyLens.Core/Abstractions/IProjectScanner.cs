using LegacyLens.Core.Models;

namespace LegacyLens.Core.Abstractions;

public interface IProjectScanner
{
    ScanReport Scan(string rootDirectory);
}
