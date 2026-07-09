using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DrxPacker;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Logger _logger;
    private readonly DiagnosticsState _diagnostics = new();
    private readonly UpdaterService _updater;
    private readonly CompareService _compare;
    private readonly SourceSummaryService _sourceSummary;
    private readonly List<ExtraModSelection> _extraModSelections = [];
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        AppState = AppState.SourceChecking;

        _settings = AppSettings.Load();
        _logger = new Logger(LogTextBox);
        _updater = new UpdaterService(_settings, _logger, _diagnostics);
        _compare = new CompareService(_settings, _logger);
        _sourceSummary = new SourceSummaryService(_settings, _logger);

        RefreshSettingsFields();

        SetCompareDashboard(new CompareResult());
        Loaded += MainWindow_Loaded;

        _logger.Log("DRX Packer v0.1.0 ready.");
    }

    private AppState AppState { get; set; }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _logger.Log("startup source check started");
        SetAppState(AppState.SourceChecking);
        SetStatus("Checking pack source...");

        var validation = ValidateLocalSetup();
        UpdateLocalSetupState(validation);

        _logger.Log($"source URL: {_settings.PackUrl}");

        var source = await _sourceSummary.FetchAsync();
        RecordSourceDiagnostics(source);
        SetSourceSummary(source);

        _logger.Log(source.IsOnline ? "source check success" : "source check failure");
        _logger.Log($"source mod count: {source.RequiredMods}");

        if (!validation.IsValid)
        {
            SetAppState(AppState.SetupRequired);
            SetStatus("Setup required");
        }
        else if (source.IsOnline)
        {
            SetAppState(AppState.InstanceNotScanned);
            SetStatus("Scan needed");
        }
        else
        {
            SetAppState(AppState.SourceOffline);
            SetStatus("Source offline");
        }

        await Task.CompletedTask;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BrowseMinecraft_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "Select your Minecraft instance folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        if (!string.IsNullOrEmpty(_settings.MinecraftDir) && Directory.Exists(_settings.MinecraftDir))
            dlg.InitialDirectory = _settings.MinecraftDir;
        else if (Directory.Exists(appData))
            dlg.InitialDirectory = appData;

        if (dlg.ShowDialog() != Forms.DialogResult.OK) return;

        var resolved = _updater.DetectMinecraftDir(dlg.SelectedPath);
        if (resolved is not null)
        {
            _settings.MinecraftDir = resolved;
            RefreshSettingsFields();
            SaveSettings();
            RefreshLocalSetupState();
            _logger.Log($"Minecraft directory set: {resolved}");
            return;
        }

        RequirementWarningText.Text = "! Minecraft instance was not found in the selected folder. Pick the folder named minecraft or .minecraft.";
        SetAppState(AppState.SetupRequired);
        SetStatus("Minecraft folder not detected");
        _logger.Log($"Selected folder was not a Minecraft instance: {dlg.SelectedPath}");
    }

    private void BrowseLauncher_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select launcher executable",
            Filter = "Launchers (*.exe;*.lnk)|*.exe;*.lnk|Executables (*.exe)|*.exe|Shortcuts (*.lnk)|*.lnk|All files (*.*)|*.*"
        };

        var startMenuPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft",
            "Windows",
            "Start Menu",
            "Programs");

        if (!string.IsNullOrEmpty(_settings.LauncherPath))
            dlg.InitialDirectory = Path.GetDirectoryName(_settings.LauncherPath);
        else if (Directory.Exists(startMenuPrograms))
            dlg.InitialDirectory = startMenuPrograms;

        if (dlg.ShowDialog() != true) return;

        _settings.LauncherPath = dlg.FileName;
        RefreshSettingsFields();
        SaveSettings();
        RefreshLocalSetupState();
        _logger.Log($"Launcher set: {dlg.FileName}");
    }

    private async void UpdateOnly_Click(object sender, RoutedEventArgs e)
    {
        await RunUpdateAsync(false);
    }

    private async void UpdateAndPlay_Click(object sender, RoutedEventArgs e)
    {
        await RunUpdateAsync(true);
    }

    private async void CompareMods_Click(object sender, RoutedEventArgs e)
    {
        await RunCompareAsync();
    }

    private async void CheckSource_Click(object sender, RoutedEventArgs e)
    {
        await RunSourceCheckAsync();
    }

    private void DisableSelectedExtraMods_Click(object sender, RoutedEventArgs e)
    {
        DisableSelectedExtraMods();
    }

    private void ExportDebug_Click(object sender, RoutedEventArgs e)
    {
        var fileName = $"DRX-Packer-debug-{DateTime.Now:yyyyMMdd-HHmmss}.txt";

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save Debug Report",
            FileName = fileName,
            Filter = "Text files (*.txt)|*.txt",
            DefaultExt = "txt"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            var report = _updater.BuildDebugReport();
            File.WriteAllText(dlg.FileName, report);
            _logger.Log($"Debug report saved to: {dlg.FileName}");
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR saving debug report: {ex.Message}");
        }
    }

    private async Task RunUpdateAsync(bool launchAfter)
    {
        SetBusy(true);
        SetBusyPanel(true, "Updating pack files...");
        SetStatus("Updating...");

        try
        {
            if (launchAfter && !ValidateLocalSetup().CanUpdateAndPlay)
            {
                _logger.Log("ERROR: Launcher path is not set or invalid.");
                SetStatus("Launcher missing - go to Settings or use Update Only.");
                return;
            }

            var success = await _updater.RunUpdateAsync();

            if (success)
            {
                ResetScanDisplayAfterUpdate();
                SetAppState(AppState.InstanceNotScanned);
                SetStatus("Update complete. Scan Mods to verify.");

                if (launchAfter)
                {
                    SetBusyPanel(true, "Opening launcher...");
                    SetStatus("Launching game...");
                    if (_updater.LaunchGame())
                    {
                        SetStatus("Game launched.");
                    }
                    else
                    {
                        SetStatus("Launch failed - see log.");
                    }
                }
            }
            else
            {
                SetStatus("Update failed - see log.");
            }
        }
        finally
        {
            SetBusyPanel(false);
            SetBusy(false);
        }
    }

    private async Task RunCompareAsync()
    {
        SetBusy(true);
        SetBusyPanel(true, "Checking source of truth and local files...");
        SetStatus("Checking files...");
        SetAppState(AppState.ScanningInstance);

        try
        {
            var minecraftDir = _settings.MinecraftDir;
            var progress = new Progress<string>(message =>
            {
                SetBusyPanel(true, message);
                _logger.Log($"Scan progress: {message}");
            });
            var result = await Task.Run(() => _compare.CompareAsync(minecraftDir, progress));
            RecordScanSuccess(result);
            SetCompareDashboard(result);

            if (result.MissingModCount > 0 || result.OutdatedModCount > 0)
            {
                SetAppState(AppState.UpdatesNeeded);
                SetStatus("Updates needed before playing");
            }
            else
            {
                SetAppState(AppState.ReadyToPlay);
                SetStatus("Playable");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR compare failed: {ex.Message}");
            RecordScanFailure(ex);
            SetCompareDashboard(new CompareResult());
            SetAppState(AppState.Error);
            SetStatus("Compare failed. Send debug report to server owner.");
        }
        finally
        {
            SetBusyPanel(false);
            SetBusy(false);
        }
    }

    private async Task RunSourceCheckAsync()
    {
        SetBusy(true);
        SetBusyPanel(true, "Checking pack source...");
        SetAppState(AppState.SourceChecking);
        SetStatus("Checking pack source...");

        try
        {
            _logger.Log("manual source check started");
            _logger.Log($"source URL: {_settings.PackUrl}");

            var source = await _sourceSummary.FetchAsync();
            RecordSourceDiagnostics(source);
            SetSourceSummary(source);

            _logger.Log(source.IsOnline ? "source check success" : "source check failure");
            _logger.Log($"source mod count: {source.RequiredMods}");

            var validation = ValidateLocalSetup();
            UpdateLocalSetupState(validation);

            if (!source.IsOnline)
            {
                SetAppState(AppState.SourceOffline);
                SetStatus("Source offline");
            }
            else if (!validation.IsValid)
            {
                SetAppState(AppState.SetupRequired);
                SetStatus("Source online. Setup required.");
            }
            else
            {
                SetAppState(AppState.InstanceNotScanned);
                SetStatus($"Source online. {source.RequiredMods} required mods.");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR source check failed: {ex.Message}");
            SetAppState(AppState.Error);
            SetStatus("Source check failed. Send debug report to server owner.");
        }
        finally
        {
            SetBusyPanel(false);
            SetBusy(false);
        }
    }

    private void SetStatus(string text)
    {
        TopBannerText.Text = text;
    }

    private void SetAppState(AppState state)
    {
        AppState = state;
        TopBannerText.Text = state switch
        {
            AppState.SetupRequired => "Setup required",
            AppState.SourceChecking => "Checking pack source...",
            AppState.SourceOnline => "Pack source online. Scan needed.",
            AppState.SourceOffline => "Pack source offline.",
            AppState.InstanceNotScanned => "Instance not scanned. Click Scan Mods.",
            AppState.ScanningInstance => "Scanning instance...",
            AppState.ReadyToPlay => "Playable",
            AppState.UpdatesNeeded => "Updates needed before playing.",
            AppState.PackFilesNeedUpdate => "Pack files need updating.",
            AppState.Error => "Error",
            _ => "Can I play?"
        };
        TopBannerIconText.Text = state switch
        {
            AppState.ReadyToPlay => "✓",
            AppState.SourceOnline => "●",
            AppState.InstanceNotScanned => "⚠",
            AppState.ScanningInstance => "•",
            AppState.SetupRequired => "⚠",
            AppState.UpdatesNeeded => "⚠",
            AppState.PackFilesNeedUpdate => "⚠",
            AppState.SourceOffline => "✕",
            AppState.Error => "✕",
            _ => "•"
        };
        TopBannerIconText.Foreground = state switch
        {
            AppState.ReadyToPlay => System.Windows.Media.Brushes.LightGreen,
            AppState.SourceOnline => System.Windows.Media.Brushes.LightGreen,
            AppState.InstanceNotScanned => System.Windows.Media.Brushes.IndianRed,
            AppState.ScanningInstance => System.Windows.Media.Brushes.LightSkyBlue,
            AppState.SetupRequired => System.Windows.Media.Brushes.IndianRed,
            AppState.UpdatesNeeded => System.Windows.Media.Brushes.IndianRed,
            AppState.PackFilesNeedUpdate => System.Windows.Media.Brushes.Goldenrod,
            AppState.SourceOffline => System.Windows.Media.Brushes.IndianRed,
            AppState.Error => System.Windows.Media.Brushes.IndianRed,
            _ => System.Windows.Media.Brushes.Gray
        };
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        var validation = ValidateLocalSetup();

        CheckSourceButton.IsEnabled = !busy && !string.IsNullOrWhiteSpace(_settings.PackUrl);
        CompareModsButton.IsEnabled = !busy && validation.IsValid;
        UpdateOnlyButton.IsEnabled = !busy && validation.IsValid;
        UpdateAndPlayButton.IsEnabled = !busy && validation.IsValid && validation.CanUpdateAndPlay;
        DisableSelectedExtraModsButton.IsEnabled = !busy && _extraModSelections.Any(mod => mod.IsSelected);
        MinecraftBrowseButton.IsEnabled = !busy;
        LauncherBrowseButton.IsEnabled = !busy;
    }

    private void SetSourceSummary(SourceSummary summary)
    {
        if (!summary.IsOnline)
            SetAppState(AppState.SourceOffline);
        else if (AppState != AppState.SetupRequired && AppState != AppState.ScanningInstance)
            SetAppState(AppState.SourceOnline);

        var packName = FirstOrFallback(summary.PackName, "DRX Reforged");
        PackSourceLineText.Text = $"{packName} Source:";
        PackSourceIconText.Text = summary.IsOnline ? "●" : "✕";
        PackSourceStatusText.Text = summary.IsOnline ? "Online" : "Offline";
        PackSourceIconText.Foreground = summary.IsOnline
            ? System.Windows.Media.Brushes.LightGreen
            : System.Windows.Media.Brushes.IndianRed;
        PackSourceStatusText.Foreground = summary.IsOnline
            ? System.Windows.Media.Brushes.LightGreen
            : System.Windows.Media.Brushes.IndianRed;
        MinecraftVersionText.Text = $"Minecraft: {FirstOrFallback(summary.MinecraftVersion, "Not checked")}";
        LoaderVersionText.Text = $"Loader: {FirstOrFallback(summary.LoaderDisplay, "Not checked")}";
        RequiredCountText.Text = summary.RequiredMods.ToString();
        OtherFilesSummaryText.Text = summary.IsOnline
            ? $"{summary.OtherPackFiles} other pack files are tracked. Scan Mods to check this instance."
            : "Pack file summary is unavailable while the source is offline.";
        LastCheckedText.Text = summary.LastChecked == DateTimeOffset.MinValue
            ? "Last checked: Not checked"
            : $"Last checked: {summary.LastChecked:t}";
    }

    private void RecordSourceDiagnostics(SourceSummary summary)
    {
        _diagnostics.LastSourceCheckAt = summary.LastChecked;
        _diagnostics.LastSourceOnline = summary.IsOnline;
        _diagnostics.LastSourceUrl = summary.SourceUrl;
        _diagnostics.LastSourceStatusCode = summary.StatusCode;
        _diagnostics.LastSourceError = summary.ErrorMessage ?? string.Empty;
        _diagnostics.LastSourceModCount = summary.IsOnline ? summary.RequiredMods : null;
        _diagnostics.LastSourceOtherFileCount = summary.IsOnline ? summary.OtherPackFiles : null;
        _diagnostics.LastSourcePackName = summary.PackName;
        _diagnostics.LastSourceMinecraftVersion = summary.MinecraftVersion;
        _diagnostics.LastSourceLoader = summary.LoaderDisplay;

        if (summary.IsOnline)
            _logger.Log($"source diagnostic: online; mods={summary.RequiredMods}; otherFiles={summary.OtherPackFiles}; url={summary.SourceUrl}");
        else
            _logger.Log($"source diagnostic: offline; http={summary.StatusCode?.ToString() ?? "(none)"}; error={summary.ErrorMessage ?? "(none)"}; url={summary.SourceUrl}");
    }

    private void RecordScanSuccess(CompareResult result)
    {
        _diagnostics.LastScanAt = DateTimeOffset.Now;
        _diagnostics.LastScanSucceeded = true;
        _diagnostics.LastScanError = string.Empty;
        _diagnostics.LastScanHttpStatusCode = null;
        _diagnostics.LastRequiredMods = result.RequiredModCount;
        _diagnostics.LastInstalledMods = result.InstalledModCount;
        _diagnostics.LastMissingMods = result.MissingModCount;
        _diagnostics.LastOutdatedMods = result.OutdatedModCount;
        _diagnostics.LastExtraMods = result.ExtraCount;
    }

    private void RecordScanFailure(Exception ex)
    {
        _diagnostics.LastScanAt = DateTimeOffset.Now;
        _diagnostics.LastScanSucceeded = false;
        _diagnostics.LastScanError = ex.Message;
        _diagnostics.LastScanHttpStatusCode = ex is System.Net.Http.HttpRequestException { StatusCode: not null } httpEx
            ? (int)httpEx.StatusCode.Value
            : null;
        _diagnostics.LastRequiredMods = null;
        _diagnostics.LastInstalledMods = null;
        _diagnostics.LastMissingMods = null;
        _diagnostics.LastOutdatedMods = null;
        _diagnostics.LastExtraMods = null;
    }

    private SetupValidationResult ValidateLocalSetup()
    {
        var minecraftSet = !string.IsNullOrWhiteSpace(_settings.MinecraftDir);
        var minecraftExists = minecraftSet && Directory.Exists(_settings.MinecraftDir);
        var minecraftLooksRight = minecraftExists && LooksLikeMinecraftDir(_settings.MinecraftDir);

        var launcherSet = !string.IsNullOrWhiteSpace(_settings.LauncherPath);
        var launcherExists = launcherSet && File.Exists(_settings.LauncherPath);

        var packUrlSet = !string.IsNullOrWhiteSpace(_settings.PackUrl);

        return new SetupValidationResult
        {
            MinecraftFolderState = !minecraftSet ? "Missing" : !minecraftExists ? "Invalid" : !minecraftLooksRight ? "Invalid" : "Set",
            LauncherState = !launcherSet ? "Missing" : !launcherExists ? "Invalid" : "Set",
            PackUrlState = packUrlSet ? "Set" : "Missing",
            IsValid = minecraftSet && minecraftExists && minecraftLooksRight && packUrlSet,
            CanUpdateAndPlay = launcherSet && launcherExists,
        };
    }

    private void UpdateLocalSetupState(SetupValidationResult result)
    {
        RequirementWarningText.Text = BuildRequirementWarning(result);
        CompareModsButton.IsEnabled = !_isBusy && result.IsValid;
        UpdateOnlyButton.IsEnabled = !_isBusy && result.IsValid;
        UpdateAndPlayButton.IsEnabled = !_isBusy && result.IsValid && result.CanUpdateAndPlay;
    }

    private void RefreshLocalSetupState()
    {
        var validation = ValidateLocalSetup();
        UpdateLocalSetupState(validation);

        if (!validation.IsValid)
        {
            SetAppState(AppState.SetupRequired);
            SetStatus("Setup required");
        }
        else if (AppState == AppState.SetupRequired || AppState == AppState.Error)
        {
            SetAppState(AppState.InstanceNotScanned);
            SetStatus("Scan needed");
        }
    }

    private void RefreshSettingsFields()
    {
        MinecraftDirTextBox.Text = _settings.MinecraftDir;
        LauncherPathTextBox.Text = _settings.LauncherPath;
        PackUrlTextBox.Text = _settings.PackUrl;
    }

    private static string BuildRequirementWarning(SetupValidationResult result)
    {
        if (result.MinecraftFolderState == "Missing")
            return "! Minecraft instance not found. Go to Settings and select your Minecraft folder.";

        if (result.MinecraftFolderState == "Invalid")
            return "! Minecraft instance is invalid. Go to Settings and select the folder named minecraft or .minecraft.";

        if (result.PackUrlState == "Missing")
            return "! Pack URL is missing.";

        return string.Empty;
    }

    private static bool LooksLikeMinecraftDir(string path)
    {
        var folderName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        return string.Equals(folderName, "minecraft", StringComparison.OrdinalIgnoreCase)
            || string.Equals(folderName, ".minecraft", StringComparison.OrdinalIgnoreCase)
            || Directory.Exists(Path.Combine(path, "mods"))
            || Directory.Exists(Path.Combine(path, "config"))
            || Directory.Exists(Path.Combine(path, "versions"))
            || File.Exists(Path.Combine(path, "launcher_profiles.json"));
    }

    private static string FirstOrFallback(string value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private void SetBusyPanel(bool visible, string? message = null)
    {
        if (!string.IsNullOrWhiteSpace(message))
            BusyTitleText.Text = message;

        BusyPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetCompareDashboard(CompareResult result)
    {
        RequiredCountText.Text = result.RequiredModCount.ToString();
        InstalledCountText.Text = result.InstalledModCount.ToString();
        MissingCountText.Text = result.MissingModCount.ToString();
        OutdatedCountText.Text = result.OutdatedModCount.ToString();
        ExtraCountText.Text = result.ExtraCount.ToString();

        PopulateIssueItems(MissingItemsListBox, result.MissingMods.Select(item => item.Name), System.Windows.Media.Brushes.IndianRed);
        PopulateIssueItems(OutdatedItemsListBox, result.OutdatedMods.Select(item => item.Name), System.Windows.Media.Brushes.Goldenrod);
        PopulateExtraModItems(result.ExtraMods);
        OtherFilesSummaryText.Text = BuildOtherFilesSummary(result);
    }

    private void ResetScanDisplayAfterUpdate()
    {
        InstalledCountText.Text = "-";
        MissingCountText.Text = "-";
        OutdatedCountText.Text = "-";
        ExtraCountText.Text = "-";

        PopulateIssueItems(MissingItemsListBox, [], System.Windows.Media.Brushes.IndianRed);
        PopulateIssueItems(OutdatedItemsListBox, [], System.Windows.Media.Brushes.Goldenrod);
        PopulateExtraModItems([]);
        OtherFilesSummaryText.Text = "Update finished. Scan Mods again to verify this instance.";
    }

    private void PopulateExtraModItems(IEnumerable<string> extraMods)
    {
        ExtraItemsListBox.ItemsSource = null;
        _extraModSelections.Clear();
        _extraModSelections.AddRange(
            extraMods
                .Where(fileName => !string.IsNullOrWhiteSpace(fileName))
                .Select(fileName => new ExtraModSelection { FileName = fileName, IsSelected = true })
        );

        if (_extraModSelections.Count == 0)
        {
            ExtraItemsListBox.Visibility = Visibility.Collapsed;
            ExtraModsEmptyText.Visibility = Visibility.Visible;
            DisableSelectedExtraModsButton.IsEnabled = false;
            return;
        }

        ExtraModsEmptyText.Visibility = Visibility.Collapsed;
        ExtraItemsListBox.Visibility = Visibility.Visible;
        ExtraItemsListBox.ItemsSource = _extraModSelections;
        DisableSelectedExtraModsButton.IsEnabled = !_isBusy;
    }

    private void DisableSelectedExtraMods()
    {
        var selected = _extraModSelections.Where(mod => mod.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus("No extra mods selected.");
            return;
        }

        var modsDir = Path.Combine(_settings.MinecraftDir, "mods");
        var disabledModsDir = Path.Combine(_settings.MinecraftDir, "disabledmods");

        try
        {
            Directory.CreateDirectory(disabledModsDir);
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR: Could not create disabledmods folder: {ex.Message}");
            SetStatus("Could not disable extra mods - see log.");
            return;
        }

        var moved = 0;
        foreach (var mod in selected)
        {
            var sourcePath = Path.Combine(modsDir, mod.FileName);
            if (!File.Exists(sourcePath))
            {
                _logger.Log($"WARNING: Extra mod no longer exists: {sourcePath}");
                continue;
            }

            try
            {
                var destinationPath = GetUniqueDestinationPath(disabledModsDir, mod.FileName);
                File.Move(sourcePath, destinationPath);
                _logger.Log($"Disabled extra mod: {mod.FileName}");
                moved++;
            }
            catch (Exception ex)
            {
                _logger.Log($"ERROR disabling {mod.FileName}: {ex.Message}");
            }
        }

        if (moved == 0)
        {
            SetStatus("No extra mods were disabled - see log.");
            return;
        }

        foreach (var mod in selected)
            _extraModSelections.Remove(mod);

        var remainingExtraMods = _extraModSelections.Select(mod => mod.FileName).ToList();
        ExtraCountText.Text = remainingExtraMods.Count.ToString();
        PopulateExtraModItems(remainingExtraMods);
        SetStatus($"Disabled {moved} extra mod{(moved == 1 ? string.Empty : "s")}. Scan Mods to refresh.");
    }

    private static string GetUniqueDestinationPath(string directory, string fileName)
    {
        var destinationPath = Path.Combine(directory, fileName);
        if (!File.Exists(destinationPath))
            return destinationPath;

        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        var suffix = 1;

        do
        {
            destinationPath = Path.Combine(directory, $"{name} ({suffix}){extension}");
            suffix++;
        }
        while (File.Exists(destinationPath));

        return destinationPath;
    }

    private static string BuildOtherFilesSummary(CompareResult result)
    {
        return "Config, script, datapack, and resource metadata checks are skipped for faster scans. Packwiz will still update them when you run Update.";
    }

    private static void PopulateIssueItems(System.Windows.Controls.ItemsControl listBox, IEnumerable<string> items, System.Windows.Media.Brush brush)
    {
        listBox.Items.Clear();
        var itemList = items.Where(item => !string.IsNullOrWhiteSpace(item)).ToList();

        if (itemList.Count == 0)
        {
            listBox.Items.Add(new System.Windows.Controls.TextBlock
            {
                Text = "Nothing to show.",
                Foreground = System.Windows.Media.Brushes.Gray,
                Margin = new Thickness(0, 2, 0, 0)
            });
            return;
        }

        foreach (var item in itemList)
        {
            listBox.Items.Add(new System.Windows.Controls.TextBlock
            {
                Text = item,
                TextWrapping = TextWrapping.Wrap,
                Foreground = brush,
                Margin = new Thickness(0, 2, 0, 2)
            });
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save();
            _logger.Log("Settings saved.");
        }
        catch (Exception ex)
        {
            _logger.Log($"WARNING: Could not save settings — {ex.Message}");
        }
    }

    private sealed class SetupValidationResult
    {
        public string MinecraftFolderState { get; init; } = string.Empty;
        public string LauncherState { get; init; } = string.Empty;
        public string PackUrlState { get; init; } = string.Empty;
        public bool IsValid { get; init; }
        public bool CanUpdateAndPlay { get; init; }
    }

    public sealed class ExtraModSelection
    {
        public string FileName { get; init; } = string.Empty;
        public bool IsSelected { get; set; }
    }

}
