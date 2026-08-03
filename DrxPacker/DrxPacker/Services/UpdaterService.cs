using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DrxPacker.Helpers;
using DrxPacker.Models;

namespace DrxPacker.Services;

public sealed class UpdaterService : IUpdaterService
{
    private readonly AppSettings _settings;
    private readonly ILogger _logger;
    private readonly DiagnosticsState _diagnostics;
    private const int RequiredJavaMajorVersion = 21;
    private const int MaximumRuntimeSearchDepth = 6;
    private const int MaximumRuntimeDirectories = 2500;

    private sealed record JavaCandidate(string ExecutablePath, string Source, int Priority);
    private sealed record JavaResolution(
        string ExecutablePath,
        string Source,
        string Version,
        int MajorVersion,
        bool Is64Bit,
        int Priority
    );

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

        var java = ResolveJavaExecutable();
        if (java is null)
        {
            _logger.Log("ERROR: A compatible 64-bit Java 21+ runtime was not found.");
            _logger.Log("Choose java.exe in Settings, or let DRX Packer reuse Java from your Minecraft launcher.");
            LastExitCode = -1;
            _diagnostics.LastUpdateAt = DateTimeOffset.Now;
            _diagnostics.LastUpdateSucceeded = false;
            return false;
        }

        var args = $"-jar \"{jarPath}\" \"{_settings.PackUrl}\"";
        LastCommand = $"{QuoteCommand(java.ExecutablePath)} {args}";
        _logger.Log($"Running: {LastCommand}");
        _logger.Log($"Java: {java.Version}, {(java.Is64Bit ? "64-bit" : "unknown architecture")} at {java.ExecutablePath} ({java.Source})");
        _logger.Log($"Working directory: {_settings.MinecraftDir}");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = java.ExecutablePath,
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
            _logger.Log("Java was found, but the updater could not start it. Check the Java path above.");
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
            $"Manual Java Path:{(string.IsNullOrWhiteSpace(_settings.JavaPath) ? " (automatic)" : $" {_settings.JavaPath}")}",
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

    private string GetJavaVersion()
    {
        var java = ResolveJavaExecutable();
        return java is null
            ? $"Compatible 64-bit Java {RequiredJavaMajorVersion}+ not found"
            : $"Java {java.Version}, {(java.Is64Bit ? "64-bit" : "unknown architecture")} ({java.ExecutablePath}, {java.Source})";
    }

