namespace DrxPacker.Models;

public sealed class DiagnosticsState
{
    public SourceSummary? LastSource { get; set; }

    public DateTimeOffset? LastScanAt { get; set; }
    public bool? LastScanSucceeded { get; set; }
    public string LastScanError { get; set; } = string.Empty;
    public int? LastScanHttpStatusCode { get; set; }
    public CompareResult? LastScan { get; set; }

    public DateTimeOffset? LastUpdateAt { get; set; }
    public bool? LastUpdateSucceeded { get; set; }
}
