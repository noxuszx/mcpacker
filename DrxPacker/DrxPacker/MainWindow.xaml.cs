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
    private readonly UpdaterService _updater;
    private readonly CompareService _compare;
    private readonly SourceSummaryService _sourceSummary;
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        AppState = AppState.SourceChecking;

        _settings = AppSettings.Load();
        _logger = new Logger(LogTextBox);
        _updater = new UpdaterService(_settings, _logger);
        _compare = new CompareService(_settings, _logger);
        _sourceSummary = new SourceSummaryService(_settings, _logger);

        MinecraftDirTextBox.Text = _settings.MinecraftDir;
        LauncherPathTextBox.Text = _settings.LauncherPath;
        PackUrlTextBox.Text = _settings.PackUrl;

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
            MinecraftDirTextBox.Text = resolved;
            _settings.MinecraftDir = resolved;
            SaveSettings();
            RefreshLocalSetupState();
        }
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

        LauncherPathTextBox.Text = dlg.FileName;
        _settings.LauncherPath = dlg.FileName;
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
                SetStatus("Update complete.");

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
            var result = await Task.Run(() => _compare.CompareAsync(minecraftDir));
            SetCompareDashboard(result);

            if (result.MissingModCount > 0 || result.OutdatedModCount > 0)
            {
                SetAppState(AppState.UpdatesNeeded);
                SetStatus("Updates needed before playing");
            }
            else if (result.ChangedOtherFileCount > 0)
            {
                SetAppState(AppState.PackFilesNeedUpdate);
                SetStatus("Pack files need updating");
            }
            else
            {
                SetAppState(AppState.ReadyToPlay);
                SetStatus("Ready to play");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR compare failed: {ex.Message}");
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
            AppState.ReadyToPlay => "Ready to play.",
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

        CompareModsButton.IsEnabled = !busy && validation.IsValid;
        UpdateOnlyButton.IsEnabled = !busy && validation.IsValid;
        UpdateAndPlayButton.IsEnabled = !busy && validation.IsValid && validation.CanUpdateAndPlay;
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

    private static string BuildRequirementWarning(SetupValidationResult result)
    {
        if (result.MinecraftFolderState == "Missing")
            return "! Minecraft instance not found. Go to Settings and select your Minecraft folder.";

        if (result.MinecraftFolderState == "Invalid")
            return "! Minecraft instance is invalid. Go to Settings and select the folder that contains mods or config.";

        if (result.PackUrlState == "Missing")
            return "! Pack URL is missing.";

        return string.Empty;
    }

    private static bool LooksLikeMinecraftDir(string path)
    {
        return Directory.Exists(Path.Combine(path, "mods"))
            || Directory.Exists(Path.Combine(path, "config"));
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
        PopulateIssueItems(ExtraItemsListBox, result.ExtraMods, System.Windows.Media.Brushes.SteelBlue);
        OtherFilesSummaryText.Text = BuildOtherFilesSummary(result);
    }

    private static string BuildOtherFilesSummary(CompareResult result)
    {
        if (result.RequiredOtherFileCount == 0)
            return "No other pack files are tracked.";

        if (result.ChangedOtherFileCount == 0)
            return $"{result.RequiredOtherFileCount} tracked files checked. No config, script, datapack, or resource metadata updates needed.";

        return $"{result.ChangedOtherFileCount} of {result.RequiredOtherFileCount} tracked files need updating. They will be fixed when you run Update.";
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

}
