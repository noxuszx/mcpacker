namespace DrxPacker.Models;

public enum ModRowStatus
{
    Missing,
    Outdated,
    Extra,
    Installed,
}

public sealed class ModRow
{
    public string Name { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public ModRowStatus Status { get; init; }

    /// <summary>Only meaningful for extra mods: whether "Disable selected" includes this one.</summary>
    public bool IsSelected { get; set; }

    public string StatusLabel => Status.ToString();
}
