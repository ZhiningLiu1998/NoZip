using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace NoZip.App;

/// <summary>Displays the latest worker report at most ten times a second while the window is visible.</summary>
internal sealed class OperationProgress<T> : IProgress<T>, IDisposable where T : class
{
    private readonly object _gate = new();
    private readonly Window _window;
    private readonly Action<T> _show;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private T? _latest;
    private bool _disposed;

    public OperationProgress(Window window, Action<T> show)
    {
        _window = window;
        _show = show;
        _timer.Tick += Tick;
        _window.PropertyChanged += WindowChanged;
        UpdateActivity();
    }

    public void Report(T value)
    {
        lock (_gate)
        {
            if (!_disposed)
                _latest = value;
        }
    }

    private void Tick(object? sender, EventArgs args)
    {
        if (!_window.IsVisible || _window.WindowState == WindowState.Minimized)
            return;
        T? value;
        lock (_gate)
        {
            if (_disposed)
                return;
            value = _latest;
            _latest = null;
        }
        if (value is not null)
            _show(value);
    }

    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Window.IsVisibleProperty || change.Property == Window.WindowStateProperty)
            UpdateActivity();
    }

    private void UpdateActivity()
    {
        if (_window.IsVisible && _window.WindowState != WindowState.Minimized)
        {
            Tick(null, EventArgs.Empty);
            _timer.Start();
        }
        else
            _timer.Stop();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _latest = null;
        }
        _timer.Stop();
        _timer.Tick -= Tick;
        _window.PropertyChanged -= WindowChanged;
    }
}
