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

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        _logger = new Logger(LogTextBox);
        _updater = new UpdaterService(_settings, _logger);
        _compare = new CompareService(_settings, _logger);

        MinecraftDirTextBox.Text = _settings.MinecraftDir;
        LauncherPathTextBox.Text = _settings.LauncherPath;
        PackUrlTextBox.Text = _settings.PackUrl;

        SetCompareDashboard(new CompareResult());
        Loaded += MainWindow_Loaded;

        _logger.Log("DRX Packer v0.1.0 ready.");
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _logger.Log("startup source check started");
        SetStatus("Checking pack source...");

        var validation = ValidateLocalSetup();
        UpdateLocalSetupState(validation);

        if (validation.IsValid)
            SetStatus("Scan needed");
        else
            SetStatus("Setup required");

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

        try
        {
            var minecraftDir = _settings.MinecraftDir;
            var result = await Task.Run(() => _compare.CompareAsync(minecraftDir));
            SetCompareDashboard(result);

            if (result.MissingModCount > 0 || result.OutdatedModCount > 0)
                SetStatus("Updates needed before playing");
            else if (result.ChangedOtherFileCount > 0)
                SetStatus("Pack files need updating");
            else
                SetStatus("Ready to play");
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR compare failed: {ex.Message}");
            SetCompareDashboard(new CompareResult());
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
        StatusTextBlock.Text = $"Status: {text}";
    }

    private void SetBusy(bool busy)
    {
        CompareModsButton.IsEnabled = !busy;
        UpdateOnlyButton.IsEnabled = !busy;
        UpdateAndPlayButton.IsEnabled = !busy;
        MinecraftBrowseButton.IsEnabled = !busy;
        LauncherBrowseButton.IsEnabled = !busy;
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
        };
    }

    private void UpdateLocalSetupState(SetupValidationResult result)
    {
        MinecraftFolderStateText.Text = $"Minecraft Folder: {result.MinecraftFolderState}";
        LauncherStateText.Text = $"Launcher: {result.LauncherState}";
        PackUrlStateText.Text = $"Pack URL: {result.PackUrlState}";
    }

    private static bool LooksLikeMinecraftDir(string path)
    {
        return Directory.Exists(Path.Combine(path, "mods"))
            || Directory.Exists(Path.Combine(path, "config"));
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
    }

}
