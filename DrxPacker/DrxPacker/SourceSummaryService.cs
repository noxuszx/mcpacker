namespace DrxPacker;

public sealed class SourceSummaryService
{
    private readonly AppSettings _settings;
    private readonly Logger _logger;
    private readonly DrxIndexReader _reader = new();

    public SourceSummaryService(AppSettings settings, Logger logger)
    {
        _settings = settings;
        _logger = logger;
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
                PackName = FirstNonEmpty(index.Pack.Name, "Pack"),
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

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        return string.Empty;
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
