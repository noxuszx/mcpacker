namespace DrxPacker.Models;

public sealed class SetupValidationResult
{
    public string MinecraftFolderState { get; init; } = string.Empty;
    public string LauncherState { get; init; } = string.Empty;
    public string PackUrlState { get; init; } = string.Empty;
    public bool IsValid { get; init; }
    public bool CanUpdateAndPlay { get; init; }
}
