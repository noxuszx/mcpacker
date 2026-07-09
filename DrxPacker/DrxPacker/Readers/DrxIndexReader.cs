using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DrxPacker.Readers;

public sealed class DrxIndex
{
    public int SchemaVersion { get; init; }
    public DateTimeOffset? GeneratedAt { get; init; }
    public DrxIndexPack Pack { get; init; } = new();
    public List<DrxIndexMod> Mods { get; init; } = [];
    public List<DrxIndexOtherFile> OtherFiles { get; init; } = [];
    public int? OtherFileCount { get; init; }

    public int DisplayOtherFileCount => OtherFileCount ?? OtherFiles.Count;
}

public sealed class DrxIndexPack
{
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Minecraft { get; init; } = string.Empty;
    public DrxIndexLoader Loader { get; init; } = new();
}

public sealed class DrxIndexLoader
{
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
}

public sealed class DrxIndexMod
{
    public string Name { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string ManifestPath { get; init; } = string.Empty;
    public string Side { get; init; } = string.Empty;
    public string HashFormat { get; init; } = string.Empty;
    public string Hash { get; init; } = string.Empty;
}

public sealed class DrxIndexOtherFile
{
    public string Path { get; init; } = string.Empty;
    public string HashFormat { get; init; } = string.Empty;
    public string Hash { get; init; } = string.Empty;
}

public sealed class DrxIndexReader : IDrxIndexReader
{
    private static readonly HttpClient Http = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public async Task<DrxIndex> ReadAsync(Uri indexUri, CancellationToken ct = default)
    {
        var text = await GetStringNoCacheAsync(indexUri, ct);
        var index = JsonSerializer.Deserialize<DrxIndex>(text, JsonOptions)
            ?? throw new InvalidOperationException("drx-index.json was empty or invalid.");

        if (index.SchemaVersion <= 0)
            throw new InvalidOperationException("drx-index.json is missing schemaVersion.");

        Validate(index);
        return index;
    }

    public static Uri GetIndexUriFromPackUri(Uri packUri)
    {
        var builder = new UriBuilder(packUri);
        var path = builder.Path;
        var lastSlash = path.LastIndexOf('/');
        builder.Path = lastSlash < 0
            ? "drx-index.json"
            : path[..(lastSlash + 1)] + "drx-index.json";
        builder.Query = string.Empty;
        builder.Fragment = string.Empty;
        return builder.Uri;
    }

    private static void Validate(DrxIndex index)
    {
        for (var i = 0; i < index.Mods.Count; i++)
        {
            var mod = index.Mods[i];
            var label = string.IsNullOrWhiteSpace(mod.ManifestPath)
                ? $"mod entry #{i + 1}"
                : mod.ManifestPath;

            if (string.IsNullOrWhiteSpace(mod.FileName))
                throw new InvalidOperationException($"drx-index.json {label} is missing fileName.");

            if (string.IsNullOrWhiteSpace(mod.HashFormat))
                throw new InvalidOperationException($"drx-index.json {label} is missing hashFormat.");

            if (string.IsNullOrWhiteSpace(mod.Hash))
                throw new InvalidOperationException($"drx-index.json {label} is missing hash.");
        }
    }

    private static async Task<string> GetStringNoCacheAsync(Uri uri, CancellationToken ct)
    {
        var cacheBustedUri = AddCacheBuster(uri);
        using var request = new HttpRequestMessage(HttpMethod.Get, cacheBustedUri);
        request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue
        {
            NoCache = true,
            NoStore = true,
            MaxAge = TimeSpan.Zero,
        };
        request.Headers.Pragma.ParseAdd("no-cache");

        using var response = await Http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new DrxIndexHttpException(
                response.StatusCode,
                $"Source request failed with HTTP {(int)response.StatusCode} {response.ReasonPhrase}."
            );
        }

        return await response.Content.ReadAsStringAsync(ct);
    }

    private static Uri AddCacheBuster(Uri uri)
    {
        var builder = new UriBuilder(uri);
        var separator = string.IsNullOrWhiteSpace(builder.Query) ? string.Empty : "&";
        var query = builder.Query;
        if (query.StartsWith("?"))
            query = query[1..];

        builder.Query = $"{query}{separator}_drx={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        return builder.Uri;
    }
}

public sealed class DrxIndexHttpException : HttpRequestException
{
    public DrxIndexHttpException(System.Net.HttpStatusCode statusCode, string message)
        : base(message, null, statusCode)
    {
        StatusCodeValue = (int)statusCode;
    }

    public int StatusCodeValue { get; }
}
