using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace StalkerUI;

public static class PortalManagerDialog
{
    public static async Task<bool> ShowAsync(Window owner, MainViewModel vm, OverlayWindow? overlayHost = null)
    {
        bool connected = false;
        var portals = PortalStore.LoadAll(vm.Settings);
        PortalProfile? current = portals.FirstOrDefault(p =>
            p.PortalUrl.Trim().Equals(vm.Settings.PortalUrl.Trim(), StringComparison.OrdinalIgnoreCase)) ?? portals.FirstOrDefault();

        var dlg = new Window
        {
            Title = Loc.T("dlg_portals_title"), Width = 940, Height = 475, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White
        };

        var listBox = new ListBox { Width = 250, Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White };
        var statusLbl = new TextBlock { FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), TextWrapping = TextWrapping.Wrap };
        void SetStatus(string msg, bool error = false) { statusLbl.Foreground = SolidColorBrush.Parse(error ? "#FFE57373" : "#FF9DB7E0"); statusLbl.Text = msg; }

        (Border Box, TextBlock Text) MakeReadOnlyField(string watermark, double height = double.NaN, bool multi = false)
        {
            var tb = new TextBlock { FontSize = 14, Foreground = Brushes.White, TextWrapping = TextWrapping.NoWrap, TextTrimming = multi ? TextTrimming.None : TextTrimming.CharacterEllipsis, VerticalAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center };
            var content = multi ? (Control)new ScrollViewer { Content = tb, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto } : tb;
            var b = new Border { Background = SolidColorBrush.Parse("#FF0F172A"), BorderBrush = SolidColorBrush.Parse("#FF334155"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 6), MinHeight = 32, Child = content, [ToolTip.TipProperty] = watermark };
            if (!double.IsNaN(height)) b.Height = height;
            return (b, tb);
        }

        var (nameBox, nameText) = MakeReadOnlyField(Loc.T("wm_portal_name"));
        var (urlBox, urlText) = MakeReadOnlyField(Loc.T("wm_portal_url"));
        var (macsBox, macsText) = MakeReadOnlyField("MAC-Adresse(n) aus Portal-Datei", 105, multi: true);
        var (m3uBox, m3uText) = MakeReadOnlyField(Loc.T("wm_portal_m3u"));
        var (epgBox, epgText) = MakeReadOnlyField(Loc.T("wm_portal_epg"));

