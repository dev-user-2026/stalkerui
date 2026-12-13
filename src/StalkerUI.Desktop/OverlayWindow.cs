using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace StalkerUI;

/// <summary>
/// Transparentes, rahmenloses Fenster, das die Neutrino-Oberfläche (<see cref="OverlayView"/>) trägt. Es gehört dem
/// Hauptfenster (liegt immer darüber) und wird von MainWindow passend über dem Videobild positioniert.
/// (Das native Videobild lässt sich unter Windows/Linux nicht mit Avalonia-Controls überzeichnen.)
/// </summary>
public sealed class OverlayWindow : Window
{
    readonly OverlayView _view;

    /// <summary>Doppelklick ins Videobild.</summary>
    public event Action? ToggleFullscreenRequested
    {
        add => _view.ToggleFullscreenRequested += value;
        remove => _view.ToggleFullscreenRequested -= value;
    }

    public OverlayWindow(MainViewModel vm)
    {
        Title = "StalkerUI Overlay";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        ShowActivated = false;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily("Segoe UI, DejaVu Sans, Arial");
        FontSize = 18;

        _view = new OverlayView(vm);
        var host = new Grid();
        host.Children.Add(_view);
        Content = host;
        DataContext = vm;
    }

    public void ShowInlineModal(Control modal)
    {
        if (Content is Panel host && !host.Children.Contains(modal))
        {
            host.Children.Add(modal);
            modal.Focus();
        }
    }

    public void CloseInlineModal(Control modal)
    {
        if (Content is Panel host)
        {
            host.Children.Remove(modal);
            Focus();
        }
    }

    /// <summary>Wird vom Hauptfenster beim Wechsel des Vollbildmodus aufgerufen.</summary>
    public void SetFullscreen(bool on)
    {
        if (OperatingSystem.IsLinux())
            WindowState = on ? WindowState.FullScreen : WindowState.Normal;   // sonst bleibt es innerhalb der Arbeitsfläche (Panel-Bereich)
        _view.SetFullscreen(on);
    }

    public void RightClick() => _view.RightClick();
    public void BackgroundLeftClick(int clickCount) => _view.BackgroundLeftClick(clickCount);
}
