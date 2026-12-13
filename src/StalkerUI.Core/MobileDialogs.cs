using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace StalkerUI;

public static class MobileDialogs
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Action<bool>> BackBinders = new();
    public static void SetBackEnabled(object? host, bool enabled) { if (host != null && BackBinders.TryGetValue(host, out var cb)) cb(enabled); }
    public static Control BuildWindowFrame(string title, Control body, Action close, Func<bool>? canClose = null, Action<Action<bool>>? bindCloseEnabled = null)
    {
        var titleText = new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };

        var closeBtn = new Button
        {
            Focusable = false,
            IsTabStop = false,
            Content = new Viewbox { Width = 18, Height = 18, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M20,11H7.83L13.42,5.41L12,4L4,12L12,20L13.41,18.59L7.83,13H20V11Z"), Fill = Brushes.White, Stretch = Stretch.Uniform } },
            Width = 46,
            Height = 46,
            Padding = new Thickness(0),
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        closeBtn.Click += (_, _) => { if (canClose == null || canClose()) close(); };
        Action<bool> setBack = en => { closeBtn.IsEnabled = en; closeBtn.Opacity = en ? 1.0 : 0.35; if (closeBtn.Content is Control c) c.Opacity = en ? 1.0 : 0.35; }; bindCloseEnabled?.Invoke(setBack);

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Height = 46,
            Background = SolidColorBrush.Parse("#FF0F172A")
        };
        Grid.SetColumn(closeBtn, 0);
        Grid.SetColumn(titleText, 1);
        header.Children.Add(closeBtn);
        header.Children.Add(titleText);

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(body);

        var card = new Border
        {
            BorderBrush = SolidColorBrush.Parse("#FF334155"),
            BorderThickness = new Thickness(1),
            Background = SolidColorBrush.Parse("#FF162036"),
            Child = dock
        };
        card.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (canClose == null || canClose()) close(); } };
        BackBinders.AddOrUpdate(card, setBack); card.AttachedToVisualTree += (_, _) => { if (TopLevel.GetTopLevel(card) is { } tl) BackBinders.AddOrUpdate(tl, setBack); }; return card; }

    public static Control BuildChrome(string title, Control body, Action close, Func<bool>? canClose = null, Action<Action<bool>>? bindCloseEnabled = null)
    {
        var frame = BuildWindowFrame(title, body, close, canClose, bindCloseEnabled);
        if (frame is Border b)
        {
            b.CornerRadius = new CornerRadius(10);
            b.MaxWidth = 820;
            b.MaxHeight = 540;
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.VerticalAlignment = VerticalAlignment.Center;
        }
        return new Border
        {
            Background = SolidColorBrush.Parse("#CC070B14"),
            Padding = new Thickness(20),
            Child = frame
        };
    }

    public static Control CreateSatImportOverlay(MainViewModel vm, Action<Control> showModal, Action close)
    {
        var ipBox = new TextBox { Text = vm.Settings.SatIp, Watermark = Loc.T("wm_ip"), MinWidth = 340 };
        var userBox = new TextBox { Text = string.IsNullOrEmpty(vm.Settings.SatUser) ? "root" : vm.Settings.SatUser, Watermark = Loc.T("lbl_user").TrimEnd(':') };
        var passBox = new TextBox { Text = vm.Settings.SatPass, PasswordChar = '*', Watermark = Loc.T("wm_pass") };
        var statusLbl = new TextBlock { FontSize = 14, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), TextWrapping = TextWrapping.Wrap, MinHeight = 40 };

        var missingBtn = new Button { Content = Loc.T("btn_show_missing"), IsVisible = false, Padding = new Thickness(14, 8) };
        missingBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(vm.LastMissingSatReportPath) && File.Exists(vm.LastMissingSatReportPath))
            {
                var txt = File.ReadAllText(vm.LastMissingSatReportPath);
                showModal(CreateTextReportOverlay(Loc.T("dlg_sat_missing_title"), txt, close));
            }
        };

        var closeBtn = new Button { Content = Loc.T("btn_close"), Padding = new Thickness(14, 8) };
        closeBtn.Click += (_, _) => close();

        var importBtn = new Button { Content = Loc.T("btn_import"), Padding = new Thickness(18, 8) };
        importBtn.Click += async (_, _) =>
        {
            importBtn.IsEnabled = false;
            closeBtn.IsEnabled = false;
            missingBtn.IsVisible = false;
            try
            {
                statusLbl.Text = await vm.ImportOpenAtvBouquetsAsync(
                    ipBox.Text ?? "", userBox.Text ?? "root", passBox.Text ?? "",
                    msg => Dispatcher.UIThread.Post(() => statusLbl.Text = msg));
                missingBtn.IsVisible = vm.LastMissingSatCount > 0;
            }
            catch (Exception ex) { statusLbl.Text = "Fehler: " + ex.Message; }
            finally { importBtn.IsEnabled = true; closeBtn.IsEnabled = true; }
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { missingBtn, closeBtn, importBtn }
        };

        var body = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 10,
            Children = { ipBox, userBox, passBox, statusLbl, row }
        };
        return BuildChrome(Loc.T("dlg_sat_title"), body, close);
    }

        public static Control CreatePortalSwitchOverlay(MainViewModel vm, Action close)
    {
        var activeUrl = vm.Settings.PortalUrl.Trim().TrimEnd('/');
        var others = PortalStore.LoadAll(vm.Settings)
            .Where(p => !p.PortalUrl.Trim().TrimEnd('/').Equals(activeUrl, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var listBox = new ListBox { MaxHeight = 260, MinWidth = 360, Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White };
        foreach (var p in others)
        {
            int macCount = (p.MacsText ?? "").Split('\n').Count(l => l.Trim().Contains(':'));
            listBox.Items.Add(new ListBoxItem { Content = $"{p.Name}  ({macCount} MAC)", Tag = p });
        }
        if (listBox.Items.Count > 0) listBox.SelectedIndex = 0;

        async Task StartChosen()
        {
            if (listBox.SelectedItem is ListBoxItem { Tag: PortalProfile chosen })
            {
                close();
                await vm.ActivatePortalAsync(chosen);
            }
        }
        listBox.DoubleTapped += async (_, _) => await StartChosen();
        listBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await StartChosen(); } };

        var body = new StackPanel { Margin = new Thickness(18), Spacing = 10, Children = { listBox } };
        var chrome = BuildChrome("Portal wechseln", body, close);
        chrome.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => listBox.Focus(), DispatcherPriority.Input);
        return chrome;
    }
