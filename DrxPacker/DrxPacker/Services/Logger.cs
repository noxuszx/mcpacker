using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WpfScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace DrxPacker.Services;

public sealed class Logger : ILogger
{
    private readonly WpfTextBox _logBox;
    private readonly List<string> _lines = new();
    private readonly object _lock = new();
    private bool _autoScroll = true;

    public Logger(WpfTextBox logBox)
    {
        _logBox = logBox;
        _logBox.PreviewMouseWheel += DisableAutoScroll;
        _logBox.PreviewKeyDown += DisableAutoScrollForNavigation;
        _logBox.PreviewMouseDown += DisableAutoScrollForScrollbar;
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

        if (_logBox.Dispatcher.CheckAccess()) ClearBox();
        else _logBox.Dispatcher.Invoke(ClearBox);
    }


    private void AppendToBox(string line)
    {
        _logBox.AppendText(line + Environment.NewLine);
        if (_autoScroll)
            _logBox.ScrollToEnd();
    }


    private void ClearBox()
    {
        _autoScroll = true;
        _logBox.Clear();
    }



    private void DisableAutoScroll(object sender, MouseWheelEventArgs e)
    {
        _autoScroll = false;
    }

    private void DisableAutoScrollForNavigation(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
            _autoScroll = false;
    }

    private void DisableAutoScrollForScrollbar(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideScrollBar(e.OriginalSource as DependencyObject))
            _autoScroll = false;
    }

    private static bool IsInsideScrollBar(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is WpfScrollBar)
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }
}
