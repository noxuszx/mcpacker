using System.Diagnostics;
using System.IO;
using System.Reflection;
using DrxPacker.Helpers;
using DrxPacker.Models;

namespace DrxPacker.Services;

public sealed class UpdaterService : IUpdaterService
{
    private readonly AppSettings _settings;
    private readonly ILogger _logger;
    private readonly DiagnosticsState _diagnostics;

    public string LastCommand { get; private set; } = string.Empty;
    public int? LastExitCode { get; private set; }

    public UpdaterService(AppSettings settings, ILogger logger, DiagnosticsState diagnostics)
    {
        _settings = settings;
        _logger = logger;
        _diagnostics = diagnostics;
    }

    public string? DetectMinecraftDir(string selectedPath)
    {
        if (!Directory.Exists(selectedPath))
        {
            _logger.Log($"Path does not exist: {selectedPath}");
            return null;
        }

        if (FileSystemHelper.LooksLikeMinecraftDir(selectedPath))
        {
            _logger.Log($"Selected folder looks like a Minecraft directory: {selectedPath}");
            return selectedPath;
        }

        var candidates = new List<string>();

        foreach (var sub in FileSystemHelper.SafeEnumerateDirs(selectedPath, 2))
        {
            var name = Path.GetFileName(sub).ToLowerInvariant();
            if (name is "minecraft" or ".minecraft" && FileSystemHelper.LooksLikeMinecraftDir(sub))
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
                _logger.Log($"  * {c}");
            _logger.Log("Please select a more specific folder.");
            return null;
        }

        _logger.Log("Could not detect a Minecraft directory in the selected path.");
        return null;
    }

    public async Task<bool> RunUpdateAsync(CancellationToken ct = default)
    {
        var jarPath = Path.Combine(
            AppContext.BaseDirectory,
            "tools",
            "packwiz-installer-bootstrap.jar"
        );

        if (!File.Exists(jarPath))
        {
            _logger.Log("ERROR: packwiz-installer-bootstrap.jar not found at: {jarPath}");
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

    public string BuildDebugReport()
    {
        var appVersion = Assembly.GetEntryAssembly()?.GetName()?.Version?.ToString(3) ?? "0.1.0";
        var javaVersion = GetJavaVersion();

        return string.Join(
            Environment.NewLine,
            "=== DRX Packer - Debug Report ===",
            "",
            $"App Version:      {appVersion}",
            $"Timestamp:        {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"OS:               {Environment.OSVersion}",
            $".NET Runtime:     {Environment.Version}",
            "",
            "--- Settings ---",
            $"Minecraft Dir:    {_settings.MinecraftDir}",
            $"Minecraft Exists: {Directory.Exists(_settings.MinecraftDir)}",
            $"Minecraft Looks:  {FileSystemHelper.LooksLikeMinecraftDir(_settings.MinecraftDir)}",
            $"Launcher Path:    {_settings.LauncherPath}",
            $"Launcher Exists:  {File.Exists(_settings.LauncherPath)}",
            $"Pack URL:         {_settings.PackUrl}",
            "",
            "--- Source ---",
            $"Problem Area:     {GetProblemArea()}",
            $"Last Checked:     {StringHelper.FormatTime(_diagnostics.LastSourceCheckAt)}",
            $"Source URL:       {StringHelper.BlankOrValue(_diagnostics.LastSourceUrl)}",
            $"Online:           {StringHelper.FormatBool(_diagnostics.LastSourceOnline)}",
            $"HTTP Status:      {_diagnostics.LastSourceStatusCode?.ToString() ?? "(none)"}",
            $"Pack:             {StringHelper.BlankOrValue(_diagnostics.LastSourcePackName)}",
            $"Minecraft:        {StringHelper.BlankOrValue(_diagnostics.LastSourceMinecraftVersion)}",
            $"Loader:           {StringHelper.BlankOrValue(_diagnostics.LastSourceLoader)}",
            $"Required Mods:    {_diagnostics.LastSourceModCount?.ToString() ?? "(unknown)"}",
            $"Other Files:      {_diagnostics.LastSourceOtherFileCount?.ToString() ?? "(unknown)"}",
            $"Source Error:     {StringHelper.BlankOrValue(_diagnostics.LastSourceError)}",
            "",
            "--- Last Scan ---",
            $"Scan Time:        {StringHelper.FormatTime(_diagnostics.LastScanAt)}",
            $"Scan Succeeded:   {StringHelper.FormatBool(_diagnostics.LastScanSucceeded)}",
            $"Scan HTTP Status: {_diagnostics.LastScanHttpStatusCode?.ToString() ?? "(none)"}",
            $"Required Mods:    {_diagnostics.LastRequiredMods?.ToString() ?? "(unknown)"}",
            $"Installed Mods:   {_diagnostics.LastInstalledMods?.ToString() ?? "(unknown)"}",
            $"Missing Mods:     {_diagnostics.LastMissingMods?.ToString() ?? "(unknown)"}",
            $"Outdated Mods:    {_diagnostics.LastOutdatedMods?.ToString() ?? "(unknown)"}",
            $"Extra Mods:       {_diagnostics.LastExtraMods?.ToString() ?? "(unknown)"}",
            $"Scan Error:       {StringHelper.BlankOrValue(_diagnostics.LastScanError)}",
            "",
            "--- Java ---",
            $"Java Check:       {javaVersion}",
            "",
            "--- Last Run ---",
            $"Command:          {LastCommand}",
            $"Exit Code:        {LastExitCode?.ToString() ?? "(none)"}",
            $"Update Time:      {StringHelper.FormatTime(_diagnostics.LastUpdateAt)}",
            $"Update Succeeded: {StringHelper.FormatBool(_diagnostics.LastUpdateSucceeded)}",
            "",
            "--- Full Log ---",
            _logger.GetFullLog(),
            "",
            "=== End of Report ==="
        );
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
