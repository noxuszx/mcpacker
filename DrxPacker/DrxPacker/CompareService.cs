using System.IO;
using System.Security.Cryptography;

namespace DrxPacker;

public sealed class CompareService
{
    private readonly AppSettings _settings;
    private readonly Logger _logger;
    private readonly PackwizManifestReader _reader = new();

    public CompareService(AppSettings settings, Logger logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public async Task<CompareResult> CompareAsync(
        string minecraftDir,
        IProgress<string>? progress = null,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(minecraftDir) || !Directory.Exists(minecraftDir))
            throw new DirectoryNotFoundException("Minecraft instance folder was not found.");

        var result = new CompareResult();

        progress?.Report("Preparing scan...");

        var packUri = new Uri(_settings.PackUrl, UriKind.Absolute);
        progress?.Report("Downloading pack source...");
        _logger.Log($"Downloading pack.toml: {packUri}");
        var pack = await _reader.ReadPackManifestAsync(packUri, ct);
        _logger.Log("Downloaded pack.toml");

        var indexUri = new Uri(packUri, pack.IndexFile);
        progress?.Report("Downloading required file list...");
        _logger.Log($"Downloading index.toml: {indexUri}");
        var index = await _reader.ReadIndexManifestAsync(indexUri, ct);
        _logger.Log("Downloaded index.toml");
        _logger.Log($"Index entries found: {index.Files.Count}");
        _logger.Log(
            $"Index mod entries found: {index.Files.Count(IsModEntry)}"
        );

        var requiredModFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var modEntries = index.Files.Where(IsModEntry).ToList();

        progress?.Report("Checking required mods...");
        foreach (var entry in modEntries)
        {
            if (result.RequiredFiles.Count > 0 && result.RequiredFiles.Count % 50 == 0)
                progress?.Report($"Checking required mods {result.RequiredFiles.Count} of {modEntries.Count}...");

            var status = await CompareEntryAsync(indexUri, minecraftDir, entry, ct);
            result.RequiredFiles.Add(status);

            switch (status.State)
            {
                case PackFileState.Ok:
                    result.Ok.Add(status);
                    break;
                case PackFileState.Missing:
                    result.Missing.Add(status);
                    break;
                case PackFileState.Outdated:
                    result.Outdated.Add(status);
                    break;
            }

            if (status.IsMod)
                requiredModFiles.Add(Path.GetFileName(status.ExpectedLocalPath));
        }

        progress?.Report("Finding extra local mods...");
        var localModsDir = Path.Combine(minecraftDir, "mods");
        if (Directory.Exists(localModsDir))
        {
            foreach (
                var jar in Directory.EnumerateFiles(
                    localModsDir,
                    "*.jar",
                    SearchOption.TopDirectoryOnly
                )
            )
            {
                var fileName = Path.GetFileName(jar);
                if (!requiredModFiles.Contains(fileName))
                    result.ExtraMods.Add(fileName);
            }
        }

        progress?.Report("Finalizing scan results...");
        var totalFiles = result.RequiredFiles.Count + result.ExtraMods.Count;
        var requiredMods = result.RequiredFiles.Count(r => r.IsMod);
        _logger.Log($"Parsed {requiredMods} required mods");
        _logger.Log($"Parsed {result.RequiredFiles.Count} required mod files");
        _logger.Log($"Compared {totalFiles} total files");
        _logger.Log(
            $"Missing: {result.Missing.Count}, Outdated: {result.Outdated.Count}, Extra: {result.ExtraMods.Count}"
        );

        foreach (var item in result.Missing)
            _logger.Log($"Missing file: {item.RelativePath}");

        foreach (var item in result.Outdated)
            _logger.Log(
                $"Outdated hash mismatch: {item.RelativePath} expected {item.ExpectedHash}, actual {item.ActualHash ?? "(missing)"}"
            );

        foreach (var extra in result.ExtraMods)
            _logger.Log($"Extra local mod: {extra}");

        progress?.Report("Scan complete.");
        return result;
    }

    private async Task<PackFileStatus> CompareEntryAsync(
        Uri indexUri,
        string minecraftDir,
        PackwizIndexFile entry,
        CancellationToken ct
    )
    {
        var relativePath = entry.RelativePath.Replace('/', Path.DirectorySeparatorChar);
        var isModManifest =
            IsPathInMods(relativePath)
            && relativePath.EndsWith(".pw.toml", StringComparison.OrdinalIgnoreCase);

        if (isModManifest)
            return await CompareModAsync(indexUri, minecraftDir, entry, ct);

        var isDirectModJar =
            IsPathInMods(relativePath)
            && relativePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);

