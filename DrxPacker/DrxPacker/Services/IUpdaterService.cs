namespace DrxPacker.Services;

public interface IUpdaterService
{
    string LastCommand { get; }
    int? LastExitCode { get; }
    string? DetectMinecraftDir(string selectedPath);
    Task<bool> RunUpdateAsync(CancellationToken ct = default);
    bool LaunchGame();
    string BuildDebugReport();
}
