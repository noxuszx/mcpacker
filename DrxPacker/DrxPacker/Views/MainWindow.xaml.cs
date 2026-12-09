using System.IO;
using System.Diagnostics;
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
    private readonly List<ModRow> _modRows = [];
    private CompareResult _lastCompareResult = new();
    private SourceSummary? _source;
    private DateTimeOffset? _lastScanAt;
    private ModRowStatus? _modFilter;
    private bool _isBusy;
    private string _busyKicker = string.Empty;
    private string _busyTitle = string.Empty;
    private string _busyDetail = string.Empty;
    private string _errorTitle = string.Empty;
    private string _errorDetail = string.Empty;
    private string _folderWarning = string.Empty;
    private Action? _primaryAction;
    private Action? _secondaryAction;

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

        SetCompareResult(new CompareResult());
        Render();
        Loaded += MainWindow_Loaded;

        _logger.Log("DRX Packer ready.");
    }

    private AppState AppState { get; set; }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _logger.Log("startup source check started");
        await RunSourceCheckAsync();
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
            _folderWarning = string.Empty;
            _lastScanAt = null;
            SetCompareResult(new CompareResult());
            SaveSettings();
            RefreshSettingsFields();
            ResetToIdleState();
            _logger.Log($"Minecraft directory set: {resolved}");
            return;
        }

        _folderWarning = "No Minecraft instance was found in that folder. Pick the folder named minecraft or .minecraft.";
        AppState = Models.AppState.SetupRequired;
        RefreshSettingsFields();
        Render();
        Tabs.SelectedIndex = 0;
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
        SaveSettings();
        RefreshSettingsFields();
        Render();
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
        SaveSettings();
        RefreshSettingsFields();
        RefreshControls();
        _logger.Log($"Manual Java path set: {dlg.FileName}");
    }

    private void UseAutomaticJava_Click(object sender, RoutedEventArgs e)
    {
        _settings.JavaPath = string.Empty;
        SaveSettings();
        RefreshSettingsFields();
        RefreshControls();
        _logger.Log("Java selection set to automatic discovery.");
    }

    private void PrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        _primaryAction?.Invoke();
    }

    private void SecondaryAction_Click(object sender, RoutedEventArgs e)
    {
        _secondaryAction?.Invoke();
    }

    private void ReviewExtraMods_Click(object sender, RoutedEventArgs e)
    {
        ModSearchTextBox.Clear();
        FilterExtraButton.IsChecked = true;
        _modFilter = ModRowStatus.Extra;
        RefreshModList();
        Tabs.SelectedIndex = 1;
    }

    private void DisableAllExtraMods_Click(object sender, RoutedEventArgs e)
    {
        DisableExtraMods(_modRows.Where(row => row.Status == ModRowStatus.Extra).ToList());
    }

    private void DisableSelectedExtraMods_Click(object sender, RoutedEventArgs e)
    {
        DisableExtraMods(_modRows.Where(row => row.Status == ModRowStatus.Extra && row.IsSelected).ToList());
    }

    private void ModSelection_Click(object sender, RoutedEventArgs e)
    {
        RefreshModButtons();
    }

    private void ModFilter_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as FrameworkElement)?.Tag as string;
        _modFilter = Enum.TryParse<ModRowStatus>(tag, out var status) ? status : null;
        RefreshModList();
    }

    private void ModSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        ModSearchPlaceholder.Visibility = ModSearchTextBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshModList();
    }

    private void OpenModsFolder_Click(object sender, RoutedEventArgs e)
    {
        var validation = ValidateLocalSetup();
        if (!validation.IsValid)
        {
            ShowWarning("Select a valid Minecraft folder in Settings first.");
            return;
        }

        var modsDir = Path.Combine(_settings.MinecraftDir, "mods");

        try
        {
            Directory.CreateDirectory(modsDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = modsDir,
                UseShellExecute = true,
            });
            _logger.Log($"Opened mods folder: {modsDir}");
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR opening mods folder: {ex.Message}");
            ShowWarning("Could not open the mods folder. See the Logs tab.");
        }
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

    private async Task RunUpdateAsync()
    {
        SetBusy("Updating", "Updating your mods…", "Downloading and installing pack files.");

        try
        {
            if (await _updater.RunUpdateAsync())
            {
                _logger.Log("Update complete. Starting automatic mod scan.");
                SetBusy("Verifying", "Update complete", "Verifying installed mods...");
                await ScanAsync();
            }
            else
            {
                SetError("Update failed", "The updater did not finish. Check the Logs tab, then try again.");
            }
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR update failed: {ex.Message}");
            SetError("Update failed", "Export a debug report from the Logs tab and send it to Nox.");
        }
        finally
        {
            ClearBusy();
        }
    }

    private async Task RunCompareAsync()
    {
        SetBusy("Scanning", "Checking your mods…", "Preparing scan...");

        try
        {
            await ScanAsync();
        }
        finally
        {
            ClearBusy();
        }
    }

    private async Task ScanAsync()
    {
        AppState = Models.AppState.ScanningInstance;

        try
        {
            var progress = new Progress<string>(message =>
            {
                _busyDetail = message;
                if (_isBusy)
                    Render();
                _logger.Log($"Scan progress: {message}");
            });
            var result = await _compare.CompareAsync(_settings.MinecraftDir, progress);
            RecordScanSuccess(result);
            _lastScanAt = DateTimeOffset.Now;
            SetCompareResult(result);

            AppState = result.MissingModCount > 0 || result.OutdatedModCount > 0
                ? Models.AppState.UpdatesNeeded
                : Models.AppState.ReadyToPlay;
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR compare failed: {ex.Message}");
            RecordScanFailure(ex);
            _lastScanAt = null;
            SetCompareResult(new CompareResult());
            SetError("Scan failed", "Export a debug report from the Logs tab and send it to Nox.");
        }
    }

    private async Task RunSourceCheckAsync()
    {
        AppState = Models.AppState.SourceChecking;
        _source = null;
        SetBusy("Connecting", "Checking the pack server…", "Fetching the latest pack information.");

        try
        {
            _logger.Log($"source URL: {_settings.PackUrl}");

            var source = await _sourceSummary.FetchAsync();
            RecordSourceDiagnostics(source);
            _source = source;

            _logger.Log(source.IsOnline ? "source check success" : "source check failure");
            _logger.Log($"source mod count: {source.RequiredMods}");

            ResetToIdleState();
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR source check failed: {ex.Message}");
            SetError("Source check failed", "Export a debug report from the Logs tab and send it to Nox.");
        }
        finally
        {
            ClearBusy();
        }
    }

    /// <summary>Picks the state to show when there is no current scan result.</summary>
    private void ResetToIdleState()
    {
        if (!ValidateLocalSetup().IsValid)
            AppState = Models.AppState.SetupRequired;
        else if (_source is { IsOnline: false })
            AppState = Models.AppState.SourceOffline;
        else
            AppState = Models.AppState.InstanceNotScanned;

        Render();
    }

    private void SetError(string title, string detail)
    {
        _errorTitle = title;
        _errorDetail = detail;
        AppState = Models.AppState.Error;
    }

    private void SetBusy(string kicker, string title, string detail)
    {
        _isBusy = true;
        _busyKicker = kicker;
        _busyTitle = title;
        _busyDetail = detail;
        Render();
    }

    private void ClearBusy()
    {
        _isBusy = false;
        Render();
    }

    private void Render()
    {
        RenderServerStatus();

        VersionText.Text = _source is { IsOnline: true }
            ? $"MC {StringHelper.FirstOrFallback(_source.MinecraftVersion, "?")} / {StringHelper.FirstOrFallback(_source.LoaderDisplay, "?")}"
            : string.Empty;

        if (_isBusy)
            RenderBusy();
        else
        {
            switch (AppState)
            {
                case Models.AppState.SetupRequired:
                    RenderSetup();
                    break;
                case Models.AppState.UpdatesNeeded:
                    RenderUpdatesNeeded();
                    break;
                case Models.AppState.ReadyToPlay:
                    RenderReady();
                    break;
                case Models.AppState.SourceOffline:
                    RenderOffline();
                    break;
                case Models.AppState.Error:
                    RenderError();
                    break;
                default:
                    RenderNotScanned();
                    break;
            }
        }

        RefreshControls();
    }

    private void RenderServerStatus()
    {
        ServerStatusText.Text = _source is null ? "CHECKING" : _source.IsOnline ? "ONLINE" : "OFFLINE";
        ServerStatusSquare.Fill = ThemeBrush(_source is null ? "FgFaintBrush" : _source.IsOnline ? "OkBrush" : "ErrBrush");
    }

    private void RenderBusy()
    {
        SetHeader(_busyKicker, "FgDimBrush", _busyTitle, _busyDetail);
        SetMeter("PROGRESS", string.Empty, 0, 0, 1, indeterminate: true);
        MetricsPanel.Visibility = Visibility.Collapsed;
        ExtraNotice.Visibility = Visibility.Collapsed;
        SetPrimaryAction($"{_busyKicker}…", null);
        SetSecondaryAction(null, null);
    }

    private void RenderSetup()
    {
        SetHeader(
            "Initial setup",
            "FgDimBrush",
            "Select your Minecraft folder",
            string.IsNullOrEmpty(_folderWarning)
                ? "Choose the minecraft or .minecraft folder inside your Prism Launcher instance. You only need to do this once."
                : _folderWarning);
        if (!string.IsNullOrEmpty(_folderWarning))
            LeadText.Foreground = ThemeBrush("ErrBrush");

        MeterPanel.Visibility = Visibility.Collapsed;
        MetricsPanel.Visibility = Visibility.Collapsed;
        ExtraNotice.Visibility = Visibility.Collapsed;
        SetPrimaryAction("Choose folder", () => BrowseMinecraft_Click(this, new RoutedEventArgs()));
        SetSecondaryAction(null, null);
    }

    private void RenderNotScanned()
    {
        var required = _source is { IsOnline: true } ? _source.RequiredMods.ToString() : "—";

        SetHeader("Not scanned", "FgDimBrush", "Check your local mods", "Compare your installed mods against the current DRX pack.");
        SetMeter("READY TO SCAN", $"0 / {required}", 0, 0, 1);
        SetMetrics(
            (required, "Required mods", false),
            (_source is { IsOnline: true } ? _source.OtherPackFiles.ToString() : "—", "Other pack files", false),
            ("—", "Last scan", false));
        ExtraNotice.Visibility = Visibility.Collapsed;
        SetPrimaryAction("Scan mods", async () => await RunCompareAsync());
        SetSecondaryAction("Check server", async () => await RunSourceCheckAsync());
    }

    private void RenderUpdatesNeeded()
    {
        var result = _lastCompareResult;
        var bad = result.MissingModCount + result.OutdatedModCount;

        SetHeader(
            "Action required",
            "ErrBrush",
            bad == 1 ? "1 mod needs updating" : $"{bad} mods need updating",
            "Required mods are missing or out of date. Run an update to sync with the server.");
        ShowScanResult(result);
        SetPrimaryAction("Update mods", async () => await RunUpdateAsync());
        SetSecondaryAction("Rescan", async () => await RunCompareAsync());
    }

    private void RenderReady()
    {
        var result = _lastCompareResult;
        var verified = _lastScanAt is null ? string.Empty : $" Verified at {_lastScanAt:t}.";

        SetHeader(
            "Up to date",
            "OkBrush",
            "Ready to play",
            $"All {result.RequiredModCount} required mods match the DRX server.{verified}");
        ShowScanResult(result);

        if (ValidateLocalSetup().CanUpdateAndPlay)
            SetPrimaryAction("Launch game", LaunchGame, "LaunchButton");
        else
            SetPrimaryAction("Set launcher", () => Tabs.SelectedIndex = 2);
        SetSecondaryAction("Scan again", async () => await RunCompareAsync());
    }

    private void RenderOffline()
    {
        SetHeader(
            "Offline",
            "ErrBrush",
            "Can't reach the pack server",
            "Check your internet connection. If that's working, ask Nox whether the pack host is down.");
        SetMeter("HOST", "UNREACHABLE", 0, 1, 0);
        MetricsPanel.Visibility = Visibility.Collapsed;
        ExtraNotice.Visibility = Visibility.Collapsed;
        SetPrimaryAction("Retry", async () => await RunSourceCheckAsync());
        SetSecondaryAction("Logs", () => Tabs.SelectedIndex = 3);
    }

    private void RenderError()
    {
        SetHeader("Error", "ErrBrush", _errorTitle, _errorDetail);
        MeterPanel.Visibility = Visibility.Collapsed;
        MetricsPanel.Visibility = Visibility.Collapsed;
        ExtraNotice.Visibility = Visibility.Collapsed;
        SetPrimaryAction("Retry", async () => await RunSourceCheckAsync());
        SetSecondaryAction("Logs", () => Tabs.SelectedIndex = 3);
    }

    private void ShowScanResult(CompareResult result)
    {
        var ok = result.OkMods.Count();
        var bad = result.MissingModCount + result.OutdatedModCount;
        var extra = result.ExtraCount;

        SetMeter("PACK SYNC", $"{ok} / {result.RequiredModCount}", ok, bad, 0);
        SetMetrics(
            (ok.ToString(), "Installed", ok > 0),
            (bad.ToString(), "Missing / old", bad > 0),
            (extra.ToString(), "Extra", extra > 0));

        ExtraNotice.Visibility = extra > 0 ? Visibility.Visible : Visibility.Collapsed;
        ExtraNoticeTitle.Text = extra == 1 ? "1 extra mod found" : $"{extra} extra mods found";
    }

    private void SetHeader(string kicker, string kickerBrush, string headline, string lead)
    {
        KickerText.Text = kicker.ToUpperInvariant();
        KickerText.Foreground = ThemeBrush(kickerBrush);
        HeadlineText.Text = headline;
        LeadText.Text = lead;
        LeadText.Foreground = ThemeBrush("FgDimBrush");
    }

    private void SetMeter(string label, string value, double ok, double bad, double rest, bool indeterminate = false)
    {
        MeterPanel.Visibility = Visibility.Visible;
        MeterLabelText.Text = label;
        MeterValueText.Text = value;
        MeterOkColumn.Width = new GridLength(ok, GridUnitType.Star);
        MeterBadColumn.Width = new GridLength(bad, GridUnitType.Star);
        MeterRestColumn.Width = new GridLength(rest, GridUnitType.Star);
        BusyBar.Visibility = indeterminate ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetMetrics(
        (string Number, string Label, bool Marked) first,
        (string Number, string Label, bool Marked) second,
        (string Number, string Label, bool Marked) third)
    {
        MetricsPanel.Visibility = Visibility.Visible;

        FirstMetricNumber.Text = first.Number;
        FirstMetricLabel.Text = first.Label;
        FirstMetricSquare.Visibility = first.Marked ? Visibility.Visible : Visibility.Collapsed;

        SecondMetricNumber.Text = second.Number;
        SecondMetricLabel.Text = second.Label;
        SecondMetricSquare.Visibility = second.Marked ? Visibility.Visible : Visibility.Collapsed;

        ThirdMetricNumber.Text = third.Number;
        ThirdMetricLabel.Text = third.Label;
        ThirdMetricSquare.Visibility = third.Marked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetPrimaryAction(string label, Action? action, string style = "PrimaryButton")
    {
        PrimaryActionButton.Content = label;
        PrimaryActionButton.Style = (Style)FindResource(style);
        PrimaryActionButton.IsEnabled = action is not null;
        _primaryAction = action;
    }

    private void SetSecondaryAction(string? label, Action? action)
    {
        SecondaryActionButton.Content = label;
        SecondaryActionButton.Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
        _secondaryAction = action;
    }

    private System.Windows.Media.Brush ThemeBrush(string key)
    {
        return (System.Windows.Media.Brush)FindResource(key);
    }

    private void LaunchGame()
    {
        if (!_updater.LaunchGame())
            ShowWarning("Could not open the launcher. See the Logs tab.");
    }

    private void ShowWarning(string message)
    {
        System.Windows.MessageBox.Show(this, message, "DRX Packer", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void RefreshControls()
    {
        var validation = ValidateLocalSetup();

        OpenModsFolderButton.IsEnabled = !_isBusy && validation.IsValid;
        DisableExtrasButton.IsEnabled = !_isBusy;
        MinecraftBrowseButton.IsEnabled = !_isBusy;
        LauncherBrowseButton.IsEnabled = !_isBusy;
        JavaBrowseButton.IsEnabled = !_isBusy;
        JavaAutoButton.Visibility = string.IsNullOrWhiteSpace(_settings.JavaPath) ? Visibility.Collapsed : Visibility.Visible;
        JavaAutoButton.IsEnabled = !_isBusy;
        RefreshModButtons();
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

    private void RefreshSettingsFields()
    {
        var validation = ValidateLocalSetup();

        MinecraftDirText.Text = string.IsNullOrWhiteSpace(_settings.MinecraftDir) ? "Not configured" : _settings.MinecraftDir;
        MinecraftDirText.ToolTip = MinecraftDirText.Text;
        MinecraftDirStatusText.Text = !string.IsNullOrEmpty(_folderWarning)
            ? _folderWarning
            : validation.MinecraftFolderState switch
            {
                "Set" => "Valid Minecraft folder",
                "Invalid" => "This is not a Minecraft folder. Pick the folder named minecraft or .minecraft.",
                _ => "Select a folder to enable scanning",
            };
        MinecraftDirStatusText.Foreground = ThemeBrush(
            string.IsNullOrEmpty(_folderWarning) && validation.MinecraftFolderState == "Set" ? "OkBrush" : "ErrBrush");

        LauncherPathText.Text = string.IsNullOrWhiteSpace(_settings.LauncherPath) ? "Not set" : _settings.LauncherPath;
        LauncherPathText.ToolTip = LauncherPathText.Text;

        JavaPathText.Text = string.IsNullOrWhiteSpace(_settings.JavaPath) ? "Automatic discovery" : _settings.JavaPath;
        JavaPathText.ToolTip = JavaPathText.Text;

        PackUrlTextBox.Text = _settings.PackUrl;
    }

    private void SetCompareResult(CompareResult result)
    {
        _lastCompareResult = result;
        _modRows.Clear();
        _modRows.AddRange(result.RequiredMods.Select(mod => new ModRow
        {
            Name = mod.Name,
            FileName = Path.GetFileName(mod.ExpectedLocalPath),
            Status = mod.State switch
            {
                PackFileState.Missing => ModRowStatus.Missing,
                PackFileState.Outdated => ModRowStatus.Outdated,
                _ => ModRowStatus.Installed,
            },
        }));
        _modRows.AddRange(result.ExtraMods.Select(fileName => new ModRow
        {
            Name = fileName,
            FileName = fileName,
            Status = ModRowStatus.Extra,
            IsSelected = true,
        }));

        RefreshModList();
    }

    private void RefreshModList()
    {
        var query = ModSearchTextBox.Text.Trim();

        // The "Missing" filter also covers outdated mods, matching the "Missing / old" count.
        var visible = _modRows
            .Where(row => _modFilter switch
            {
                null => true,
                ModRowStatus.Missing => row.Status is ModRowStatus.Missing or ModRowStatus.Outdated,
                _ => row.Status == _modFilter,
            })
            .Where(row => row.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.FileName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(row => row.Status)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ModList.ItemsSource = visible;
        ModsEmptyText.Text = _modRows.Count == 0 ? "Scan your mods to populate this list." : "No mods match.";
        ModsEmptyText.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var bad = _modRows.Count(row => row.Status is ModRowStatus.Missing or ModRowStatus.Outdated);
        var extra = _modRows.Count(row => row.Status == ModRowStatus.Extra);
        FilterMissingButton.Content = bad > 0 ? $"Missing ({bad})" : "Missing";
        FilterExtraButton.Content = extra > 0 ? $"Extra ({extra})" : "Extra";

        var required = _lastCompareResult.RequiredModCount;
        ModCountText.Text = required > 0 ? $"{required} required mods" : "Not scanned";
        RefreshModButtons();
    }

    private void RefreshModButtons()
    {
        var hasExtra = _modRows.Any(row => row.Status == ModRowStatus.Extra);
        DisableSelectedModsButton.Visibility = hasExtra ? Visibility.Visible : Visibility.Collapsed;
        DisableSelectedModsButton.IsEnabled = !_isBusy
            && _modRows.Any(row => row.Status == ModRowStatus.Extra && row.IsSelected);
    }

    private void DisableExtraMods(List<ModRow> selected)
    {
        if (_isBusy || selected.Count == 0)
            return;

        var modsDir = Path.Combine(_settings.MinecraftDir, "mods");
        var disabledModsDir = Path.Combine(_settings.MinecraftDir, "disabledmods");

        try
        {
            Directory.CreateDirectory(disabledModsDir);
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR: Could not create disabledmods folder: {ex.Message}");
            ShowWarning("Could not disable extra mods. See the Logs tab.");
            return;
        }

        var failed = 0;
        foreach (var mod in selected)
        {
            var sourcePath = Path.Combine(modsDir, mod.FileName);
            if (!File.Exists(sourcePath))
            {
                _logger.Log($"WARNING: Extra mod no longer exists: {sourcePath}");
                _lastCompareResult.ExtraMods.Remove(mod.FileName);
                _modRows.Remove(mod);
                continue;
            }

            try
            {
                var destinationPath = GetUniqueDestinationPath(disabledModsDir, mod.FileName);
                File.Move(sourcePath, destinationPath);
                _logger.Log($"Disabled extra mod: {mod.FileName}");
                _lastCompareResult.ExtraMods.Remove(mod.FileName);
                _modRows.Remove(mod);
            }
            catch (Exception ex)
            {
                _logger.Log($"ERROR disabling {mod.FileName}: {ex.Message}");
                failed++;
            }
        }

        RefreshModList();
        Render();

        if (failed > 0)
            ShowWarning($"Could not disable {failed} mod{(failed == 1 ? string.Empty : "s")}. Close Minecraft and try again.");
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