    private JavaResolution? ResolveJavaExecutable()
    {
        var compatible = new List<JavaResolution>();

        foreach (var candidate in GetJavaCandidates())
        {
            if (!TryInspectJava(candidate, out var resolution))
                continue;

            if (resolution.MajorVersion < RequiredJavaMajorVersion || !resolution.Is64Bit)
            {
                _logger.Log(
                    $"Skipping incompatible Java {resolution.Version} at {resolution.ExecutablePath} " +
                    $"({(resolution.Is64Bit ? "64-bit" : "non-64-bit or unknown architecture")})."
                );
                continue;
            }

            compatible.Add(resolution);
        }

        return compatible
            .OrderBy(java => string.Equals(java.Source, "Manual setting", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(java => java.MajorVersion == RequiredJavaMajorVersion ? 0 : 1)
            .ThenBy(java => java.Priority)
            .ThenBy(java => java.MajorVersion)
            .FirstOrDefault();
    }

    private IEnumerable<JavaCandidate> GetJavaCandidates()
    {
        var candidates = new List<JavaCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var priority = 0;

        void AddExecutable(string? path, string source, bool normalize = true)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            var executable = normalize ? NormalizeJavaExecutable(path) : path;
            if (string.IsNullOrWhiteSpace(executable) || !seen.Add(executable))
                return;

            candidates.Add(new JavaCandidate(executable, source, priority++));
        }

        void AddRuntimeRoot(string? root, string source)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return;

            foreach (var executable in FindJavaExecutables(root))
                AddExecutable(executable, source);
        }

        AddExecutable(_settings.JavaPath, "Manual setting");

        foreach (var (configPath, source) in GetLauncherJavaConfigFiles())
        {
            foreach (var configuredPath in ReadJavaPaths(configPath))
                AddExecutable(configuredPath, source);
        }

        if (!string.IsNullOrWhiteSpace(_settings.MinecraftDir))
        {
            AddRuntimeRoot(Path.Combine(_settings.MinecraftDir, "runtime"), "Minecraft runtime");
            AddRuntimeRoot(Path.Combine(_settings.MinecraftDir, "java"), "Minecraft Java folder");
            AddRuntimeRoot(Path.Combine(_settings.MinecraftDir, "jre"), "Minecraft JRE folder");

            var instanceDir = Directory.GetParent(_settings.MinecraftDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(instanceDir))
            {
                AddRuntimeRoot(Path.Combine(instanceDir, "runtime"), "Instance runtime");
                AddRuntimeRoot(Path.Combine(instanceDir, "java"), "Instance Java folder");

                var instancesDir = Directory.GetParent(instanceDir)?.FullName;
                var launcherRoot = !string.IsNullOrWhiteSpace(instancesDir)
                    && string.Equals(Path.GetFileName(instancesDir), "instances", StringComparison.OrdinalIgnoreCase)
                        ? Directory.GetParent(instancesDir)?.FullName
                        : null;

                if (!string.IsNullOrWhiteSpace(launcherRoot))
                {
                    AddRuntimeRoot(Path.Combine(launcherRoot, "java"), "Launcher-managed Java folder");
                    AddRuntimeRoot(Path.Combine(launcherRoot, "runtime"), "Launcher-managed runtime folder");
                    AddRuntimeRoot(Path.Combine(launcherRoot, "jre"), "Launcher-managed JRE folder");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(_settings.LauncherPath))
        {
            var launcherDir = Path.GetDirectoryName(_settings.LauncherPath);
            if (!string.IsNullOrWhiteSpace(launcherDir))
            {
                AddRuntimeRoot(Path.Combine(launcherDir, "runtime"), "Runtime beside launcher");
                AddRuntimeRoot(Path.Combine(launcherDir, "java"), "Java beside launcher");
                AddRuntimeRoot(Path.Combine(launcherDir, "jre"), "JRE beside launcher");
            }
        }

        AddKnownLauncherRuntimeRoots(AddRuntimeRoot);

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome))
            AddExecutable(Path.Combine(Environment.ExpandEnvironmentVariables(javaHome), "bin", JavaExecutableName()), "JAVA_HOME");

        AddExecutable("java", "PATH", normalize: false);

        foreach (var (root, source) in GetProgramFilesJavaRoots())
            AddRuntimeRoot(root, source);

        return candidates;
    }

