namespace DrxPacker.Services;

public sealed class Logger : ILogger
{
    private readonly System.Windows.Controls.TextBox _logBox;
    private readonly List<string> _lines = new();
    private readonly object _lock = new();

    public Logger(System.Windows.Controls.TextBox logBox)
    {
        _logBox = logBox;
    }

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

    public string GetFullLog()
    {
        lock (_lock)
        {
            return string.Join(Environment.NewLine, _lines);
        }
    }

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
