using System.Diagnostics;
using System.IO;

namespace DrxPacker;

/// <summary>
/// Runs the packwiz-installer-bootstrap.jar and optionally launches the game client.
/// </summary>
public sealed class UpdaterService
{
    private readonly AppSettings _settings;
    private readonly Logger _logger;
    private readonly DiagnosticsState _diagnostics;

    /// <summary>Tracks the last command line executed (for debug report).</summary>
    public string LastCommand { get; private set; } = string.Empty;

    /// <summary>Tracks the last process exit code (for debug report).</summary>
    public int? LastExitCode { get; private set; }

    public UpdaterService(AppSettings settings, Logger logger, DiagnosticsState diagnostics)
    {
        _settings = settings;
        _logger = logger;
        _diagnostics = diagnostics;
    }

    // ------------------------------------------------------------------
    //  Folder detection
    // ------------------------------------------------------------------

    /// <summary>
    /// Validate or auto-detect the minecraft directory from a user-selected folder.
    /// Returns the resolved path, or null if nothing suitable was found.
    /// </summary>
    public string? DetectMinecraftDir(string selectedPath)
    {
        if (!Directory.Exists(selectedPath))
        {
            _logger.Log($"Path does not exist: {selectedPath}");
            return null;
        }

        // Direct match: folder is already a Minecraft directory.
        if (LooksLikeMinecraftDir(selectedPath))
        {
            _logger.Log($"Selected folder looks like a Minecraft directory: {selectedPath}");
            return selectedPath;
        }

        // Scan up to 2 levels deep for a subfolder named "minecraft" or ".minecraft"
        var candidates = new List<string>();

        foreach (var sub in SafeEnumerateDirs(selectedPath, 2))
        {
            var name = Path.GetFileName(sub).ToLowerInvariant();
            if (name is "minecraft" or ".minecraft" && LooksLikeMinecraftDir(sub))
            {
                candidates.Add(sub);
            }
        }

        if (candidates.Count == 1)
        {
            _logger.Log($"Auto-detected Minecraft directory: {candidates[0]}");
            return candidates[0];
        }

        if (candidates.Count > 1)
        {
            _logger.Log("Multiple candidate Minecraft directories found:");
            foreach (var c in candidates)
                _logger.Log($"  • {c}");
            _logger.Log("Please select a more specific folder.");
            return null;
        }

        _logger.Log("Could not detect a Minecraft directory in the selected path.");
        return null;
    }

    // ------------------------------------------------------------------
    //  Update
    // ------------------------------------------------------------------

    /// <summary>
    /// Run the packwiz-installer-bootstrap updater. Returns true on success (exit code 0).
    /// </summary>
    public async Task<bool> RunUpdateAsync(CancellationToken ct = default)
    {
        var jarPath = Path.Combine(
            AppContext.BaseDirectory,
            "tools",
            "packwiz-installer-bootstrap.jar"
        );

        if (!File.Exists(jarPath))
        {
            _logger.Log($"ERROR: packwiz-installer-bootstrap.jar not found at: {jarPath}");
            _logger.Log("Place the jar in the tools/ folder next to the exe and try again.");
            return false;
        }

        if (
            string.IsNullOrWhiteSpace(_settings.MinecraftDir)
            || !Directory.Exists(_settings.MinecraftDir)
        )
        {
            _logger.Log("ERROR: Minecraft directory is not set or does not exist.");
            return false;
        }

        var args = $"-jar \"{jarPath}\" \"{_settings.PackUrl}\"";
        LastCommand = $"java {args}";
        _logger.Log($"Running: {LastCommand}");
        _logger.Log($"Working directory: {_settings.MinecraftDir}");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "java",
                Arguments = args,
                WorkingDirectory = _settings.MinecraftDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };

