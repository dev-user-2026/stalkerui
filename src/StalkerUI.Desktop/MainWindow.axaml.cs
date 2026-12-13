using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;

namespace StalkerUI;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm = new();
    OverlayWindow? _overlay;
    // Unter Linux/X11 übernimmt der Fenstermanager Position/Größe des Overlays oft erst nach dem Anzeigen
    // (und das Hauptfenster meldet seine Position erst nach dem ersten Verschieben richtig):
    // deshalb wird das Overlay nach dem Start einige Sekunden lang nachsynchronisiert.
    readonly DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly DispatcherTimer _savePlacementTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool _windowOpened, _allowClose;
    int _syncTicks;

    public MainWindow()
    {
        InitializeComponent();
        RestoreWindowPlacement();
        DataContext = _vm;
        _vm.ExitRequested += async () =>
        {
            if (_vm.ModalDialogOpen) return;
            _vm.ModalDialogOpen = true;
            try
            {
                if (await MobileDialogs.ConfirmAsync(this, Loc.T("menu_quit"), Loc.T("quit_confirm_msg")))
                {
                    _allowClose = true;
                    Close();
                }
            }
            finally
            {
                _vm.ModalDialogOpen = false;
                Activate();
                if (_overlay != null) SyncOverlay(force: true);
            }
        };
        _savePlacementTimer.Tick += (_, _) => { _savePlacementTimer.Stop(); if (_windowOpened) SaveWindowPlacement(); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                _vm.IsFullScreen = WindowState == Avalonia.Controls.WindowState.FullScreen;
                if (_windowOpened) { TrackNormalPlacement(); _savePlacementTimer.Stop(); _savePlacementTimer.Start(); }
            }
            if (e.Property == BoundsProperty && Bounds.Height > 100)
            {
                _vm.ViewportHeight = Bounds.Height;
                if (_windowOpened) { TrackNormalPlacement(); _savePlacementTimer.Stop(); _savePlacementTimer.Start(); }
            }
        };

                _vm.SatImportDialogRequested += async () =>
        {
            var dlg = new Avalonia.Controls.Window
            {
                Title = Loc.T("dlg_sat_title"),
                Width = 480, CanResize = false,
                WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner,
                Background = Avalonia.Media.SolidColorBrush.Parse("#FF162036"),
                Foreground = Avalonia.Media.Brushes.White
            };
            var ipBox = new Avalonia.Controls.TextBox { Text = _vm.Settings.SatIp, Watermark = Loc.T("wm_ip") };
            var userBox = new Avalonia.Controls.TextBox { Text = string.IsNullOrEmpty(_vm.Settings.SatUser) ? "root" : _vm.Settings.SatUser, Watermark = "root" };
            var passBox = new Avalonia.Controls.TextBox { Text = _vm.Settings.SatPass, PasswordChar = '*', Watermark = Loc.T("wm_pass") };

            var formGrid = new Avalonia.Controls.Grid
            {
                ColumnDefinitions = new Avalonia.Controls.ColumnDefinitions("Auto,12,*"),
                RowDefinitions = new Avalonia.Controls.RowDefinitions("Auto,10,Auto,10,Auto")
            };
            void AddField(int row, string caption, Avalonia.Controls.Control ctrl)
            {
                var lbl = new Avalonia.Controls.TextBlock
                {
                    Text = caption,
                    FontSize = 14,
                    Foreground = Avalonia.Media.SolidColorBrush.Parse("#FF9DB7E0"),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                };
                Avalonia.Controls.Grid.SetRow(lbl, row); Avalonia.Controls.Grid.SetColumn(lbl, 0);
                Avalonia.Controls.Grid.SetRow(ctrl, row); Avalonia.Controls.Grid.SetColumn(ctrl, 2);
                formGrid.Children.Add(lbl); formGrid.Children.Add(ctrl);
            }
            AddField(0, Loc.T("lbl_ip"), ipBox);
            AddField(2, Loc.T("lbl_user"), userBox);
            AddField(4, "Passwort:", passBox);

            var statusLbl = new Avalonia.Controls.TextBlock
            {
                Text = Loc.T("lbl_ready"),
                FontSize = 13,
                Foreground = Avalonia.Media.SolidColorBrush.Parse("#FF9DB7E0"),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            };
            var statusBorder = new Avalonia.Controls.Border
            {
                Background = Avalonia.Media.SolidColorBrush.Parse("#FF0F172A"),
                BorderBrush = Avalonia.Media.SolidColorBrush.Parse("#FF334155"),
                BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(6),
                Padding = new Avalonia.Thickness(12, 8),
                Child = statusLbl
            };

            var missingBtn = new Avalonia.Controls.Button { Content = Loc.T("btn_show_missing"), IsVisible = false, Padding = new Avalonia.Thickness(12, 6) };
            missingBtn.Click += (_, _) =>
            {
                if (!string.IsNullOrEmpty(_vm.LastMissingSatReportPath) && System.IO.File.Exists(_vm.LastMissingSatReportPath))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{_vm.LastMissingSatReportPath}\"") { UseShellExecute = true });
            };
            var closeBtn = new Avalonia.Controls.Button { Content = Loc.T("btn_close"), Padding = new Avalonia.Thickness(12, 6) };
            closeBtn.Click += (_, _) => dlg.Close();
            var btn = new Avalonia.Controls.Button { Content = Loc.T("btn_import"), Padding = new Avalonia.Thickness(16, 6) };
            btn.Click += async (_, _) =>
            {
                btn.IsEnabled = false; closeBtn.IsEnabled = false; missingBtn.IsVisible = false;
                try
                {
                    statusLbl.Text = await _vm.ImportOpenAtvBouquetsAsync(
                        ipBox.Text ?? "", userBox.Text ?? "root", passBox.Text ?? "",
                        msg => Dispatcher.UIThread.Post(() => statusLbl.Text = msg));
                    missingBtn.IsVisible = _vm.LastMissingSatCount > 0;
                }
                catch (Exception ex) { statusLbl.Text = "Fehler: " + ex.Message; }
                finally { btn.IsEnabled = true; closeBtn.IsEnabled = true; }
            };
            var btnRow = new Avalonia.Controls.StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                Spacing = 8,
                Children = { missingBtn, closeBtn, btn }
            };
            var body = new Avalonia.Controls.StackPanel
            {
                Margin = new Avalonia.Thickness(18, 16, 18, 18),
                Spacing = 14,
                Children = { formGrid, btnRow, statusBorder }
            };
            DialogChrome.Apply(dlg, Loc.T("dlg_sat_title"), body);
            _vm.ModalDialogOpen = true;
            var tcs = new TaskCompletionSource();
            dlg.Closed += (_, _) => { _vm.ModalDialogOpen = false; _vm.ReopenMainMenu(); if (_overlay != null && _overlay.IsVisible) { SyncOverlay(force: true); _overlay.Activate(); } tcs.TrySetResult(); };
            dlg.Show(this);
            await tcs.Task;
        };
        _vm.MergeModalWorkRequested += async work =>
        {
            _vm.ModalDialogOpen = true;
            var dlg = new Window
            {
                Title = _vm.MergeProgressTitle,
                Width = 560,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Avalonia.Media.SolidColorBrush.Parse("#FF162036"),
                Foreground = Avalonia.Media.Brushes.White
            };
            var lbl = new TextBlock
            {
                Text = _vm.MergeProgressText,
                FontSize = 14,
                Foreground = Avalonia.Media.SolidColorBrush.Parse("#FFC8D4EA"),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            };
            var bar = new ProgressBar
            {
                Minimum = 0,
                Maximum = Math.Max(1, _vm.MergeProgressMax),
                Value = _vm.MergeProgressValue,
                Height = 12,
                Foreground = Avalonia.Media.SolidColorBrush.Parse("#FF3B82F6"),
                Background = Avalonia.Media.SolidColorBrush.Parse("#30FFFFFF")
            };
            void OnProp(object? s, System.ComponentModel.PropertyChangedEventArgs pe)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (pe.PropertyName == nameof(MainViewModel.MergeProgressText)) lbl.Text = _vm.MergeProgressText;
                    else if (pe.PropertyName == nameof(MainViewModel.MergeProgressMax)) bar.Maximum = Math.Max(1, _vm.MergeProgressMax);
                    else if (pe.PropertyName == nameof(MainViewModel.MergeProgressValue)) bar.Value = _vm.MergeProgressValue;
                });
            }
            _vm.PropertyChanged += OnProp;
            dlg.Opened += async (_, _) =>
            {
                try { await work(); }
                finally { Dispatcher.UIThread.Post(() => { try { dlg.Close(); } catch { } }); }
            };
            try
            {
                DialogChrome.Apply(dlg, _vm.MergeProgressTitle, new StackPanel
                {
                    Margin = new Avalonia.Thickness(20),
                    Spacing = 14,
                    Children = { lbl, bar }
                }, showClose: _vm.MergeCanCancel);
                await dlg.ShowDialog(this);
            }
            finally
            {
                _vm.MergeProgressVisible = false;
                _vm.PropertyChanged -= OnProp;
                _vm.ModalDialogOpen = false;
                if (_overlay != null && _overlay.IsVisible) { SyncOverlay(force: true); _overlay.Activate(); }
            }
        };
        _vm.CentralPlaylistRequested += () => _ = RunModalWithOverlayAsync(async () =>
        {
            var p = await AvaloniaFilePicker.PickFilePathAsync(this, Loc.T("dlg_central_m3u"), File.Exists(AppPaths.PlaylistFile) ? AppPaths.PlaylistFile : AppPaths.DataDirectory, "*.m3u", "*.m3u8");
            if (!string.IsNullOrEmpty(p) && Playlist.Parse(File.ReadAllText(p)).Count > 0)
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                File.Copy(p, AppPaths.PlaylistFile, true);
                await _vm.ReloadChannelListsAsync();
            }
        }, reopenMenu: true);
        _vm.AddLanguageRequested += () => _ = RunModalWithOverlayAsync(async () =>
        {
            var lang = await LanguageAddDialog.ShowAsync(this);
            if (lang != null) { _vm.Settings.Language = lang.Iso2; _vm.Settings.Save(); Loc.SetLanguage(lang.Iso2); }
        }, reopenMenu: true);
        _vm.RemoteLearnRequested += () => _ = RunModalWithOverlayAsync(() => RemoteLearnDialog.ShowAsync(this), reopenMenu: true);
        _vm.PortalManagerRequested += () =>
        {
            var prevUrl = _vm.Settings.PortalUrl;
            _ = RunModalWithOverlayAsync(async () =>
            {
                await PortalManagerDialog.ShowAsync(this, _vm);
                if (_vm.Settings.PortalUrl == prevUrl) _vm.ReopenMainMenu();
            }, reopenMenu: false);
        };
        _vm.ConnectionDialogRequested += async settings =>
        {
            // Overlay ausblenden, sonst könnte es den modalen Dialog verdecken
            _overlay?.Hide();
            var dialog = new ConnectionDialog(settings);
            var result = await dialog.ShowDialog<ConnectionSettings?>(this);
            if (_overlay != null)
            {
                _overlay.Show(this);
                SyncOverlay(force: true);
                _overlay.Topmost = true;
                _overlay.Topmost = false;
                _overlay.Activate();
            }
            if (result != null) { await Task.Delay(80); await _vm.ApplySettingsAsync(result); }
        };

        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble);
        // Klicks, die im Hauptfenster statt im Overlay ankommen (z. B. Debian/X11, wenn das Overlay keine
        // Mauseingaben bekommt): dieselben Aktionen wie im Overlay – Klick = Kanalliste, Doppelklick = Vollbild,
        // Rechtsklick = Info/EPG, Mittelklick = Menü (jeweils im TV-Bild)
        PointerPressed += (_, e) =>
        {
            if (_vm.ModalDialogOpen || e.Source is TextBox) return;
            if (_vm.Mode == UiMode.Menu || _vm.FavMoveMode) { e.Handled = true; return; }
            if (_vm.Mode != UiMode.Tv) { if (e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed) _vm.CloseCurrentView(); e.Handled = true; return; }
            _vm.NotifyMouseActivity();
            var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;

            if (kind == PointerUpdateKind.MiddleButtonPressed) _vm.ToggleMenu();
            else if (kind == PointerUpdateKind.LeftButtonPressed) _overlay?.BackgroundLeftClick(e.ClickCount);
            else if (kind == PointerUpdateKind.RightButtonPressed) _overlay?.RightClick();
            else return;

            e.Handled = true;
        };
        PointerMoved += (_, _) => { _vm.NotifyMouseActivity(); FocusOnMouseHover(); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                bool expanded = WindowState is WindowState.FullScreen or WindowState.Maximized;
                _overlay?.SetFullscreen(expanded);
                SyncOverlay(force: true);
                _overlay?.InvalidateVisual();
                Dispatcher.UIThread.Post(() =>
                {
                    bool nowExpanded = WindowState is WindowState.FullScreen or WindowState.Maximized;
                    _overlay?.SetFullscreen(nowExpanded);
                    SyncOverlay(force: true);
                    _overlay?.InvalidateVisual();
                }, DispatcherPriority.Render);
            }
        };
        PointerWheelChanged += (_, e) =>
        {
            _vm.WheelVolume(e.Delta.Y);   // Ereignisse im Hauptfenster liegen außerhalb der Oberfläche
            e.Handled = true;
        };
        PositionChanged += (_, _) => { TrackNormalPlacement(); SyncOverlay(); if (_windowOpened) { _savePlacementTimer.Stop(); _savePlacementTimer.Start(); } };
        Activated += (_, _) => { SyncOverlay(); if (_windowOpened && !_vm.ModalDialogOpen && _overlay != null && _overlay.IsVisible && !_overlay.IsActive) if (_overlay != null && _overlay.IsVisible) { SyncOverlay(force: true); _overlay.Activate(); } };
        RootGrid.LayoutUpdated += (_, _) => SyncOverlay();

        Opened += async (_, _) =>
        {
            ApplySavedWindowState();
            _windowOpened = true;
            _openedUtc = DateTime.UtcNow;
            AttachVideo();
            ShowOverlay();
            Focus();
            await _vm.StartAsync();
        };
        Closing += async (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                if (_vm.ModalDialogOpen) return;
                _vm.ModalDialogOpen = true;
                try
                {
                    if (await MobileDialogs.ConfirmAsync(this, Loc.T("menu_quit"), Loc.T("quit_confirm_msg")))
                    {
                        _allowClose = true;
                        SaveWindowPlacement();
                        Close();
                    }
                }
                finally
                {
                    _vm.ModalDialogOpen = false;
                    if (!_allowClose)
                    {
                        Activate();
                        if (_overlay != null) SyncOverlay(force: true);
                    }
                }
                return;
            }
            SaveWindowPlacement();
        };
        Closed += (_, _) => _vm.Dispose();
    }

    async Task RunModalWithOverlayAsync(Func<Task> modalAction, bool reopenMenu = false)
    {
        _vm.ModalDialogOpen = true;
        _overlay?.Hide();
        try
        {
            await modalAction();
        }
        finally
        {
            _vm.ModalDialogOpen = false;
            if (reopenMenu) _vm.ReopenMainMenu();
            if (_overlay != null)
            {
                _overlay.Show(this);
                SyncOverlay(force: true);
                _overlay.Topmost = true;
                _overlay.Topmost = false;
                _overlay.Activate();
                _overlay.Focus();
            }
            else
            {
                Activate();
                Focus();
            }
        }
    }

    /// <summary>Legt den VideoView an; bei einem Fehler läuft die App ohne Videobild weiter (error.log).</summary>
    void AttachVideo()
    {
        // libmpv: eigenes OpenGL-Control (kein natives Fenster)
        if (_vm.Video is MpvPlayer mpv)
        {
            Control? mpvView = null;
            try
            {
                mpvView = new MpvVideoView(mpv);
                RootGrid.Children.Insert(1, mpvView);
            }
            catch (Exception ex)
            {
                AppLog.Write(ex);
                try { if (mpvView != null) RootGrid.Children.Remove(mpvView); }
                catch (Exception ex2) { AppLog.Write(ex2); }
                _vm.DisableVideo($"{ex.GetBaseException().Message} ({Loc.T("see_log", AppLog.FilePath)})");
            }
            return;
        }

        var player = _vm.MediaPlayer;
        if (player == null) return;          // Video-Player nicht verfügbar

        VideoView? view = null;
        try
        {
            view = new VideoView { MediaPlayer = player };
            RootGrid.Children.Insert(1, view);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            try { if (view != null) RootGrid.Children.Remove(view); }
            catch (Exception ex2) { AppLog.Write(ex2); }
            _vm.DisableVideo($"{ex.GetBaseException().Message} ({Loc.T("see_log", AppLog.FilePath)})");
        }
    }

    void ShowOverlay()
    {
        _overlay = new OverlayWindow(_vm);
        _overlay.AddHandler(PointerMovedEvent, (_, _) => FocusOnMouseHover(), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _overlay.AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble);
        _overlay.ToggleFullscreenRequested += ToggleFullscreen;
        _overlay.Opened += (_, _) => SyncOverlay(force: true);   // erst jetzt ist das Fenster beim Fenstermanager angemeldet

        _syncTimer.Tick += (_, _) =>
        {
            SyncOverlay();
            if (!OperatingSystem.IsLinux() && ++_syncTicks >= 20) _syncTimer.Stop();   // Windows: ca. 5 s; Linux: dauerhaft
        };

        SyncOverlay(force: true);
        _overlay.Show(this);
        SyncOverlay(force: true);
        _overlay.SetFullscreen(WindowState == WindowState.FullScreen);

        _syncTicks = 0;
        _syncTimer.Start();
    }

    /// <summary>Hält das Overlay-Fenster deckungsgleich über dem Videobereich.</summary>
    void SyncOverlay(bool force = false)
    {
        if (_overlay == null) return;

        var size = RootGrid.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) return;

        // Unter X11 (Cinnamon/Muffin) ist die von Avalonia gemeldete Fensterposition bis zum ersten Verschieben
        // oft veraltet -> echte Position direkt vom X-Server lesen
        PixelPoint origin;
        if (!TryGetX11Origin(out origin))
            origin = RootGrid.PointToScreen(new Point(0, 0));

        // Mit dem tatsächlichen Zustand des Overlays vergleichen, nicht mit dem zuletzt gesetzten Wert:
        // ein vom Fenstermanager ignorierter Wert würde sonst nie erneut gesetzt.
        var pos = _overlay.Position;
        if (force || Math.Abs(pos.X - origin.X) > 1 || Math.Abs(pos.Y - origin.Y) > 1)
            _overlay.Position = origin;

        var client = _overlay.ClientSize;
        if (force || Math.Abs(client.Width - size.Width) > 1 || Math.Abs(client.Height - size.Height) > 1)
        {
            _overlay.Width = size.Width;
            _overlay.Height = size.Height;
        }
    }

    bool TryGetX11Origin(out PixelPoint origin)
    {
        origin = default;
        if (!OperatingSystem.IsLinux()) return false;

        var handle = TryGetPlatformHandle();
        return handle != null && handle.HandleDescriptor == "XID"
            && X11Native.TryGetClientOrigin(handle.Handle, out origin);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    DateTime _lastHoverFocusUtc = DateTime.MinValue;

    void FocusOnMouseHover()
    {
        bool targetActive = (_overlay != null && _overlay.IsVisible) ? _overlay.IsActive : IsActive; if (_vm.ModalDialogOpen || targetActive || !IsVisible) return;
        var now = DateTime.UtcNow;
        if ((now - _lastHoverFocusUtc).TotalMilliseconds < 300) return;
        _lastHoverFocusUtc = now;

        Window targetWin = (_overlay != null && _overlay.IsVisible) ? _overlay : this;
        if (OperatingSystem.IsWindows() && targetWin.TryGetPlatformHandle()?.Handle is { } h && h != IntPtr.Zero)
        {
            var fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, IntPtr.Zero) : 0;
            uint curThread = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != curThread && AttachThreadInput(curThread, fgThread, true);
            try
            {
                BringWindowToTop(h);
                SetForegroundWindow(h);
            }
            finally
            {
                if (attached) AttachThreadInput(curThread, fgThread, false);
            }
            var fw = new FLASHWINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FLASHWINFO>(), hwnd = h, dwFlags = 0, uCount = 0, dwTimeout = 0 };
            FlashWindowEx(ref fw);
        }
        targetWin.Activate();
        targetWin.Focus();
    }

    void ToggleFullscreen() =>
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

    DateTime _openedUtc = DateTime.MinValue;
    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F12)
        {
SnapshotHelper.SaveSnapshot(RootGrid, _overlay is { IsVisible: true, Content: Visual v } ? v : null);
            e.Handled = true;
            return;
        }
        if (_vm.ModalDialogOpen || e.Source is TextBox) return;
        if (e.Key == Key.F11)
            ToggleFullscreen();
        else
            _vm.OnKey(e.Key, e.KeyModifiers, e.PhysicalKey);
        e.Handled = true;
    }
    PixelPoint? _lastNormalPos;
    Size? _lastNormalSize;

    void TrackNormalPlacement()
    {
        if (WindowState == WindowState.Normal)
        {
            _lastNormalPos = Position;
            if (Bounds.Width >= 800 && Bounds.Height >= 500)
                _lastNormalSize = Bounds.Size;
        }
    }

    void RestoreWindowPlacement()
    {
        var s = ConnectionSettings.Load();
        if (s.WindowWidth >= 800) Width = s.WindowWidth;
        if (s.WindowHeight >= 500) Height = s.WindowHeight;
        if (s.WindowX is int x && s.WindowY is int y)
        {
            var pt = new PixelPoint(x + 40, y + 40);
            var screens = Screens?.All;
            bool onScreen = screens == null || screens.Count == 0 || screens.Any(scr => scr.WorkingArea.Contains(pt) || scr.Bounds.Contains(pt));
            if (onScreen)
            {
                _lastNormalPos = new PixelPoint(x, y);
                Position = _lastNormalPos.Value;
            }
        }
    }

    void ApplySavedWindowState()
    {
        var s = ConnectionSettings.Load();
        if (_lastNormalPos is { } pos) Position = pos;
        if (s.WindowFullScreen) WindowState = WindowState.FullScreen;
        else if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    void SaveWindowPlacement()
    {
        var s = _vm.Settings;
        s.WindowFullScreen = WindowState == WindowState.FullScreen;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            s.WindowX = Position.X;
            s.WindowY = Position.Y;
            if (Bounds.Width >= 800) s.WindowWidth = Bounds.Width;
            if (Bounds.Height >= 500) s.WindowHeight = Bounds.Height;
        }
        else if (_lastNormalPos is { } lp)
        {
            s.WindowX = lp.X;
            s.WindowY = lp.Y;
            if (_lastNormalSize is { } ls) { s.WindowWidth = ls.Width; s.WindowHeight = ls.Height; }
        }
        else
        {
            s.WindowX = Position.X + 40;
            s.WindowY = Position.Y + 40;
        }
        s.Save();
    }
}