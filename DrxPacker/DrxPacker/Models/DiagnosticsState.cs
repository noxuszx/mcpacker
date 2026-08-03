namespace DrxPacker.Models;

public sealed class DiagnosticsState
{
    public DateTimeOffset? LastSourceCheckAt { get; set; }
    public bool? LastSourceOnline { get; set; }
    public string LastSourceUrl { get; set; } = string.Empty;
    public int? LastSourceStatusCode { get; set; }
    public string LastSourceError { get; set; } = string.Empty;
    public int? LastSourceModCount { get; set; }
    public int? LastSourceOtherFileCount { get; set; }
    public string LastSourcePackName { get; set; } = string.Empty;
    public string LastSourceMinecraftVersion { get; set; } = string.Empty;
    public string LastSourceLoader { get; set; } = string.Empty;


    public DateTimeOffset? LastScanAt { get; set; }
    public bool? LastScanSucceeded { get; set; }
    public string LastScanError { get; set; } = string.Empty;
    public int? LastScanHttpStatusCode { get; set; }
    public int? LastRequiredMods { get; set; }
    public int? LastInstalledMods { get; set; }
    public int? LastMissingMods { get; set; }
    public int? LastOutdatedMods { get; set; }
    public int? LastExtraMods { get; set; }


    public DateTimeOffset? LastUpdateAt { get; set; }
    public bool? LastUpdateSucceeded { get; set; }
}
