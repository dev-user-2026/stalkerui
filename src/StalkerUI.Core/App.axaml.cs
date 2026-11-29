using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace StalkerUI;

public partial class App : Application
{
    /// <summary>Desktop: erzeugt das Hauptfenster (wird von StalkerUI.Desktop gesetzt).</summary>
    public static Func<Window>? MainWindowFactory { get; set; }

    /// <summary>Android (Einzelansicht): erzeugt die Hauptansicht (wird von StalkerUI.Android gesetzt).</summary>
    public static Func<Control>? MainViewFactory { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Fehler aus Layout-/Render-Durchläufen landen im Log (ändert das Verhalten nicht)
        AppLog.Clear();
        Dispatcher.UIThread.UnhandledException += (_, e) => AppLog.Write(e.Exception);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (MainWindowFactory != null) desktop.MainWindow = MainWindowFactory();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            if (MainViewFactory != null) single.MainView = MainViewFactory();
        }
        base.OnFrameworkInitializationCompleted();
        Avalonia.Input.InputElement.KeyDownEvent.AddClassHandler<Avalonia.Controls.TopLevel>((tl, e) => { if (e.Key == Avalonia.Input.Key.F12 && !e.Handled) { e.Handled = true; SnapshotHelper.CaptureTopLevel(tl); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble);
    }
}
