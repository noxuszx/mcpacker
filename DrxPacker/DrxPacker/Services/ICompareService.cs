using DrxPacker.Models;

namespace DrxPacker.Services;

public interface ICompareService
{
    Task<CompareResult> CompareAsync(string minecraftDir, IProgress<string>? progress = null, CancellationToken ct = default);
}
