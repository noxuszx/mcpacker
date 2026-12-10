namespace DrxPacker.Models;

public sealed class CompareResult
{
    public List<PackFileStatus> RequiredMods { get; } = [];
    public List<string> ExtraMods { get; } = [];

    public IEnumerable<PackFileStatus> OkMods => RequiredMods.Where(file => file.State == PackFileState.Ok);
    public IEnumerable<PackFileStatus> MissingMods => RequiredMods.Where(file => file.State == PackFileState.Missing);
    public IEnumerable<PackFileStatus> OutdatedMods => RequiredMods.Where(file => file.State == PackFileState.Outdated);

    public int RequiredModCount => RequiredMods.Count;
    public int OkModCount => OkMods.Count();
    public int MissingModCount => MissingMods.Count();
    public int OutdatedModCount => OutdatedMods.Count();
    public int InstalledModCount => OkModCount + OutdatedModCount;
    public int ExtraCount => ExtraMods.Count;
}
