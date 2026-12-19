using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace StalkerUI;

/// <summary>
/// Hauptansicht für Einzelansicht-Plattformen (Android): Hintergrund, Videobild und die Neutrino-Oberfläche
/// liegen in einem einzigen Fenster übereinander. Die Oberfläche hat eine feste Designgröße (1280×720) und wird
/// per Viewbox auf den Bildschirm skaliert. Bedienung per Touch: Tippen = Kanalliste, lange drücken = Info/EPG,
/// Tastenleiste unten (erscheint bei Berührung) ersetzt die Tastatur.
/// </summary>
public sealed class MobileMainView : UserControl
{
    /// <summary>Die aktuelle Ansicht (für die Zurück-Taste der Activity).</summary>
    public static MobileMainView? Current { get; private set; }

    readonly MainViewModel _vm = new();
    readonly OverlayView _overlay;
    readonly Grid _dialogHost;
    readonly ScrollViewer _dialogScroll;
    bool _started;

    public MobileMainView(Action? exit = null)
    {
        Current = this;
        Focusable = true;
        DataContext = _vm;
        _vm.ExitRequested += async () =>
        {
            if (_vm.ModalDialogOpen) return;
            _vm.ModalDialogOpen = true;
            try
            {
                if (await MobileDialogs.ConfirmAsync(this, Loc.T("menu_quit"), Loc.T("quit_confirm_msg")))
                    exit?.Invoke();
            }
            finally
            {
                _vm.ModalDialogOpen = false;
                Focus();
            }
        };

        var root = new Grid { Background = Brushes.Black };

        // Hintergrund (wie beim Desktop, solange kein Video läuft)
        var backdrop = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#FF1B2A4A"), 0), new GradientStop(Color.Parse("#FF05070D"), 1) },
            },
        };
        var name = new TextBlock { FontSize = 110, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White };
        name.Bind(TextBlock.TextProperty, new Binding("CurrentName"));
        var hint = new TextBlock { FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White };
        hint.Bind(TextBlock.TextProperty, new Binding("BackdropHint"));
        backdrop.Child = new Viewbox
        {
            Stretch = Stretch.Uniform,
            Child = new StackPanel { Width = 1280, Height = 720, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.14, Children = { name, hint } },
        };
        root.Children.Add(backdrop);

        // Videobild (per Software gerendert, damit die Oberfläche direkt darüber liegen kann)
        if (_vm.MediaPlayer is { } player)
        {
            try { root.Children.Add(new SoftwareVideoView(player)); }
            catch (Exception ex)
            {
                AppLog.Write(ex);
                _vm.DisableVideo($"{ex.GetBaseException().Message} ({Loc.T("see_log", AppLog.FilePath)})");
            }
        }

        // Oberfläche in fester Designgröße, auf den Bildschirm skaliert
        _vm.ViewportHeight = 720;
        _overlay = new OverlayView(_vm) { Width = 1280, Height = 720 };
        _overlay.SetTouchMode(true);
        root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _overlay });

        // Verbindungsdialog als Panel über allem
        _dialogScroll = new ScrollViewer { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        _dialogHost = new Grid
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.Parse("#CC000000")),
            Children =
            {
                new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#FF1E2638")),
                    CornerRadius = new CornerRadius(12),
                    Margin = new Thickness(16),
                    MaxWidth = 520,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = _dialogScroll,
                },
            },
        };
        root.Children.Add(_dialogHost);
        Content = root;

        _vm.ConnectionDialogRequested += ShowConnectionDialog;
        WireMobileDialogs();

        // Eingabegerät erkennen: Maus (z. B. Android-PC) = Hover wie am Desktop, Finger/Stift = Schaltflächen immer sichtbar
        void DetectPointer(object? s, PointerEventArgs e) => _overlay.SetTouchMode(e.Pointer.Type != PointerType.Mouse);
        AddHandler(PointerMovedEvent, DetectPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, DetectPointer, RoutingStrategies.Tunnel, handledEventsToo: true);

        // Hardware-Tastatur/Fernbedienung (z. B. Android TV); nicht während der Texteingabe im Dialog
        KeyDown += (_, e) =>
        {
            if (_dialogHost.IsVisible || e.Source is TextBox) return;
            _vm.OnKey(e.Key, e.KeyModifiers, e.PhysicalKey);
            e.Handled = true;
        };

        // Lange drücken = rechte Maustaste (Info, bei Info: EPG)
        AddHandler(Gestures.HoldingEvent, (object? _, HoldingRoutedEventArgs e) =>
        {
            if (e.HoldingState != HoldingState.Started || _dialogHost.IsVisible) return;
            _overlay.RightClick();
            e.Handled = true;
        });

        AttachedToVisualTree += async (_, _) =>
        {
            Focus();
            EnterImmersive();
            if (_started) return;
            _started = true;
            await _vm.StartAsync();
        };
        DetachedFromVisualTree += (_, _) => { if (ReferenceEquals(Current, this)) Current = null; };
    }

    /// <summary>Activity pausiert (Home-Taste, Standby, anderes Fenster): Wiedergabe beenden.</summary>
    public void OnAppPause() => _vm.PausePlayback();

    /// <summary>Activity wieder im Vordergrund: Wiedergabe (samt Ton) neu starten.</summary>
    public void OnAppResume()
    {
        EnterImmersive();
        _vm.ResumePlayback();
    }

    void EnterImmersive()
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets)
            {
                insets.DisplayEdgeToEdgePreference = true;
                insets.IsSystemBarVisible = false;     // Vollbild ohne Status-/Navigationsleiste
            }
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }

    void ShowConnectionDialog(ConnectionSettings settings)
    {
        var view = new ConnectionView(settings);
        view.Finished += async result =>
        {
            _dialogHost.IsVisible = false;
            _dialogScroll.Content = null;
            Focus();
            if (result != null) await _vm.ApplySettingsAsync(result);
        };
        _dialogScroll.Content = view;
        _dialogHost.IsVisible = true;
    }

    /// <summary>Zurück-Taste von Android. <c>true</c> = behandelt; sonst darf die Activity die App schließen.</summary>
    Avalonia.Controls.Control? _activeMobileModal;

    void ShowMobileModal(Avalonia.Controls.Control modal)
    {
        if (Content is Avalonia.Controls.Panel panel)
        {
            CloseMobileModal(reopenMenu: false);
            _activeMobileModal = modal;
            _vm.ModalDialogOpen = true;
            panel.Children.Add(modal);
            modal.Focus();
        }
    }

    void CloseMobileModal(bool reopenMenu = true)
    {
        if (_activeMobileModal != null && Content is Avalonia.Controls.Panel panel)
        {
            panel.Children.Remove(_activeMobileModal);
            _activeMobileModal = null;
        }
        _vm.ModalDialogOpen = false;
        if (reopenMenu) _vm.ReopenMainMenu();
    }

    void WireMobileDialogs()
    {
        _vm.SatImportDialogRequested += () =>
            ShowMobileModal(MobileDialogs.CreateSatImportOverlay(_vm, ShowMobileModal, () => CloseMobileModal(reopenMenu: true)));
        _vm.PortalManagerRequested += () =>
            ShowMobileModal(MobileDialogs.CreatePortalManagerOverlay(_vm, () => CloseMobileModal(reopenMenu: true)));
        _vm.PortalSwitchDialogRequested += () => ShowMobileModal(MobileDialogs.CreatePortalSwitchOverlay(_vm, () => CloseMobileModal(reopenMenu: false)));
        _vm.RemoteLearnRequested += async () => { _vm.ModalDialogOpen = true; try { await RemoteLearnDialog.ShowAsync(this); } catch (Exception ex) { AppLog.Write(ex); } finally { _vm.ModalDialogOpen = false; Focus(); _vm.ReopenMainMenu(); } };
        _vm.GlobalPlaylistImportRequested += async () =>
        {
            _vm.ModalDialogOpen = true;
            try
            {
                var initDir = !string.IsNullOrWhiteSpace(_vm.Settings.LastPlaylistDir) && Directory.Exists(_vm.Settings.LastPlaylistDir) ? _vm.Settings.LastPlaylistDir : null;
                var picked = await AvaloniaFilePicker.PickFilePathAsync(this, Loc.T("dlg_central_m3u"), initDir, "*.m3u", "*.m3u8");
                if (string.IsNullOrEmpty(picked) || !File.Exists(picked)) return;
                var entries = Playlist.Parse(await File.ReadAllTextAsync(picked, System.Text.Encoding.UTF8));
                if (entries.Count == 0) return;
                var dir = Path.GetDirectoryName(picked);
                if (!string.IsNullOrEmpty(dir)) { _vm.Settings.LastPlaylistDir = dir; _vm.Settings.Save(); }
                PortalStore.SaveGlobalPlaylistEntries(entries);
                PortalStore.SetPortalListMode(_vm.Settings, 2);
                await _vm.ReloadChannelListsAsync(forceRebuild: true);
            }
            catch (Exception ex) { AppLog.Write(ex); }
            finally { _vm.ModalDialogOpen = false; Focus(); _vm.ReopenMainMenu(); }
        };
        _vm.AddLanguageRequested += async () =>
        {
            _vm.ModalDialogOpen = true;
            try
            {
                var lang = await LanguageAddDialog.ShowAsync(this);
                if (lang != null)
                {
                    _vm.Settings.Language = lang.Iso2;
                    _vm.Settings.Save();
                    Loc.SetLanguage(lang.Iso2);
                }
            }
            catch (Exception ex) { AppLog.Write(ex); }
            finally
            {
                _vm.ModalDialogOpen = false;
                Focus();
                _vm.ReopenMainMenu();
            }
        };
    }
    public void SendMappedKey(Key k) => _vm.OnKey(k);
    public bool HandleBack()
    {
        if (_activeMobileModal != null) { CloseMobileModal(reopenMenu: true); return true; }
        if (_dialogHost.IsVisible)
        {
            (_dialogScroll.Content as ConnectionView)?.RaiseCancel();
            return true;
        }
        if (_vm.Mode != UiMode.Tv || _vm.NumberPadVisible)
        {
            _vm.OnKey(Key.Escape);
            return true;
        }
        return false;
    }
}
