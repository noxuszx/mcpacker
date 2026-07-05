namespace DrxPacker;

public sealed class SourceSummaryService
{
    private readonly AppSettings _settings;
    private readonly Logger _logger;
    private readonly PackwizManifestReader _reader = new();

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
            var pack = await _reader.ReadPackManifestAsync(packUri, ct);
            var indexUri = new Uri(packUri, pack.IndexFile);
            var index = await _reader.ReadIndexManifestAsync(indexUri, ct);

            var requiredMods = index.Files.Count(file => IsModManifest(file.RelativePath));
            var otherPackFiles = index.Files.Count - requiredMods;

            return new SourceSummary
            {
                IsOnline = true,
                PackName = FirstNonEmpty(pack.PackName, "Pack"),
                MinecraftVersion = pack.MinecraftVersion,
                LoaderName = pack.LoaderName,
                LoaderVersion = pack.LoaderVersion,
                RequiredMods = requiredMods,
                OtherPackFiles = otherPackFiles,
                LastChecked = checkedAt,
            };
        }
        catch (Exception ex)
        {
            _logger.Log($"Source summary fetch failed: {ex.Message}");
            return new SourceSummary
            {
                IsOnline = false,
                LastChecked = checkedAt,
                ErrorMessage = ex.Message,
            };
        }
    }

    private static bool IsModManifest(string relativePath)
    {
        return relativePath.Replace('\\', '/').StartsWith("mods/", StringComparison.OrdinalIgnoreCase)
            && relativePath.EndsWith(".pw.toml", StringComparison.OrdinalIgnoreCase);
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
}
