namespace DrxPacker.Models;

public enum AppState
{
    SetupRequired,
    SourceChecking,
    SourceOffline,
    InstanceNotScanned,
    ScanningInstance,
    ReadyToPlay,
    UpdatesNeeded,
    Error
}