        Button? infoBtn = null, newBtn = null, delBtn = null, connectBtn = null;
        bool loadingFields = false, subDialogOpen = false;
        var sortToggleText = new TextBlock { FontSize = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var sortToggleBtn = new Button
        {
            Focusable = false, IsTabStop = false,
            HorizontalAlignment = HorizontalAlignment.Stretch, Height = 34, Padding = new Thickness(10, 4),
            Background = SolidColorBrush.Parse("#FF0F172A"), BorderBrush = SolidColorBrush.Parse("#FF334155"), BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = sortToggleText
        };
        void UpdateSortToggleText(bool sort) => sortToggleText.Text = sort ? "‹ DE/AT/CH zuerst ›" : "‹ Original (Receiver) ›";
        void ToggleSortBouquets()
        {
            if (current == null || loadingFields) return;
            current.SortBouquets = !current.SortBouquets;
            UpdateSortToggleText(current.SortBouquets);
            PortalStore.SaveAll(portals);
            try
            {
                var tmpSet = new ConnectionSettings { PortalUrl = current.PortalUrl };
                var (h, pt) = tmpSet.PortalHost;
                var cleanHost = new string(h.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' ? ch : '_').ToArray());
                foreach (var mode in new[] { "portal", "playlist" })
                {
                    var cf = Path.Combine(AppPaths.CacheDirectory, $"channels-{cleanHost}-{pt}-{mode}.json");
                    if (File.Exists(cf)) File.Delete(cf);
                }
            }
            catch { }
            SetStatus($"Bouquet-Reihenfolge: {(current.SortBouquets ? "DE / AT / CH zuerst" : "Original (Receiver / Portal)")} (gilt beim nächsten Laden / F2).");
            listBox.Focus();
        }
        sortToggleBtn.Click += (_, _) => ToggleSortBouquets();
        sortToggleBtn.KeyDown += (_, e) => { if (e.Key is Key.Left or Key.Right or Key.Enter or Key.Space) { e.Handled = true; ToggleSortBouquets(); } };
        void SetBtnState(Button? b, bool enabled) { if (b != null) { b.IsEnabled = enabled; b.Opacity = enabled ? 1.0 : 0.35; } }

        void UpdateButtonStates()
        {
            bool hasCurrent = current != null && portals.Contains(current);
            bool isAlreadyActive = hasCurrent && current!.PortalUrl.Trim().TrimEnd('/').Equals(vm.Settings.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase) && vm.Connected;
            SetBtnState(infoBtn, vm.Connected);
            SetBtnState(newBtn, true);
            SetBtnState(delBtn, hasCurrent && portals.Count > 1);
            SetBtnState(connectBtn, hasCurrent && !isAlreadyActive);
        }

        void RefreshList(PortalProfile? select)
        {
            loadingFields = true;
            listBox.Items.Clear();
            foreach (var p in portals)
            {
                bool active = p.PortalUrl.Trim().TrimEnd('/').Equals(vm.Settings.PortalUrl.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
                int macCount = (p.MacsText ?? "").Split('\n').Count(l => l.Trim().Contains(':'));
                listBox.Items.Add(new ListBoxItem { Content = $"{(active ? "●  " : "   ")}{p.Name} ({macCount} MAC)", Tag = p });
            }
            if (select != null)
                for (int i = 0; i < listBox.Items.Count; i++)
                    if (listBox.Items[i] is ListBoxItem li && ReferenceEquals(li.Tag, select)) { listBox.SelectedIndex = i; break; }
            loadingFields = false;
        }

        void LoadToForm(PortalProfile? p)
        {
            loadingFields = true;
            current = p;
            nameText.Text = p?.Name ?? "";
            urlText.Text = p?.PortalUrl ?? "";
            macsText.Text = string.Join(Environment.NewLine, (p?.MacsText ?? "").Split('\n').Select(l => l.Trim()).Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, "^[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}")));
            m3uText.Text = p?.PlaylistPath ?? "";
            epgText.Text = p?.EpgUrl ?? "";
            UpdateSortToggleText(p?.SortBouquets ?? true);
            sortToggleBtn.IsEnabled = p != null;
            loadingFields = false;
            UpdateButtonStates();
        }

        void PersistCurrent(string message)
        {
            if (current == null) return;
            current.PlaylistPath = (m3uText.Text ?? "").Trim();
            current.EpgUrl = (epgText.Text ?? "").Trim();
            PortalStore.SaveAll(portals);
            RefreshList(current);
            UpdateButtonStates();
            SetStatus(message);
        }
        Button MakePickBtn(string tip) => new Button { Content = "…", Width = 42, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = tip };
        Button MakeClearBtn(string tip) => new Button { Content = "✕", Width = 38, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = tip };

        var m3uPickBtn = MakePickBtn(Loc.T("tip_pick_m3u"));
        m3uPickBtn.Click += async (_, _) =>
        {
            if (current == null) return;
            subDialogOpen = true;
            try
            {
                var startM3u = !string.IsNullOrWhiteSpace(m3uText.Text) && File.Exists(m3uText.Text) ? m3uText.Text
                    : (!string.IsNullOrWhiteSpace(vm.Settings.LastPlaylistDir) && Directory.Exists(vm.Settings.LastPlaylistDir) ? vm.Settings.LastPlaylistDir : AppPaths.DataDirectory);
                var picked = await AvaloniaFilePicker.PickFilePathAsync(m3uPickBtn, "Portal-Playlist wählen (*.m3u / *.m3u8)", startM3u, "*.m3u", "*.m3u8");
                if (string.IsNullOrEmpty(picked)) return;
                var parsed = Playlist.Parse(await File.ReadAllTextAsync(picked, System.Text.Encoding.UTF8));
                if (parsed.Count == 0) { SetStatus("Ungültige oder leere M3U-Playlist.", error: true); return; }
                var m3uDir = Path.GetDirectoryName(picked);
                if (!string.IsNullOrEmpty(m3uDir) && vm.Settings.LastPlaylistDir != m3uDir) { vm.Settings.LastPlaylistDir = m3uDir; vm.Settings.Save(); }
                m3uText.Text = picked;
                PortalStore.SavePlaylistEntries(current.Id, parsed);
                PersistCurrent($"Portal-Playlist \"{Path.GetFileName(picked)}\" ({parsed.Count} Einträge) in JSON gespeichert.");
            }
            finally { subDialogOpen = false; listBox.Focus(); }
        };
        var m3uClearBtn = MakeClearBtn(Loc.T("tip_clear_m3u"));
        m3uClearBtn.Click += (_, _) => { if (current != null && !string.IsNullOrWhiteSpace(m3uText.Text)) { m3uText.Text = ""; PortalStore.DeletePlaylistEntries(current.Id); PersistCurrent("Playlist entfernt (Portal-Genres werden verwendet)."); } };
        var m3uRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto,6,Auto") };
        Grid.SetColumn(m3uBox, 0); Grid.SetColumn(m3uPickBtn, 2); Grid.SetColumn(m3uClearBtn, 4);
        m3uRow.Children.Add(m3uBox); m3uRow.Children.Add(m3uPickBtn); m3uRow.Children.Add(m3uClearBtn);

        var epgPickBtn = MakePickBtn("XMLTV-Datei (*.xml / *.xml.gz) wählen");
        epgPickBtn.Click += async (_, _) =>
        {
            if (current == null) return;
            subDialogOpen = true;
            try
            {
                var startEpg = !string.IsNullOrWhiteSpace(epgText.Text) && File.Exists(epgText.Text) ? epgText.Text : AppPaths.DataDirectory;
                var picked = await AvaloniaFilePicker.PickFilePathAsync(epgPickBtn, "XMLTV EPG-Datei wählen (*.xml / *.gz)", startEpg, "*.xml", "*.gz");
                if (string.IsNullOrEmpty(picked)) return;
                epgText.Text = picked;
                PersistCurrent($"XMLTV-Quelle \"{Path.GetFileName(picked)}\" gespeichert.");
            }
            finally { subDialogOpen = false; listBox.Focus(); }
        };
        var epgClearBtn = MakeClearBtn("Portal-XMLTV entfernen");
        epgClearBtn.Click += (_, _) => { if (current != null && !string.IsNullOrWhiteSpace(epgText.Text)) { epgText.Text = ""; PersistCurrent("Portal-XMLTV entfernt."); } };
        var epgRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto,6,Auto") };
        Grid.SetColumn(epgBox, 0); Grid.SetColumn(epgPickBtn, 2); Grid.SetColumn(epgClearBtn, 4);
        epgRow.Children.Add(epgBox); epgRow.Children.Add(epgPickBtn); epgRow.Children.Add(epgClearBtn);

        listBox.SelectionChanged += (_, _) => { if (!loadingFields && listBox.SelectedItem is ListBoxItem { Tag: PortalProfile p }) { LoadToForm(p); SetStatus(""); } };

        Button MakeActionBtn(string dotColor, string keyLabel, string pathData, string tip) => new Button
        {
            Height = 42, Padding = new Thickness(12, 0), Background = SolidColorBrush.Parse("#22FFFFFF"), BorderBrush = SolidColorBrush.Parse("#44FFFFFF"), BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = tip,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = {
                new Avalonia.Controls.Shapes.Ellipse { Width = 10, Height = 10, Fill = SolidColorBrush.Parse(dotColor), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = keyLabel, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), VerticalAlignment = VerticalAlignment.Center },
                new Viewbox { Width = 16, Height = 16, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(pathData), Fill = Brushes.White, Stretch = Stretch.Uniform } }
            } }
        };

        async Task DoInfoAsync()
        {
            if (infoBtn == null || !infoBtn.IsEnabled || subDialogOpen) return;
            subDialogOpen = true;
            try
            {
                var infoWin = new Window { Title = Loc.T("dlg_portal_info"), Width = 460, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White };
                var ok = new Button { Content = "OK", MinWidth = 90, Padding = new Thickness(16, 6), HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center };
                ok.Click += (_, _) => infoWin.Close();
                DialogChrome.Apply(infoWin, Loc.T("dlg_portal_info"), new StackPanel { Margin = new Thickness(16, 14), Spacing = 12, Children = { new TextBlock { Text = vm.GetPortalInfoSummary(), TextWrapping = TextWrapping.Wrap, FontSize = 14 }, ok } });
                if (dlg.Tag is Action<bool> b1) b1(false);
                try { await infoWin.ShowDialog(dlg); } finally { if (dlg.Tag is Action<bool> b2) b2(true); }
            }
            finally { subDialogOpen = false; listBox.Focus(); }
        }
        async Task DoNewPortalAsync()
        {
            if (newBtn == null || !newBtn.IsEnabled || subDialogOpen) return;
            subDialogOpen = true;
            try
            {
                var initDir = !string.IsNullOrWhiteSpace(vm.Settings.LastPortalDir) && Directory.Exists(vm.Settings.LastPortalDir) ? vm.Settings.LastPortalDir : null;
                var pickedPath = await AvaloniaFilePicker.PickFilePathAsync(newBtn, "Portal-Datei laden", initDir, "*.txt");
                if (string.IsNullOrEmpty(pickedPath)) return;
                var dir = Path.GetDirectoryName(pickedPath);
                if (!string.IsNullOrEmpty(dir) && vm.Settings.LastPortalDir != dir) { vm.Settings.LastPortalDir = dir; vm.Settings.Save(); }

                var content = await File.ReadAllTextAsync(pickedPath, System.Text.Encoding.UTF8);
                var parsed = ProviderList.Parse(content);
                if (string.IsNullOrWhiteSpace(parsed.Portal)) { SetStatus("Keine Portal-URL in der Datei gefunden.", error: true); return; }

                var url = parsed.Portal.Trim();
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) url = "http://" + url;

                string baseName = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url;
                string finalName = baseName;
                int suffix = 2;
                while (portals.Any(x => x.Name.Equals(finalName, StringComparison.OrdinalIgnoreCase))) finalName = $"{baseName} ({suffix++})";

                var epgLine = content.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => (l.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || l.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) && !l.TrimEnd('/').Equals(url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
                var macLines = parsed.Macs.Select(m => m.Expires.HasValue ? $"{m.Mac}, {m.Expires.Value:yyyy-MM-dd HH:mm}" : m.Mac).ToList();

                var profile = new PortalProfile { Name = finalName, PortalUrl = url, MacsText = string.Join(Environment.NewLine, macLines), EpgUrl = epgLine ?? "", PlaylistPath = "", SortBouquets = !PortalUrlHelper.IsLocalPortal(url) };
                portals.Add(profile);
                PortalStore.SaveAll(portals);
                RefreshList(profile);
                LoadToForm(profile);
                SetStatus($"Portal \"{profile.Name}\" ({macLines.Count} MAC) geladen und gespeichert.");
            }
            catch (Exception ex) { SetStatus("Fehler beim Laden: " + ex.Message, error: true); }
            finally { subDialogOpen = false; listBox.Focus(); }
        }

        void DoDeletePortal()
        {
            if (delBtn == null || !delBtn.IsEnabled || current == null || portals.Count <= 1 || subDialogOpen) return;
            var deletedName = current.Name;
            PortalStore.DeletePlaylistEntries(current.Id);
            portals.Remove(current);
            PortalStore.SaveAll(portals);
            current = portals.FirstOrDefault();
            RefreshList(current);
            LoadToForm(current);
            SetStatus($"Portal \"{deletedName}\" gelöscht.");
            listBox.Focus();
        }

        async Task DoConnectPortalAsync()
        {
            if (connectBtn == null || !connectBtn.IsEnabled || current == null || subDialogOpen) return;
            connectBtn.IsEnabled = false;
            SetStatus($"Verbinde mit {current.Name} …");
            connected = true; var chosen = current; dlg.Close(); try { await vm.ActivatePortalAsync(chosen); }
            catch (Exception ex) { SetStatus($"Fehler: {ex.Message}", error: true); UpdateButtonStates(); }
        }

        infoBtn = MakeActionBtn("#FFE53935", "F1 / I", "M11,9H13V7H11M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,17H13V11H11V17Z", $"{Loc.T("dlg_portal_info")} (F1 / I)");
        infoBtn.Click += async (_, _) => await DoInfoAsync();
        newBtn = MakeActionBtn("#FF43A047", "F2 / +", "M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z", $"{Loc.T("tip_new_portal")} (F2 / +)");
        newBtn.Click += async (_, _) => await DoNewPortalAsync();
        delBtn = MakeActionBtn("#FFFDD835", "F3 / Entf", "M19,4H15.5L14.5,3H9.5L8.5,4H5V6H19M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19Z", $"{Loc.T("tip_del_portal")} (F3 / Entf)");
        delBtn.Click += (_, _) => DoDeletePortal();
        connectBtn = MakeActionBtn("#FF1E88E5", "F4 / Enter", "M8,5.14V19.14L19,12.14L8,5.14Z", $"{Loc.T("tip_connect_portal")} (F4 / Enter)");
        connectBtn.Click += async (_, _) => await DoConnectPortalAsync();

        listBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter && connectBtn != null && connectBtn.IsEnabled) { e.Handled = true; await DoConnectPortalAsync(); } };
        dlg.AddHandler(InputElement.KeyDownEvent, async (_, e) =>
        {
            if (subDialogOpen) return;
            switch (e.Key)
            {
                case Key.Escape: case Key.Back: e.Handled = true; dlg.Close(); break;
                case Key.F1: case Key.I: e.Handled = true; await DoInfoAsync(); break;
                case Key.F2: case Key.OemPlus: case Key.Add: e.Handled = true; await DoNewPortalAsync(); break;
                case Key.F3: case Key.Delete: e.Handled = true; DoDeletePortal(); break;
                case Key.F4: e.Handled = true; await DoConnectPortalAsync(); break;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        var buttonBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { infoBtn, newBtn, delBtn, connectBtn } };
        DockPanel.SetDock(buttonBar, Dock.Bottom);

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,12,*"), RowDefinitions = new RowDefinitions("Auto,6,Auto") };
        var lblName = new TextBlock { Text = Loc.T("lbl_portal_name"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") };
        var lblSort = new TextBlock { Text = "Bouquet-Reihenfolge:", FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") };
        Grid.SetRow(lblName, 0); Grid.SetColumn(lblName, 0);
        Grid.SetRow(lblSort, 0); Grid.SetColumn(lblSort, 2);
        Grid.SetRow(nameBox, 2); Grid.SetColumn(nameBox, 0);
        Grid.SetRow(sortToggleBtn, 2); Grid.SetColumn(sortToggleBtn, 2);
        topRow.Children.AddRange(new Control[] { lblName, lblSort, nameBox, sortToggleBtn });

        var fieldsStack = new StackPanel { Spacing = 6, Children = {
            topRow,
            new TextBlock { Text = Loc.T("lbl_portal_url"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, urlBox,
            new TextBlock { Text = Loc.T("lbl_portal_macs"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, macsBox,
            new TextBlock { Text = Loc.T("lbl_portal_m3u"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, m3uRow,
            new TextBlock { Text = Loc.T("lbl_portal_epg"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, epgRow,
            statusLbl
        } };

        var form = new DockPanel { LastChildFill = true, Children = { buttonBar, fieldsStack } };        var rootGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("250,16,*"), Width = 900, Height = 440, Margin = new Thickness(16) };
        Grid.SetColumn(listBox, 0); Grid.SetColumn(form, 2);
        rootGrid.Children.Add(listBox); rootGrid.Children.Add(form);

        RefreshList(current);
        LoadToForm(current);

        if (overlayHost != null)
        {
            var tcs = new TaskCompletionSource();
            Control? chrome = null;
            void CloseInline()
            {
                if (chrome != null) overlayHost.CloseInlineModal(chrome);
                tcs.TrySetResult();
            }
            chrome = MobileDialogs.BuildChrome(Loc.T("dlg_portals_title"), rootGrid, CloseInline, () => !subDialogOpen);
            chrome.Focusable = true;
            if (chrome is Border { Child: Border card })
            {
                card.Focusable = true;
                card.MaxWidth = 960;
                card.MaxHeight = 560;
            }
            EventHandler<KeyEventArgs>? hostKeyHandler = null;
            void CloseInlineAll()
            {
                if (hostKeyHandler != null) overlayHost.RemoveHandler(InputElement.KeyDownEvent, hostKeyHandler);
                CloseInline();
            }
            chrome = MobileDialogs.BuildChrome(Loc.T("dlg_portals_title"), rootGrid, CloseInlineAll, () => !subDialogOpen);
            chrome.Focusable = true;
            if (chrome is Border { Child: Border card2 })
            {
                card2.Focusable = true;
                card2.MaxWidth = 960;
                card2.MaxHeight = 560;
            }
            hostKeyHandler = async (_, e) =>
            {
                if (subDialogOpen) return;
                switch (e.Key)
                {
                    case Key.Escape: case Key.Back: e.Handled = true; CloseInlineAll(); break;
                    case Key.F1: case Key.I: e.Handled = true; await DoInfoAsync(); break;
                    case Key.F2: case Key.OemPlus: case Key.Add: e.Handled = true; await DoNewPortalAsync(); break;
                    case Key.F3: case Key.Delete: e.Handled = true; DoDeletePortal(); break;
                    case Key.F4: if (connectBtn != null && connectBtn.IsEnabled && current != null) { e.Handled = true; var chosen = current; CloseInlineAll(); await vm.ActivatePortalAsync(chosen); } break;
                }
            };
            overlayHost.AddHandler(InputElement.KeyDownEvent, hostKeyHandler, RoutingStrategies.Tunnel, handledEventsToo: true);
            connectBtn.Click += async (_, _) =>
            {
                if (connectBtn == null || !connectBtn.IsEnabled || current == null || subDialogOpen) return;
                connectBtn.IsEnabled = false;
                connected = true;
                var chosen = current;
                CloseInlineAll();
                await vm.ActivatePortalAsync(chosen);
            };
            overlayHost.ShowInlineModal(chrome);
            Dispatcher.UIThread.Post(() => { if (listBox.Items.Count > 0) { listBox.Focus(); listBox.ContainerFromIndex(Math.Max(0, listBox.SelectedIndex))?.Focus(); } else chrome.Focus(); }, DispatcherPriority.Input);
            await tcs.Task;
            return connected;
        }

        DialogChrome.Apply(dlg, Loc.T("dlg_portals_title"), rootGrid);
        var closeTcs = new TaskCompletionSource();
        dlg.Closed += (_, _) => closeTcs.TrySetResult();
        dlg.Opened += (_, _) => { dlg.Activate(); dlg.Focus(); Dispatcher.UIThread.Post(() => { if (listBox.Items.Count > 0) { listBox.Focus(); if (listBox.SelectedIndex >= 0) listBox.ContainerFromIndex(listBox.SelectedIndex)?.Focus(); } else dlg.Focus(); }, DispatcherPriority.Input); };
        dlg.Show(owner);
        await closeTcs.Task;
        return connected;
    }
}