public static Control CreatePortalManagerOverlay(MainViewModel vm, Action close)
    {
        var portals = PortalStore.LoadAll(vm.Settings);
        var listBox = new ListBox { MaxHeight = 200, Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White };
        void ReloadItems() => listBox.ItemsSource = portals.Select(p => $"{p.Name} ({p.PortalUrl})").ToList();
        ReloadItems();

        var nameBox = new TextBox { Watermark = Loc.T("wm_portal_name"), MinWidth = 340 };
        var urlBox = new TextBox { Watermark = Loc.T("wm_portal_url") };
        var macsBox = new TextBox { Watermark = Loc.T("lbl_portal_macs").TrimEnd(':'), AcceptsReturn = true, Height = 70 };

        listBox.SelectionChanged += (_, _) =>
        {
            if (listBox.SelectedIndex >= 0 && listBox.SelectedIndex < portals.Count)
            {
                var p = portals[listBox.SelectedIndex];
                nameBox.Text = p.Name;
                urlBox.Text = p.PortalUrl;
                macsBox.Text = p.MacsText;
            }
        };

        var statusLbl = new TextBlock { FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), TextWrapping = TextWrapping.Wrap };

        var loadPortalFileBtn = new Button { Content = Loc.T("btn_portal_file"), Padding = new Thickness(12, 8) };
        loadPortalFileBtn.Click += async (_, _) =>
        {
            try
            {
                var initDir = !string.IsNullOrWhiteSpace(vm.Settings.LastPortalDir) && Directory.Exists(vm.Settings.LastPortalDir) ? vm.Settings.LastPortalDir : null; var pickedP = await AvaloniaFilePicker.PickFilePathAsync(loadPortalFileBtn, "Portal-Datei laden (*.txt)", initDir, "*.txt"); if (!string.IsNullOrEmpty(pickedP)) { var d = Path.GetDirectoryName(pickedP); if (!string.IsNullOrEmpty(d)) { vm.Settings.LastPortalDir = d; vm.Settings.Save(); } } var text = !string.IsNullOrEmpty(pickedP) && File.Exists(pickedP) ? await File.ReadAllTextAsync(pickedP, System.Text.Encoding.UTF8) : null;
                if (string.IsNullOrWhiteSpace(text)) return;
                Directory.CreateDirectory(AppPaths.DataDirectory);
                File.WriteAllText(AppPaths.ProviderFile, text, System.Text.Encoding.UTF8);
                var parsed = ProviderList.Load();
                if (!string.IsNullOrWhiteSpace(parsed.Portal))
                {
                    urlBox.Text = parsed.Portal;
                    if (string.IsNullOrWhiteSpace(nameBox.Text))
                        nameBox.Text = Uri.TryCreate(parsed.Portal, UriKind.Absolute, out var u) ? u.Host : "Portal";
                    macsBox.Text = string.Join("\n", parsed.Macs.Select(m => m.Mac));
                    statusLbl.Text = $"Portal-Datei geladen ({parsed.Macs.Count} MAC).";
                }
            }
            catch (Exception ex) { statusLbl.Text = "Fehler: " + ex.Message; }
        };

        var loadM3uBtn = new Button { Content = Loc.T("btn_playlist_file"), Padding = new Thickness(12, 8) };
        loadM3uBtn.Click += async (_, _) =>
        {
            try
            {
                var text = await AvaloniaFilePicker.PickTextFileAsync(loadM3uBtn, "Playlist laden (*.m3u / *.m3u8)", "*.m3u", "*.m3u8");
                if (string.IsNullOrWhiteSpace(text)) return;
                var items = Playlist.Parse(text);
                if (items.Count == 0) { statusLbl.Text = "UngÃ¼ltige oder leere M3U-Playlist."; return; }
                Directory.CreateDirectory(AppPaths.DataDirectory);
                File.WriteAllText(AppPaths.PlaylistFile, text, System.Text.Encoding.UTF8);
                statusLbl.Text = $"Playlist geladen ({items.Count} EintrÃ¤ge).";
            }
            catch (Exception ex) { statusLbl.Text = "Fehler: " + ex.Message; }
        };

        var saveBtn = new Button { Content = Loc.T("btn_save"), Padding = new Thickness(14, 8) };
        saveBtn.Click += (_, _) =>
        {
            var url = (urlBox.Text ?? "").Trim();
            if (url.Length == 0) return;
            var name = string.IsNullOrWhiteSpace(nameBox.Text) ? url : nameBox.Text.Trim();
            var entry = new PortalProfile { Name = name, PortalUrl = url, MacsText = (macsBox.Text ?? "").Trim() };
            if (listBox.SelectedIndex >= 0 && listBox.SelectedIndex < portals.Count)
            {
                entry.Id = portals[listBox.SelectedIndex].Id;
                entry.EpgUrl = portals[listBox.SelectedIndex].EpgUrl;
                portals[listBox.SelectedIndex] = entry;
            }
            else portals.Add(entry);
            PortalStore.SaveAll(portals);
            ReloadItems();
        };

        var connectBtn = new Button { Content = Loc.T("btn_connect"), Padding = new Thickness(14, 8) };
        connectBtn.Click += async (_, _) =>
        {
            if (listBox.SelectedIndex >= 0 && listBox.SelectedIndex < portals.Count)
            {
                var chosen = portals[listBox.SelectedIndex];
                close();
                await vm.ActivatePortalAsync(chosen);
            }
        };

        var closeBtn = new Button { Content = Loc.T("btn_close"), Padding = new Thickness(14, 8) };
        closeBtn.Click += (_, _) => close();

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Children = { loadPortalFileBtn, loadM3uBtn, saveBtn, connectBtn, closeBtn }
        };

        var body = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 10,
            Children = { listBox, nameBox, urlBox, macsBox, statusLbl, btnRow }
        };
        return BuildChrome(Loc.T("dlg_portals_title"), body, close);
    }

    public static Control BuildConfirmBody(string message, Action<bool> done, out Button yesBtnOut)
    {
        var msg = new TextBlock { Text = message, FontSize = 15, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        var yesBtn = yesBtnOut = new Button { Content = Loc.T("btn_yes"), MinWidth = 84, Padding = new Thickness(14, 6), FontSize = 14, HorizontalContentAlignment = HorizontalAlignment.Center };
        var noBtn = new Button { Content = Loc.T("btn_no"), MinWidth = 84, Padding = new Thickness(14, 6), FontSize = 14, HorizontalContentAlignment = HorizontalAlignment.Center };
        yesBtn.Click += (_, _) => done(true);
        noBtn.Click += (_, _) => done(false);
        yesBtn.KeyDown += (_, e) => { if (e.Key == Key.Right) { e.Handled = true; noBtn.Focus(); } else if (e.Key == Key.Enter) { e.Handled = true; done(true); } };
        noBtn.KeyDown += (_, e) => { if (e.Key == Key.Left) { e.Handled = true; yesBtn.Focus(); } else if (e.Key == Key.Enter) { e.Handled = true; done(false); } };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10, Children = { yesBtn, noBtn } };
        var stack = new StackPanel { Margin = new Thickness(16, 12), Spacing = 12, Children = { msg, row } };
        stack.KeyDown += (_, e) =>
        {
            if (e.Key is Key.J or Key.Y) { e.Handled = true; done(true); }
            else if (e.Key is Key.N or Key.Escape or Key.Back) { e.Handled = true; done(false); }
        };
        return stack;
    }

    public static async Task<bool> ConfirmAsync(Control anchor, string title, string message)
    {
        var top = TopLevel.GetTopLevel(anchor);
        var tcs = new TaskCompletionSource<bool>();
        if (top is Window owner)
        {
            var dlg = new Window { Title = title, Width = 330, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false, SystemDecorations = SystemDecorations.None, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White };
            var body = BuildConfirmBody(message, res => { tcs.TrySetResult(res); dlg.Close(); }, out var yesBtn);
            dlg.Content = BuildWindowFrame(title, body, () => { tcs.TrySetResult(false); dlg.Close(); });
            dlg.Opened += (_, _) => { dlg.Activate(); Dispatcher.UIThread.Post(() => yesBtn.Focus(), DispatcherPriority.Input); };
            dlg.Closed += (_, _) => tcs.TrySetResult(false);
            await dlg.ShowDialog(owner);
            return await tcs.Task;
        }
        if (top?.Content is Panel rootPanel)
        {
            Control? ov = null;
            var body = BuildConfirmBody(message, res => { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(res); }, out var yesBtn);
            ov = BuildChrome(title, body, () => { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(false); });
            if (ov is Border { Child: Border card }) card.MaxWidth = 350;
            rootPanel.Children.Add(ov);
            Dispatcher.UIThread.Post(() => yesBtn.Focus(), DispatcherPriority.Input);
            return await tcs.Task;
        }
        return true;
    }

    public static Control CreateTextReportOverlay(string title, string text, Action close)
    {
        var viewer = new ScrollViewer
        {
            MaxHeight = 360,
            MinWidth = 380,
            Content = new TextBlock { Text = text, FontSize = 14, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
        };
        var closeBtn = new Button { Content = Loc.T("btn_close"), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 8) };
        closeBtn.Click += (_, _) => close();

        var body = new StackPanel { Margin = new Thickness(18), Spacing = 12, Children = { viewer, closeBtn } };
        return BuildChrome(title, body, close);
    }
}