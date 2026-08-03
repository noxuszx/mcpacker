using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DrxPacker.Helpers;
using DrxPacker.Models;
using DrxPacker.Readers;
using DrxPacker.Services;
using Forms = System.Windows.Forms;

namespace DrxPacker.Views;

public sealed partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly ILogger _logger;
    private readonly DiagnosticsState _diagnostics = new();
    private readonly IUpdaterService _updater;
    private readonly ICompareService _compare;
    private readonly ISourceSummaryService _sourceSummary;
    private readonly List<ExtraModSelection> _extraModSelections = [];
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        AppState = Models.AppState.SourceChecking;

        _settings = AppSettings.Load();
        var reader = new DrxIndexReader();
        _logger = new Logger(LogTextBox);
        _updater = new UpdaterService(_settings, _logger, _diagnostics);
        _compare = new CompareService(_settings, _logger, reader);
        _sourceSummary = new SourceSummaryService(_settings, _logger, reader);

        RefreshSettingsFields();

        SetCompareDashboard(new CompareResult());
        Loaded += MainWindow_Loaded;

        _logger.Log("DRX Packer ready.");
    }

    private AppState AppState { get; set; }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _logger.Log("startup source check started");
        SetAppState(Models.AppState.SourceChecking);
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
            SetAppState(Models.AppState.SetupRequired);
            SetStatus("Setup required");
        }
        else if (source.IsOnline)
        {
            SetAppState(Models.AppState.InstanceNotScanned);
            SetStatus("Scan needed");
        }
        else
        {
            SetAppState(Models.AppState.SourceOffline);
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
        SetAppState(Models.AppState.SetupRequired);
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

    private void BrowseJava_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Java executable",
            Filter = "Java executable (java.exe;javaw.exe)|java.exe;javaw.exe|Executables (*.exe)|*.exe|All files (*.*)|*.*"
        };

        if (!string.IsNullOrWhiteSpace(_settings.JavaPath))
            dlg.InitialDirectory = Path.GetDirectoryName(_settings.JavaPath);

        if (dlg.ShowDialog() != true) return;

        _settings.JavaPath = dlg.FileName;
        RefreshSettingsFields();
        SaveSettings();
        _logger.Log($"Manual Java path set: {dlg.FileName}");
    }

    private void UseAutomaticJava_Click(object sender, RoutedEventArgs e)
    {
        _settings.JavaPath = string.Empty;
        RefreshSettingsFields();
        SaveSettings();
        _logger.Log("Java selection set to automatic discovery.");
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

    private void DisableSelectedUnknownMods_Click(object sender, RoutedEventArgs e)
    {
        DisableSelectedUnknownMods();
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
                SetAppState(Models.AppState.InstanceNotScanned);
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
        SetAppState(Models.AppState.ScanningInstance);

        try
        {
            var minecraftDir = _settings.MinecraftDir;
            var progress = new Progress<string>(message =>
            {
                SetBusyPanel(true, message);
                _logger.Log($"Scan progress: {message}");
            });
            var result = await _compare.CompareAsync(minecraftDir, progress);
            RecordScanSuccess(result);
            SetCompareDashboard(result);

            if (result.MissingModCount > 0 || result.OutdatedModCount > 0)
            {
                SetAppState(Models.AppState.UpdatesNeeded);
                SetStatus("Updates needed before playing");
            }
            else
            {
                SetAppState(Models.AppState.ReadyToPlay);
                SetStatus("Playable");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR compare failed: {ex.Message}");
            RecordScanFailure(ex);
            SetCompareDashboard(new CompareResult());
            SetAppState(Models.AppState.Error);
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
        SetAppState(Models.AppState.SourceChecking);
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
                SetAppState(Models.AppState.SourceOffline);
                SetStatus("Source offline");
            }
            else if (!validation.IsValid)
            {
                SetAppState(Models.AppState.SetupRequired);
                SetStatus("Source online. Setup required.");
            }
            else
            {
                SetAppState(Models.AppState.InstanceNotScanned);
                SetStatus($"Source online. {source.RequiredMods} required mods.");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR source check failed: {ex.Message}");
            SetAppState(Models.AppState.Error);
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
            AppState.Error => "Error",
            _ => "Can I play?"
        };
        var statusColor = state switch
        {
            AppState.ReadyToPlay => "#3DDC84",
            AppState.SourceOnline => "#3DDC84",
            AppState.InstanceNotScanned => "#F04444",
            AppState.ScanningInstance => "#61AFEF",
            AppState.SetupRequired => "#F04444",
            AppState.UpdatesNeeded => "#F04444",
            AppState.SourceOffline => "#F04444",
            AppState.Error => "#F04444",
            _ => "#AFAFAF"
        };
        TopBannerStatusDot.Fill = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(statusColor));
        TopBannerStatusDot.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(statusColor),
            BlurRadius = 8,
            ShadowDepth = 0,
            Opacity = 0.65,
        };
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        var validation = ValidateLocalSetup();

        CheckSourceButton.IsEnabled = !busy && !string.IsNullOrWhiteSpace(_settings.PackUrl);
        CompareModsButton.IsEnabled = !busy && validation.IsValid;
        UpdateOnlyButton.IsEnabled = !busy && validation.IsValid;
        DisableSelectedUnknownModsButton.IsEnabled = !busy && _extraModSelections.Any(mod => mod.IsSelected);
        MinecraftBrowseButton.IsEnabled = !busy;
        LauncherBrowseButton.IsEnabled = !busy;
        JavaBrowseButton.IsEnabled = !busy;
        JavaAutoButton.IsEnabled = !busy && !string.IsNullOrWhiteSpace(_settings.JavaPath);
    }

    private void SetSourceSummary(SourceSummary summary)
    {
        if (!summary.IsOnline)
            SetAppState(Models.AppState.SourceOffline);
        else if (AppState != Models.AppState.SetupRequired && AppState != Models.AppState.ScanningInstance)
            SetAppState(Models.AppState.SourceOnline);

        var packName = StringHelper.FirstOrFallback(summary.PackName, "DRX Reforged");
        PackSourceLineText.Text = $"{packName} Source:";
        PackSourceIconText.Text = summary.IsOnline ? "●" : "✕";
        PackSourceStatusText.Text = summary.IsOnline ? "Online" : "Offline";
        PackSourceIconText.Foreground = summary.IsOnline
            ? System.Windows.Media.Brushes.LightGreen
            : System.Windows.Media.Brushes.IndianRed;
        PackSourceStatusText.Foreground = summary.IsOnline
            ? System.Windows.Media.Brushes.LightGreen
            : System.Windows.Media.Brushes.IndianRed;
        MinecraftVersionText.Text = $"Minecraft: {StringHelper.FirstOrFallback(summary.MinecraftVersion, "Not checked")}";
        LoaderVersionText.Text = $"Loader: {StringHelper.FirstOrFallback(summary.LoaderDisplay, "Not checked")}";
        RequiredCountText.Text = summary.RequiredMods.ToString();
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
        var minecraftLooksRight = minecraftExists && FileSystemHelper.LooksLikeMinecraftDir(_settings.MinecraftDir);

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
    }

    private void RefreshLocalSetupState()
    {
        var validation = ValidateLocalSetup();
        UpdateLocalSetupState(validation);

        if (!validation.IsValid)
        {
            SetAppState(Models.AppState.SetupRequired);
            SetStatus("Setup required");
        }
        else if (AppState == Models.AppState.SetupRequired || AppState == Models.AppState.Error)
        {
            SetAppState(Models.AppState.InstanceNotScanned);
            SetStatus("Scan needed");
        }
    }

    private void RefreshSettingsFields()
    {
        MinecraftDirTextBox.Text = _settings.MinecraftDir;
        LauncherPathTextBox.Text = _settings.LauncherPath;
        JavaPathTextBox.Text = string.IsNullOrWhiteSpace(_settings.JavaPath)
            ? "Automatic discovery"
            : _settings.JavaPath;
        JavaAutoButton.IsEnabled = !_isBusy && !string.IsNullOrWhiteSpace(_settings.JavaPath);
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
        UnknownCountText.Text = (result.OutdatedModCount + result.ExtraCount).ToString();

        PopulateIssueItems(MissingItemsListBox, result.MissingMods.Select(item => item.Name), System.Windows.Media.Brushes.IndianRed);
        PopulateUnknownModItems(result.OutdatedMods.Select(item => item.Name).Concat(result.ExtraMods));
    }

    private void ResetScanDisplayAfterUpdate()
    {
        InstalledCountText.Text = "-";
        MissingCountText.Text = "-";
        UnknownCountText.Text = "-";

        PopulateIssueItems(MissingItemsListBox, [], System.Windows.Media.Brushes.IndianRed);
        PopulateUnknownModItems([]);
    }

    private void PopulateUnknownModItems(IEnumerable<string> unknownMods)
    {
        UnknownItemsListBox.ItemsSource = null;
        _extraModSelections.Clear();
        _extraModSelections.AddRange(
            unknownMods
                .Where(fileName => !string.IsNullOrWhiteSpace(fileName))
                .Select(fileName => new ExtraModSelection { FileName = fileName, IsSelected = true })
        );

        if (_extraModSelections.Count == 0)
        {
            UnknownItemsListBox.Visibility = Visibility.Collapsed;
            UnknownModsEmptyText.Visibility = Visibility.Visible;
            DisableSelectedUnknownModsButton.IsEnabled = false;
            return;
        }

        UnknownModsEmptyText.Visibility = Visibility.Collapsed;
        UnknownItemsListBox.Visibility = Visibility.Visible;
        UnknownItemsListBox.ItemsSource = _extraModSelections;
        DisableSelectedUnknownModsButton.IsEnabled = !_isBusy;
    }

    private void DisableSelectedUnknownMods()
    {
        var selected = _extraModSelections.Where(mod => mod.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus("No unknown mods selected.");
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
            SetStatus("Could not disable unknown mods - see log.");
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
                _logger.Log($"Disabled unknown mod: {mod.FileName}");
                moved++;
            }
            catch (Exception ex)
            {
                _logger.Log($"ERROR disabling {mod.FileName}: {ex.Message}");
            }
        }

        if (moved == 0)
        {
            SetStatus("No unknown mods were disabled - see log.");
            return;
        }

        foreach (var mod in selected)
            _extraModSelections.Remove(mod);

        var remainingUnknownMods = _extraModSelections.Select(mod => mod.FileName).ToList();
        UnknownCountText.Text = remainingUnknownMods.Count.ToString();
        PopulateUnknownModItems(remainingUnknownMods);
        SetStatus($"Disabled {moved} unknown mod{(moved == 1 ? string.Empty : "s")}. Scan Mods to refresh.");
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

    private static void PopulateIssueItems(ItemsControl listBox, IEnumerable<string> items, System.Windows.Media.Brush brush)
    {
        listBox.Items.Clear();
        var itemList = items.Where(item => !string.IsNullOrWhiteSpace(item)).ToList();

        if (itemList.Count == 0)
        {
            listBox.Items.Add(new TextBlock
            {
                Text = "Nothing to show.",
                Foreground = System.Windows.Media.Brushes.Gray,
                Margin = new Thickness(0, 2, 0, 0)
            });
            return;
        }

        foreach (var item in itemList)
        {
            listBox.Items.Add(new TextBlock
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
            _logger.Log($"WARNING: Could not save settings - {ex.Message}");
        }
    }
}