    private IEnumerable<(string Path, string Source)> GetLauncherJavaConfigFiles()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(_settings.MinecraftDir))
        {
            var instanceDir = Directory.GetParent(_settings.MinecraftDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(instanceDir))
            {
                var instanceConfig = Path.Combine(instanceDir, "instance.cfg");
                if (File.Exists(instanceConfig) && seen.Add(instanceConfig))
                    yield return (instanceConfig, "Launcher instance configuration");

                var current = new DirectoryInfo(instanceDir);
                for (var depth = 0; depth < 4 && current is not null; depth++, current = current.Parent)
                {
                    var prismConfig = Path.Combine(current.FullName, "prismlauncher.cfg");
                    if (File.Exists(prismConfig) && seen.Add(prismConfig))
                        yield return (prismConfig, "PrismLauncher global configuration");
                }
            }
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
        {
            var prismConfig = Path.Combine(appData, "PrismLauncher", "prismlauncher.cfg");
            if (File.Exists(prismConfig) && seen.Add(prismConfig))
                yield return (prismConfig, "PrismLauncher global configuration");
        }
    }

    private static IEnumerable<string> ReadJavaPaths(string configPath)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(configPath);
        }
        catch
        {
            yield break;
        }

        foreach (var line in lines)
        {
            var separator = line.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = line[..separator].Trim();
            if (!string.Equals(key, "JavaPath", StringComparison.OrdinalIgnoreCase))
                continue;

            var value = line[(separator + 1)..].Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(value))
                yield return value;
        }
    }

    private static void AddKnownLauncherRuntimeRoots(Action<string?, string> addRuntimeRoot)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            return;

        addRuntimeRoot(Path.Combine(appData, "PrismLauncher", "java"), "PrismLauncher managed Java");
        addRuntimeRoot(Path.Combine(appData, ".minecraft", "runtime"), "Minecraft/TLauncher runtime");
        addRuntimeRoot(Path.Combine(appData, ".tlauncher", "legacy", "Minecraft", "runtime"), "Legacy Launcher runtime");
        addRuntimeRoot(Path.Combine(appData, ".tlauncher", "legacy", "Minecraft", "game", "runtime"), "Legacy Launcher game runtime");
    }

    private static IEnumerable<(string Path, string Source)> GetProgramFilesJavaRoots()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var vendorDirs = new[]
        {
            "Java",
            "Eclipse Adoptium",
            "Microsoft",
            "Zulu",
            "BellSoft",
            "Semeru",
            "Amazon Corretto"
        };

        foreach (var baseDir in new[] { programFiles, programFilesX86 })
        {
            if (string.IsNullOrWhiteSpace(baseDir))
                continue;

            foreach (var vendorDir in vendorDirs)
            {
                var root = Path.Combine(baseDir, vendorDir);
                if (Directory.Exists(root))
                    yield return (root, "Program Files Java installation");
            }
        }
    }

    private static IEnumerable<string> FindJavaExecutables(string root)
    {
        var queue = new Queue<(string Path, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        queue.Enqueue((root, 0));

        while (queue.Count > 0 && visited.Count < MaximumRuntimeDirectories)
        {
            var (directory, depth) = queue.Dequeue();
            if (!visited.Add(directory))
                continue;

            var executable = Path.Combine(directory, JavaExecutableName());
            if (File.Exists(executable))
                yield return executable;

            if (depth >= MaximumRuntimeSearchDepth)
                continue;

            foreach (var child in SafeGetDirectories(directory))
                queue.Enqueue((child, depth + 1));
        }
    }

    private static string[] SafeGetDirectories(string root)
    {
        try
        {
            return Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly);
        }
        catch
        {
            return [];
        }
    }

    private static string NormalizeJavaExecutable(string path)
    {
        var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        var fileName = Path.GetFileName(expanded);

        if (string.Equals(fileName, "javaw.exe", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(Path.GetDirectoryName(expanded) ?? string.Empty, "java.exe");

        if (string.Equals(fileName, JavaExecutableName(), StringComparison.OrdinalIgnoreCase))
            return expanded;

        if (Directory.Exists(expanded))
        {
            var directExecutable = Path.Combine(expanded, JavaExecutableName());
            if (File.Exists(directExecutable))
                return directExecutable;

            return Path.Combine(expanded, "bin", JavaExecutableName());
        }

        return expanded;
    }

    private static bool TryInspectJava(JavaCandidate candidate, out JavaResolution resolution)
    {
        resolution = null!;
        var isPathCommand = string.Equals(candidate.ExecutablePath, "java", StringComparison.OrdinalIgnoreCase);
        if (!isPathCommand && !File.Exists(candidate.ExecutablePath))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = candidate.ExecutablePath,
                Arguments = "-XshowSettings:properties -version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return false;

            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(5000))
            {
                try
                {
                    proc.Kill(entireProcessTree: true);
                }
                catch
                {
                }
                return false;
            }

            Task.WaitAll([stdoutTask, stderrTask], 1000);
            var output = stdoutTask.Result + Environment.NewLine + stderrTask.Result;
            var version = ParseJavaVersion(output);
            if (version is null)
                return false;

            var is64Bit = Regex.IsMatch(output, @"sun\.arch\.data\.model\s*=\s*64", RegexOptions.IgnoreCase)
                || Regex.IsMatch(output, @"os\.arch\s*=\s*(amd64|x86_64|aarch64)", RegexOptions.IgnoreCase);

            resolution = new JavaResolution(
                candidate.ExecutablePath,
                candidate.Source,
                version.Value.Version,
                version.Value.Major,
                is64Bit,
                candidate.Priority
            );
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (string Version, int Major)? ParseJavaVersion(string output)
    {
        var propertyMatch = Regex.Match(output, @"java\.version\s*=\s*([^\s]+)", RegexOptions.IgnoreCase);
        var versionText = propertyMatch.Success ? propertyMatch.Groups[1].Value : string.Empty;

        if (string.IsNullOrWhiteSpace(versionText))
        {
            var versionMatch = Regex.Match(output, "version\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
            if (versionMatch.Success)
                versionText = versionMatch.Groups[1].Value;
        }

        if (string.IsNullOrWhiteSpace(versionText))
            return null;

        var parts = versionText.Split(new[] { '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !int.TryParse(parts[0], out var major))
            return null;

        if (major == 1 && parts.Length > 1 && int.TryParse(parts[1], out var legacyMajor))
            major = legacyMajor;

        return (versionText, major);
    }

    private static string JavaExecutableName()
    {
        return OperatingSystem.IsWindows() ? "java.exe" : "java";
    }

    private static string QuoteCommand(string executablePath)
    {
        return executablePath.Contains(' ') ? $"\"{executablePath}\"" : executablePath;
    }
}
