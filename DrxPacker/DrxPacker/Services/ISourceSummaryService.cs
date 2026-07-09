using DrxPacker.Models;

namespace DrxPacker.Services;

public interface ISourceSummaryService
{
    Task<SourceSummary> FetchAsync(CancellationToken ct = default);
}
