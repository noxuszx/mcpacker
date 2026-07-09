namespace DrxPacker.Models;

public enum AppState
{
    SetupRequired,
    SourceChecking,
    SourceOnline,
    SourceOffline,
    InstanceNotScanned,
    ScanningInstance,
    ReadyToPlay,
    UpdatesNeeded,
    Error
}
