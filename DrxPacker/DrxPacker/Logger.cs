namespace DrxPacker;

/// <summary>
/// Simple timestamped logger that writes to a TextBox control.
/// Thread-safe — marshals writes onto the UI thread.
/// </summary>
public sealed class Logger
{
    private readonly System.Windows.Controls.TextBox _logBox;
    private readonly List<string> _lines = new();
    private readonly object _lock = new();

    public Logger(System.Windows.Controls.TextBox logBox)
    {
        _logBox = logBox;
    }

    /// <summary>
    /// Append a timestamped line to the log.
    /// </summary>
    public void Log(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";

        lock (_lock)
        {
            _lines.Add(line);
        }

        if (_logBox.Dispatcher.CheckAccess()) AppendToBox(line);
        else _logBox.Dispatcher.Invoke(() => AppendToBox(line));
    }

    /// <summary>
    /// Return the full log text for debug export.
    /// </summary>
    public string GetFullLog()
    {
        lock (_lock)
        {
            return string.Join(Environment.NewLine, _lines);
        }
    }

    /// <summary>
    /// Clear all log content.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            _lines.Clear();
        }

        if (_logBox.Dispatcher.CheckAccess()) _logBox.Clear();
        else _logBox.Dispatcher.Invoke(() => _logBox.Clear());
    }

    private void AppendToBox(string line)
    {
        _logBox.AppendText(line + Environment.NewLine);
    }
}
