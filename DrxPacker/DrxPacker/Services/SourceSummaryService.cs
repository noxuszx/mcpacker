using DrxPacker.Helpers;
using DrxPacker.Models;
using DrxPacker.Readers;

namespace DrxPacker.Services;

public sealed class SourceSummaryService : ISourceSummaryService
{
    private readonly AppSettings _settings;
    private readonly ILogger _logger;
    private readonly IDrxIndexReader _reader;

    public SourceSummaryService(AppSettings settings, ILogger logger, IDrxIndexReader reader)
    {
        _settings = settings;
        _logger = logger;
        _reader = reader;
    }

    public async Task<SourceSummary> FetchAsync(CancellationToken ct = default)
    {
        var checkedAt = DateTimeOffset.Now;

        try
        {
            var packUri = new Uri(_settings.PackUrl, UriKind.Absolute);
            var indexUri = DrxIndexReader.GetIndexUriFromPackUri(packUri);
            _logger.Log($"Downloading drx-index.json: {indexUri}");
            var index = await _reader.ReadAsync(indexUri, ct);

            return new SourceSummary
            {
                IsOnline = true,
                SourceUrl = indexUri.ToString(),
                StatusCode = 200,
                PackName = StringHelper.FirstNonEmpty(index.Pack.Name, "Pack"),
                MinecraftVersion = index.Pack.Minecraft,
                LoaderName = index.Pack.Loader.Name,
                LoaderVersion = index.Pack.Loader.Version,
                RequiredMods = index.Mods.Count,
                OtherPackFiles = index.DisplayOtherFileCount,
                LastChecked = checkedAt,
            };
        }
        catch (DrxIndexHttpException ex)
        {
            _logger.Log($"Source summary fetch failed: HTTP {ex.StatusCodeValue} - {ex.Message}");
            return new SourceSummary
            {
                IsOnline = false,
                LastChecked = checkedAt,
                SourceUrl = SafeSourceUrl(_settings.PackUrl),
                StatusCode = ex.StatusCodeValue,
                ErrorMessage = ex.Message,
            };
        }
        catch (Exception ex)
        {
            _logger.Log($"Source summary fetch failed: {ex.Message}");
            return new SourceSummary
            {
                IsOnline = false,
                LastChecked = checkedAt,
                SourceUrl = SafeSourceUrl(_settings.PackUrl),
                ErrorMessage = ex.Message,
            };
        }
    }

    private static string SafeSourceUrl(string packUrl)
    {
        try
        {
            return DrxIndexReader.GetIndexUriFromPackUri(new Uri(packUrl, UriKind.Absolute)).ToString();
        }
        catch
        {
            return packUrl;
        }
    }
}