            proc.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    _logger.Log(e.Data);
            };
            proc.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    _logger.Log($"[stderr] {e.Data}");
            };

            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            await proc.WaitForExitAsync(ct);

            LastExitCode = proc.ExitCode;
            _diagnostics.LastUpdateAt = DateTimeOffset.Now;
            _diagnostics.LastUpdateSucceeded = proc.ExitCode == 0;
            _logger.Log($"Process exited with code {proc.ExitCode}.");

            return proc.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            _logger.Log("Update was cancelled.");
            _diagnostics.LastUpdateAt = DateTimeOffset.Now;
            _diagnostics.LastUpdateSucceeded = false;
            return false;
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR: {ex.Message}");
            _logger.Log("Is Java installed and on your PATH?");
            LastExitCode = -1;
            _diagnostics.LastUpdateAt = DateTimeOffset.Now;
            _diagnostics.LastUpdateSucceeded = false;
            return false;
        }
    }

    // ------------------------------------------------------------------
    //  Launch
    // ------------------------------------------------------------------

    /// <summary>
    /// Launch the configured game client / launcher executable.
    /// </summary>
    public bool LaunchGame()
    {
        if (string.IsNullOrWhiteSpace(_settings.LauncherPath))
        {
            _logger.Log("ERROR: Launcher path is not set.");
            return false;
        }

        if (!File.Exists(_settings.LauncherPath))
        {
            _logger.Log($"ERROR: Launcher not found at: {_settings.LauncherPath}");
            return false;
        }

        try
        {
            _logger.Log($"Launching: {_settings.LauncherPath}");
            Process.Start(
                new ProcessStartInfo { FileName = _settings.LauncherPath, UseShellExecute = true }
            );
            return true;
        }
        catch (Exception ex)
        {
            _logger.Log($"ERROR launching game: {ex.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------
    //  Debug report
    // ------------------------------------------------------------------

    /// <summary>
    /// Generate a debug report string containing diagnostics.
    /// </summary>
    public string BuildDebugReport()
    {
        var javaVersion = GetJavaVersion();

        return string.Join(
            Environment.NewLine,
            "=== DRX Packer — Debug Report ===",
            "",
            $"App Version:      0.1.0",
            $"Timestamp:        {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"OS:               {Environment.OSVersion}",
            $".NET Runtime:     {Environment.Version}",
            "",
            "--- Settings ---",
            $"Minecraft Dir:    {_settings.MinecraftDir}",
            $"Minecraft Exists: {Directory.Exists(_settings.MinecraftDir)}",
            $"Minecraft Looks:  {LooksLikeMinecraftDir(_settings.MinecraftDir)}",
            $"Launcher Path:    {_settings.LauncherPath}",
            $"Launcher Exists:  {File.Exists(_settings.LauncherPath)}",
            $"Pack URL:         {_settings.PackUrl}",
            "",
            "--- Source ---",
            $"Problem Area:     {GetProblemArea()}",
            $"Last Checked:     {FormatTime(_diagnostics.LastSourceCheckAt)}",
            $"Source URL:       {BlankOrValue(_diagnostics.LastSourceUrl)}",
            $"Online:           {FormatBool(_diagnostics.LastSourceOnline)}",
            $"HTTP Status:      {_diagnostics.LastSourceStatusCode?.ToString() ?? "(none)"}",
            $"Pack:             {BlankOrValue(_diagnostics.LastSourcePackName)}",
            $"Minecraft:        {BlankOrValue(_diagnostics.LastSourceMinecraftVersion)}",
            $"Loader:           {BlankOrValue(_diagnostics.LastSourceLoader)}",
            $"Required Mods:    {_diagnostics.LastSourceModCount?.ToString() ?? "(unknown)"}",
            $"Other Files:      {_diagnostics.LastSourceOtherFileCount?.ToString() ?? "(unknown)"}",
            $"Source Error:     {BlankOrValue(_diagnostics.LastSourceError)}",
            "",
            "--- Last Scan ---",
            $"Scan Time:        {FormatTime(_diagnostics.LastScanAt)}",
            $"Scan Succeeded:   {FormatBool(_diagnostics.LastScanSucceeded)}",
            $"Scan HTTP Status: {_diagnostics.LastScanHttpStatusCode?.ToString() ?? "(none)"}",
            $"Required Mods:    {_diagnostics.LastRequiredMods?.ToString() ?? "(unknown)"}",
            $"Installed Mods:   {_diagnostics.LastInstalledMods?.ToString() ?? "(unknown)"}",
            $"Missing Mods:     {_diagnostics.LastMissingMods?.ToString() ?? "(unknown)"}",
            $"Outdated Mods:    {_diagnostics.LastOutdatedMods?.ToString() ?? "(unknown)"}",
            $"Extra Mods:       {_diagnostics.LastExtraMods?.ToString() ?? "(unknown)"}",
            $"Scan Error:       {BlankOrValue(_diagnostics.LastScanError)}",
            "",
            "--- Java ---",
            $"Java Check:       {javaVersion}",
            "",
            "--- Last Run ---",
            $"Command:          {LastCommand}",
            $"Exit Code:        {LastExitCode?.ToString() ?? "(none)"}",
            $"Update Time:      {FormatTime(_diagnostics.LastUpdateAt)}",
            $"Update Succeeded: {FormatBool(_diagnostics.LastUpdateSucceeded)}",
            "",
            "--- Full Log ---",
            _logger.GetFullLog(),
            "",
            "=== End of Report ==="
        );
    }

    private static string FormatTime(DateTimeOffset? value)
    {
        return value?.ToString("yyyy-MM-dd HH:mm:ss zzz") ?? "(none)";
    }

    private static string FormatBool(bool? value)
    {
        return value?.ToString() ?? "(unknown)";
    }

    private static string BlankOrValue(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }

    private string GetProblemArea()
    {
        if (_diagnostics.LastSourceOnline == false)
            return "Source";

        if (_diagnostics.LastScanSucceeded == false && _diagnostics.LastScanHttpStatusCode is not null)
            return "Source";

        if (_diagnostics.LastScanSucceeded == false)
            return "Local scan";

        if (_diagnostics.LastMissingMods > 0 || _diagnostics.LastOutdatedMods > 0)
            return "Local instance";

        if (_diagnostics.LastUpdateSucceeded == false)
            return "Local Java/update";

        return "None detected";
    }

    // ------------------------------------------------------------------
    //  Helpers
    // ------------------------------------------------------------------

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

    /// <summary>
    /// Safely enumerate directories up to <paramref name="maxDepth"/> levels deep,
    /// swallowing access-denied errors.
    /// </summary>
    private static IEnumerable<string> SafeEnumerateDirs(string root, int maxDepth)
    {
        if (maxDepth <= 0)
            yield break;

        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(root);
        }
        catch
        {
            yield break;
        }

        foreach (var d in dirs)
        {
            yield return d;
            foreach (var sub in SafeEnumerateDirs(d, maxDepth - 1))
                yield return sub;
        }
    }

    private static string GetJavaVersion()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "java",
                Arguments = "-version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return "Could not start java process";

            // java -version writes to stderr
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(5000);

            var firstLine = stderr
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()
                ?.Trim();
            return string.IsNullOrEmpty(firstLine) ? "No output from java -version" : firstLine;
        }
        catch (Exception ex)
        {
            return $"Java not found: {ex.Message}";
        }
    }
}
