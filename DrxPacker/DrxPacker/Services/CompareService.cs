using System.IO;
using System.Security.Cryptography;
using DrxPacker.Helpers;
using DrxPacker.Models;
using DrxPacker.Readers;

namespace DrxPacker.Services;

public sealed class CompareService : ICompareService
{
    private readonly AppSettings _settings;
    private readonly ILogger _logger;
    private readonly IDrxIndexReader _reader;

    public CompareService(AppSettings settings, ILogger logger, IDrxIndexReader reader)
    {
        _settings = settings;
        _logger = logger;
        _reader = reader;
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
        var indexUri = DrxIndexReader.GetIndexUriFromPackUri(packUri);
        progress?.Report("Downloading required file list...");
        _logger.Log($"Downloading drx-index.json: {indexUri}");
        var index = await _reader.ReadAsync(indexUri, ct);
        _logger.Log("Downloaded drx-index.json");
        _logger.Log($"DRX index schema version: {index.SchemaVersion}");
        _logger.Log($"DRX index mod entries found: {index.Mods.Count}");
        _logger.Log($"DRX index other file count: {index.DisplayOtherFileCount}");

        await Task.Run(
            () =>
            {
                var requiredModFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                progress?.Report("Checking required mods...");
                for (var i = 0; i < index.Mods.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    if (i > 0 && i % 50 == 0)
                        progress?.Report($"Checking required mods {i} of {index.Mods.Count}...");

                    var status = CompareMod(minecraftDir, index.Mods[i]);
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
                        ct.ThrowIfCancellationRequested();

                        var fileName = Path.GetFileName(jar);
                        if (!requiredModFiles.Contains(fileName))
                            result.ExtraMods.Add(fileName);
                    }
                }

                progress?.Report("Finalizing scan results...");
                var totalFiles = result.RequiredFiles.Count + result.ExtraMods.Count;
                _logger.Log($"Parsed {result.RequiredModCount} required mods");
                _logger.Log($"Source tracks {index.DisplayOtherFileCount} other pack files");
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
            },
            ct
        );

        progress?.Report("Scan complete.");
        return result;
    }

    private PackFileStatus CompareMod(string minecraftDir, DrxIndexMod mod)
    {
        var filename = mod.FileName;
        var expectedLocalPath = Path.Combine(minecraftDir, "mods", filename);
        var actualExists = File.Exists(expectedLocalPath);
        var expectedHash = NormalizeHash(mod.Hash);
        string? actualHash = null;
        if (actualExists)
        {
            try
            {
                actualHash = ComputeHash(expectedLocalPath, mod.HashFormat);
            }
            catch (Exception ex)
            {
                _logger.Log($"WARNING: Could not hash {expectedLocalPath}: {ex.Message}");
            }
        }
        var state = GetState(actualExists, actualHash, expectedHash);

        return new PackFileStatus
        {
            Name = StringHelper.FirstNonEmpty(mod.Name, Path.GetFileNameWithoutExtension(filename), filename),
            RelativePath = StringHelper.FirstNonEmpty(mod.ManifestPath, $"mods/{filename}"),
            ExpectedLocalPath = expectedLocalPath,
            Category = "Mods",
            HashFormat = mod.HashFormat,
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
}
