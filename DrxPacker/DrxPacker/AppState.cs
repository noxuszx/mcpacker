namespace DrxPacker;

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
    PackFilesNeedUpdate,
    Error
}
