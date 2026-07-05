using System.IO;
using System.Net.Http;
using System.Text;

namespace DrxPacker;

internal sealed class PackwizPackManifest
{
    public string IndexFile { get; init; } = string.Empty;
    public string PackName { get; init; } = string.Empty;
    public string MinecraftVersion { get; init; } = string.Empty;
    public string LoaderName { get; init; } = string.Empty;
    public string LoaderVersion { get; init; } = string.Empty;
}





internal sealed class PackwizIndexManifest
{
    public string HashFormat { get; init; } = string.Empty;
    public List<PackwizIndexFile> Files { get; } = [];
}





internal sealed class PackwizIndexFile
{
    public string RelativePath { get; init; } = string.Empty;
    public string HashFormat { get; init; } = string.Empty;
    public string Hash { get; init; } = string.Empty;
}





internal sealed class PackwizModManifest
{
    public string Name { get; init; } = string.Empty;
    public string Filename { get; init; } = string.Empty;
    public string Side { get; init; } = string.Empty;
    public string DownloadHashFormat { get; init; } = string.Empty;
    public string DownloadHash { get; init; } = string.Empty;
}






internal sealed class PackwizManifestReader
{
    private static readonly HttpClient Http = new();

    public async Task<PackwizPackManifest> ReadPackManifestAsync(
        Uri packUri,
        CancellationToken ct = default
    )
    {
        var text = await GetStringNoCacheAsync(packUri, ct);
        var values = TomlParser.Parse(text);

        var indexFile = FirstValue(values, "index.file", "index-file", "indexfile", "index");
        var packName = FirstValue(values, "name") ?? string.Empty;
        var minecraftVersion = FirstValue(values, "versions.minecraft", "minecraft") ?? string.Empty;
        var (loaderName, loaderVersion) = FirstLoaderVersion(values);

        if (string.IsNullOrWhiteSpace(indexFile))
            throw new InvalidOperationException("pack.toml is missing the index file reference.");

        return new PackwizPackManifest
        {
            IndexFile = indexFile,
            PackName = packName,
            MinecraftVersion = minecraftVersion,
            LoaderName = loaderName,
            LoaderVersion = loaderVersion,
        };
    }






    public async Task<PackwizIndexManifest> ReadIndexManifestAsync(
        Uri indexUri,
        CancellationToken ct = default
    )
    {
        var text = await GetStringNoCacheAsync(indexUri, ct);
        var blocks = TomlParser.ParseArrayOfTables(text, "files");
        var root = TomlParser.Parse(text);

        var manifest = new PackwizIndexManifest
        {
            HashFormat = FirstValue(root, "hash-format", "hashformat") ?? string.Empty,
        };

        foreach (var block in blocks)
        {
            var relativePath = FirstValue(block, "file", "path", "location") ?? string.Empty;
            var hashFormat = FirstValue(block, "hash-format", "hashformat") ?? manifest.HashFormat;
            var hash = FirstValue(block, "hash") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(relativePath))
                continue;

            manifest.Files.Add(
                new PackwizIndexFile
                {
                    RelativePath = relativePath,
                    HashFormat = hashFormat,
                    Hash = hash,
                }
            );
        }

        return manifest;
    }






    public async Task<PackwizModManifest> ReadModManifestAsync(
        Uri modUri,
        CancellationToken ct = default
    )
    {
        var text = await GetStringNoCacheAsync(modUri, ct);
        var values = TomlParser.Parse(text);

        return new PackwizModManifest
        {
            Name = FirstValue(values, "name") ?? string.Empty,
            Filename = FirstValue(values, "filename") ?? string.Empty,
            Side = FirstValue(values, "side") ?? string.Empty,
            DownloadHashFormat =
                FirstValue(values, "download.hash-format", "download.hashformat") ?? string.Empty,
            DownloadHash = FirstValue(values, "download.hash") ?? string.Empty,
        };
    }






    private static string? FirstValue(Dictionary<string, string> values, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
        }

        return null;
    }

    private static (string LoaderName, string LoaderVersion) FirstLoaderVersion(Dictionary<string, string> values)
    {
        var candidates = new[]
        {
            ("NeoForge", FirstValue(values, "versions.neoforge", "neoforge")),
            ("Forge", FirstValue(values, "versions.forge", "forge")),
            ("Fabric", FirstValue(values, "versions.fabric", "fabric")),
            ("Quilt", FirstValue(values, "versions.quilt", "quilt")),
        };

        foreach (var (name, version) in candidates)
        {
            if (!string.IsNullOrWhiteSpace(version))
                return (name, version);
        }

        return (string.Empty, string.Empty);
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
        response.EnsureSuccessStatusCode();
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






    private static class TomlParser
    {
        public static Dictionary<string, string> Parse(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var currentPrefix = string.Empty;

            foreach (var rawLine in SplitLines(text))
            {
                var line = StripComments(rawLine).Trim();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (
                    line.StartsWith("[[", StringComparison.Ordinal)
                    && line.EndsWith("]]", StringComparison.Ordinal)
                )
                {
                    currentPrefix = line[2..^2].Trim() + ".";
                    continue;
                }

                if (
                    line.StartsWith("[", StringComparison.Ordinal)
                    && line.EndsWith("]", StringComparison.Ordinal)
                )
                {
                    currentPrefix = line[1..^1].Trim() + ".";
                    continue;
                }

                var equals = line.IndexOf('=');
                if (equals <= 0)
                    continue;

                var key = currentPrefix + line[..equals].Trim();
                var value = Unquote(line[(equals + 1)..].Trim());
                values[key] = value;
            }

            return values;
        }




        public static List<Dictionary<string, string>> ParseArrayOfTables(
            string text,
            string tableName
        )
        {
            var blocks = new List<Dictionary<string, string>>();
            Dictionary<string, string>? current = null;
            var expected = $"[[{tableName}]]";

            foreach (var rawLine in SplitLines(text))
            {
                var line = StripComments(rawLine).Trim();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (line.Equals(expected, StringComparison.OrdinalIgnoreCase))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    blocks.Add(current);
                    continue;
                }

                if (current is null)
                    continue;

                if (
                    line.StartsWith("[", StringComparison.Ordinal)
                    && line.EndsWith("]", StringComparison.Ordinal)
                )
                {
                    current = null;
                    continue;
                }

                var equals = line.IndexOf('=');
                if (equals <= 0)
                    continue;

                var key = line[..equals].Trim();
                var value = Unquote(line[(equals + 1)..].Trim());
                current[key] = value;
            }

            return blocks;
        }





        private static IEnumerable<string> SplitLines(string text)
        {
            using var reader = new StringReader(text);
            string? line;
            while ((line = reader.ReadLine()) is not null)
                yield return line;
        }






        private static string StripComments(string line)
        {
            var inQuotes = false;
            var sb = new StringBuilder(line.Length);

            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (ch == '"' && (i == 0 || line[i - 1] != '\\'))
                    inQuotes = !inQuotes;

                if (ch == '#' && !inQuotes)
                    break;

                sb.Append(ch);
            }

            return sb.ToString();
        }






        private static string Unquote(string value)
        {
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                return value[1..^1].Replace("\\\"", "\"");

            return value;
        }
    }
}
