namespace DrxPacker.Models;

public sealed class CompareResult
{
    public List<PackFileStatus> RequiredFiles { get; } = [];
    public List<PackFileStatus> Missing { get; } = [];
    public List<PackFileStatus> Outdated { get; } = [];
    public List<PackFileStatus> Ok { get; } = [];
    public List<string> ExtraMods { get; } = [];

    public int RequiredCount => RequiredFiles.Count;
    public int InstalledCount => Ok.Count + Outdated.Count;
    public int MissingCount => Missing.Count;
    public int OutdatedCount => Outdated.Count;
    public int ExtraCount => ExtraMods.Count;

    public IEnumerable<PackFileStatus> RequiredMods => RequiredFiles.Where(file => file.IsMod);
    public IEnumerable<PackFileStatus> OkMods => Ok.Where(file => file.IsMod);
    public IEnumerable<PackFileStatus> MissingMods => Missing.Where(file => file.IsMod);
    public IEnumerable<PackFileStatus> OutdatedMods => Outdated.Where(file => file.IsMod);

    public int RequiredModCount => RequiredMods.Count();
    public int InstalledModCount => OkMods.Count() + OutdatedMods.Count();
    public int MissingModCount => MissingMods.Count();
    public int OutdatedModCount => OutdatedMods.Count();
}
