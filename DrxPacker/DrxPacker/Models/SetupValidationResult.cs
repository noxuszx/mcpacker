namespace DrxPacker.Models;

public sealed class SetupValidationResult
{
    public string MinecraftFolderState { get; init; } = string.Empty;
    public bool IsValid { get; init; }
    public bool CanUpdateAndPlay { get; init; }
}
