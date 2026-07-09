namespace DrxPacker.Models;

public sealed class SourceSummary
{
    public bool IsOnline { get; init; }
    public string PackName { get; init; } = string.Empty;
    public string MinecraftVersion { get; init; } = string.Empty;
    public string LoaderName { get; init; } = string.Empty;
    public string LoaderVersion { get; init; } = string.Empty;
    public int RequiredMods { get; init; }
    public int OtherPackFiles { get; init; }
    public DateTimeOffset LastChecked { get; init; }
    public string? ErrorMessage { get; init; }
    public string SourceUrl { get; init; } = string.Empty;
    public int? StatusCode { get; init; }

    public string LoaderDisplay =>
        string.IsNullOrWhiteSpace(LoaderName) && string.IsNullOrWhiteSpace(LoaderVersion)
            ? string.Empty
            : string.Join(" ", new[] { LoaderName, LoaderVersion }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
