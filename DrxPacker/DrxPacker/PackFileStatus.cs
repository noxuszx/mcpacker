namespace DrxPacker;

public enum PackFileState
{
    Ok,
    Missing,
    Outdated,
}

public sealed class PackFileStatus
{
    public string Name { get; init; } = string.Empty;
    public string RelativePath { get; init; } = string.Empty;
    public string ExpectedLocalPath { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string HashFormat { get; init; } = string.Empty;
    public string ExpectedHash { get; init; } = string.Empty;
    public string? ActualHash { get; init; }
    public PackFileState State { get; init; }
    public bool IsMod { get; init; }
}