        var expectedLocalPath = Path.Combine(minecraftDir, relativePath);
        var actualExists = File.Exists(expectedLocalPath);
        string? actualHash = null;
        if (actualExists)
        {
            try
            {
                actualHash = ComputeHash(expectedLocalPath, entry.HashFormat);
            }
            catch (Exception ex)
            {
                _logger.Log($"WARNING: Could not hash {entry.RelativePath}: {ex.Message}");
            }
        }
        var expectedHash = NormalizeHash(entry.Hash);
        var state = GetState(actualExists, actualHash, expectedHash);

        return new PackFileStatus
        {
            Name = isDirectModJar ? Path.GetFileName(entry.RelativePath) : entry.RelativePath,
            RelativePath = entry.RelativePath,
            ExpectedLocalPath = expectedLocalPath,
            Category = isDirectModJar ? "Mods" : GetCategory(entry.RelativePath),
            HashFormat = entry.HashFormat,
            ExpectedHash = expectedHash,
            ActualHash = actualHash,
            State = state,
            IsMod = isDirectModJar,
        };
    }





    private async Task<PackFileStatus> CompareModAsync(
        Uri indexUri,
        string minecraftDir,
        PackwizIndexFile entry,
        CancellationToken ct
    )
    {
        var modManifestUri = new Uri(indexUri, entry.RelativePath);
        var mod = await _reader.ReadModManifestAsync(modManifestUri, ct);

        var filename = string.IsNullOrWhiteSpace(mod.Filename)
            ? Path.GetFileName(entry.RelativePath)
                .Replace(".pw.toml", ".jar", StringComparison.OrdinalIgnoreCase)
            : mod.Filename;
        var expectedLocalPath = Path.Combine(minecraftDir, "mods", filename);
        var actualExists = File.Exists(expectedLocalPath);
        var hashFormat = FirstNonEmpty(mod.DownloadHashFormat, entry.HashFormat);
        var expectedHash = NormalizeHash(mod.DownloadHash);
        string? actualHash = null;
        if (actualExists)
        {
            try
            {
                actualHash = ComputeHash(expectedLocalPath, hashFormat);
            }
            catch (Exception ex)
            {
                _logger.Log($"WARNING: Could not hash {expectedLocalPath}: {ex.Message}");
            }
        }
        var state = GetState(actualExists, actualHash, expectedHash);

        return new PackFileStatus
        {
            Name = FirstNonEmpty(mod.Name, Path.GetFileNameWithoutExtension(filename), filename),
            RelativePath = entry.RelativePath,
            ExpectedLocalPath = expectedLocalPath,
            Category = "Mods",
            HashFormat = hashFormat,
            ExpectedHash = expectedHash,
            ActualHash = actualHash,
            State = state,
            IsMod = true,
        };
    }





    private static PackFileState GetState(bool exists, string? actualHash, string expectedHash)
    {
        if (!exists)
            return PackFileState.Missing;

        if (string.IsNullOrWhiteSpace(expectedHash))
            return PackFileState.Ok;

        return string.Equals(
            NormalizeHash(actualHash),
            expectedHash,
            StringComparison.OrdinalIgnoreCase
        )
            ? PackFileState.Ok
            : PackFileState.Outdated;
    }

    private static string ComputeHash(string filePath, string hashFormat)
    {
        if (string.IsNullOrWhiteSpace(hashFormat))
            return string.Empty;

        using var stream = File.OpenRead(filePath);
        using var algorithm = CreateHashAlgorithm(hashFormat);
        var bytes = algorithm.ComputeHash(stream);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static HashAlgorithm CreateHashAlgorithm(string hashFormat)
    {
        return hashFormat.Trim().ToLowerInvariant() switch
        {
            "sha512" => SHA512.Create(),
            "sha256" => SHA256.Create(),
            "sha1" => SHA1.Create(),
            "md5" => MD5.Create(),
            _ => throw new NotSupportedException($"Unsupported hash format: {hashFormat}"),
        };
    }

    private static string NormalizeHash(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Replace(" ", string.Empty).Trim().ToLowerInvariant();
    }

    private static string GetCategory(string relativePath)
    {
        var directory = Path.GetDirectoryName(relativePath);
        return string.IsNullOrWhiteSpace(directory) ? "Root" : directory.Replace('\\', '/');
    }

    private static bool IsModEntry(PackwizIndexFile entry)
    {
        var relativePath = entry.RelativePath.Replace('/', Path.DirectorySeparatorChar);
        return IsPathInMods(relativePath)
            && (
                relativePath.EndsWith(".pw.toml", StringComparison.OrdinalIgnoreCase)
                || relativePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
            );
    }

    private static bool IsPathInMods(string relativePath)
    {
        return relativePath.StartsWith(
            Path.Combine("mods", string.Empty),
            StringComparison.OrdinalIgnoreCase
        );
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
