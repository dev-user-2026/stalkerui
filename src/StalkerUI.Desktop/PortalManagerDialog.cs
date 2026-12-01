using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace StalkerUI;

public static class PortalManagerDialog
{
    public static Task ShowAsync(Window owner, MainViewModel vm)
    {
        var portals = PortalStore.LoadAll(vm.Settings);
        PortalProfile? current = portals.FirstOrDefault(p =>
            p.PortalUrl.Trim().Equals(vm.Settings.PortalUrl.Trim(), StringComparison.OrdinalIgnoreCase)) ?? portals.FirstOrDefault();

        var dlg = new Window
        {
            Title = Loc.T("dlg_portals_title"),
            Width = 940,
            Height = 475,
            CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = SolidColorBrush.Parse("#FF162036"),
            Foreground = Brushes.White
        };

        var listBox = new ListBox
        {
            Width = 240,
            Background = SolidColorBrush.Parse("#FF0F172A"),
            Foreground = Brushes.White
        };

        var statusLbl = new TextBlock { FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }; void SetStatus(string msg, bool error = false) { statusLbl.Foreground = SolidColorBrush.Parse(error ? "#FFE57373" : "#FF9DB7E0"); statusLbl.Text = msg; }
        var nameBox = new TextBox { Watermark = Loc.T("wm_portal_name") };
        var urlBox = new TextBox { Watermark = Loc.T("wm_portal_url"), IsReadOnly = true };
        var macsBox = new TextBox
        {
            Watermark = "MAC-Adresse(n) â€“ eine pro Zeile (optional mit Ablaufdatum)",
            AcceptsReturn = true,
            Height = 110,
            TextWrapping = TextWrapping.NoWrap,
            IsReadOnly = true
        };

        var m3uBox = new TextBox { Watermark = Loc.T("wm_portal_m3u"), IsReadOnly = true };
        var m3uPickBtn = new Button
        {
            Content = "â€¦",
            Width = 42,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(m3uPickBtn, Loc.T("tip_pick_m3u"));
        m3uPickBtn.Click += async (_, _) =>
        {
            var startM3u = !string.IsNullOrWhiteSpace(m3uBox.Text) && File.Exists(m3uBox.Text) ? m3uBox.Text : (File.Exists(AppPaths.PlaylistFile) ? AppPaths.PlaylistFile : AppPaths.DataDirectory);
            var pickedM3u = await AvaloniaFilePicker.PickFilePathAsync(m3uPickBtn, "Portal-Playlist wÃ¤hlen (*.m3u / *.m3u8)", startM3u, "*.m3u", "*.m3u8");
            if (string.IsNullOrEmpty(pickedM3u)) return;
            var m3uText = await File.ReadAllTextAsync(pickedM3u, System.Text.Encoding.UTF8);
            var parsed = Playlist.Parse(m3uText);
            if (parsed.Count == 0)
            {
                SetStatus("UngÃ¼ltige oder leere M3U-Playlist.", error: true);
                return;
            }
            m3uBox.Text = pickedM3u;
            SetStatus($"Portal-Playlist \"{Path.GetFileName(pickedM3u)}\" ({parsed.Count} EintrÃ¤ge) gewÃ¤hlt. Speichern nicht vergessen.");
        };

        var m3uClearBtn = new Button
        {
            Content = "âœ•",
            Width = 38,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(m3uClearBtn, Loc.T("tip_clear_m3u"));
        m3uClearBtn.Click += (_, _) =>
        {
            m3uBox.Text = "";
            SetStatus("Verwendet wieder die zentrale Playlist. Speichern nicht vergessen.");
        };

        var m3uRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto,6,Auto") };
        Grid.SetColumn(m3uBox, 0);
        Grid.SetColumn(m3uPickBtn, 2);
        Grid.SetColumn(m3uClearBtn, 4);
        m3uRow.Children.Add(m3uBox);
        m3uRow.Children.Add(m3uPickBtn);
        m3uRow.Children.Add(m3uClearBtn);

        var epgBox = new TextBox { Watermark = Loc.T("wm_portal_epg"), IsReadOnly = true };
        bool loadingFields = false;

        Button? infoBtn = null, newBtn = null, saveBtn = null, delBtn = null, connectBtn = null, closeBtn = null;
        void SetBtnState(Button? b, bool enabled)
        {
            if (b == null) return;
            b.IsEnabled = enabled;
            b.Opacity = enabled ? 1.0 : 0.35;
            if (b.Content is Control c) c.Opacity = enabled ? 1.0 : 0.35;
        }

        static string Norm(string? s) => (s ?? "").Replace("\r\n", "\n").Trim();

        void UpdateButtonStates()
        {
            var url = Norm(urlBox.Text);
            var name = Norm(nameBox.Text);
            var macs = Norm(macsBox.Text);
            var m3u = Norm(m3uBox.Text);
            var epg = Norm(epgBox.Text);

            bool hasValidUrl = !string.IsNullOrWhiteSpace(url);
            bool isSavedEntry = current != null && portals.Contains(current);
            bool isDirty = current == null
                ? hasValidUrl
                : (Norm(current.Name) != name ||
                   Norm(current.PortalUrl) != url ||
                   Norm(string.Join("\n", (current.MacsText ?? "").Split("\n").Select(l => l.Trim()).Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, "^[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}")))) != macs ||
                   Norm(current.PlaylistPath) != m3u ||
                   Norm(current.EpgUrl) != epg);

            bool isAlreadyActive = isSavedEntry && !isDirty &&
                Norm(current!.PortalUrl).Equals(Norm(vm.Settings.PortalUrl), StringComparison.OrdinalIgnoreCase) &&
                vm.Connected;

            SetBtnState(infoBtn, vm.Connected);
            SetBtnState(newBtn, true);
            SetBtnState(saveBtn, hasValidUrl && isDirty);
            SetBtnState(delBtn, isSavedEntry && portals.Count > 1);
            SetBtnState(connectBtn, hasValidUrl && !isAlreadyActive);
            SetBtnState(closeBtn, true);
        }

        void RefreshList(PortalProfile? select)
        {
            loadingFields = true;
            listBox.Items.Clear();
            foreach (var p in portals)
            {
                bool active = p.PortalUrl.Trim().Equals(vm.Settings.PortalUrl.Trim(), StringComparison.OrdinalIgnoreCase);
                int macCount = (p.MacsText ?? "").Split('\n').Count(l => l.Trim().Contains(':'));
                listBox.Items.Add(new ListBoxItem { Content = $"{(active ? "â—  " : "   ")}{p.Name} ({macCount} MAC)", Tag = p });
            }
            if (select != null)
            {
                for (int i = 0; i < listBox.Items.Count; i++)
                {
                    if (listBox.Items[i] is ListBoxItem li && ReferenceEquals(li.Tag, select)) { listBox.SelectedIndex = i; break; }
                }
            }
            loadingFields = false;
        }

        void LoadToForm(PortalProfile? p)
        {
            loadingFields = true;
            current = p;
            nameBox.Text = p?.Name ?? "";
            urlBox.Text = p?.PortalUrl ?? "";
            macsBox.Text = string.Join(Environment.NewLine, (p?.MacsText ?? "").Split("\n").Select(l => l.Trim()).Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, "^[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}")));
            m3uBox.Text = p?.PlaylistPath ?? "";
            epgBox.Text = p?.EpgUrl ?? "";
            loadingFields = false;
            UpdateButtonStates();
        }

        bool SaveFormToCurrent()
        {
            var url = (urlBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(url)) { SetStatus("Bitte eine Portal-URL eingeben.", error: true); return false; }
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                url = "http://" + url;

            var name = (nameBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
                name = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Portal";

            if (current == null) { current = new PortalProfile(); portals.Add(current); }
            current.Name = name;
            current.PortalUrl = url;
            current.MacsText = (macsBox.Text ?? "").Trim();
            current.PlaylistPath = (m3uBox.Text ?? "").Trim();
            current.EpgUrl = (epgBox.Text ?? "").Trim();
            PortalStore.SaveAll(portals);
            RefreshList(current);
            UpdateButtonStates();
            return true;
        }
        listBox.SelectionChanged += (_, _) =>
        {
            if (loadingFields) return;
            if (listBox.SelectedItem is ListBoxItem { Tag: PortalProfile p }) { LoadToForm(p); SetStatus(""); }
        };

        Button MakeIconBtn(string pathData, string tip)
        {
            var btn = new Button
            {
                Width = 50, Height = 42, Padding = new Thickness(0),
                Background = SolidColorBrush.Parse("#22FFFFFF"), BorderBrush = SolidColorBrush.Parse("#44FFFFFF"), BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Viewbox { Width = 18, Height = 18, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(pathData), Fill = Brushes.White, Stretch = Stretch.Uniform } }
            };
            ToolTip.SetTip(btn, tip);
            return btn;
        }

        newBtn = MakeIconBtn("M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z", Loc.T("tip_new_portal"));
        newBtn.Click += async (_, _) =>
        {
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

                var epgLine = content.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => (l.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || l.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) && !l.TrimEnd('/').Equals(parsed.Portal.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
                var macLines = parsed.Macs.Select(m => m.Expires.HasValue ? $"{m.Mac}, {m.Expires.Value:yyyy-MM-dd HH:mm}" : m.Mac).ToList();

                loadingFields = true;
                listBox.SelectedIndex = -1; current = null;
                nameBox.Text = Path.GetFileNameWithoutExtension(pickedPath);
                urlBox.Text = parsed.Portal;
                macsBox.Text = string.Join(Environment.NewLine, macLines);
                m3uBox.Text = ""; epgBox.Text = epgLine ?? "";
                loadingFields = false;

                if (SaveFormToCurrent())
                    SetStatus($"Portal \"{current!.Name}\" ({macLines.Count} MAC) Ã¼bernommen und gespeichert.");
                nameBox.Focus(); nameBox.SelectAll();
            }
            catch (Exception ex) { SetStatus("Fehler beim Laden: " + ex.Message, error: true); }
        };

        saveBtn = MakeIconBtn("M15,9H5V5H15M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M17,3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3Z", Loc.T("btn_save"));
        saveBtn.Click += (_, _) => { if (SaveFormToCurrent()) SetStatus($"Portal \"{current!.Name}\" gespeichert."); };

        delBtn = MakeIconBtn("M19,4H15.5L14.5,3H9.5L8.5,4H5V6H19M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19Z", Loc.T("tip_del_portal"));
        delBtn.Click += (_, _) =>
        {
            if (current == null || portals.Count <= 1) return;
            portals.Remove(current); PortalStore.SaveAll(portals);
            current = portals.FirstOrDefault(); RefreshList(current); LoadToForm(current);
            SetStatus("Portal gelÃ¶scht.");
        };

        infoBtn = MakeIconBtn("M11,9H13V7H11M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,17H13V11H11V17Z", Loc.T("dlg_portal_info"));
        infoBtn.Click += async (_, _) => { var infoWin = new Window { Title = Loc.T("dlg_portal_info"), Width = 520, Height = 320, CanResize = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White }; var ok = new Button { Content = "OK", Width = 90, HorizontalAlignment = HorizontalAlignment.Right }; ok.Click += (_, _) => infoWin.Close(); var sp = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { new TextBlock { Text = vm.GetPortalInfoSummary(), TextWrapping = TextWrapping.Wrap, FontSize = 14 }, ok } }; DialogChrome.Apply(infoWin, Loc.T("dlg_portal_info"), sp); if (dlg.Tag is Action<bool> b1) b1(false); try { await infoWin.ShowDialog(dlg); } finally { if (dlg.Tag is Action<bool> b2) b2(true); } };

        closeBtn = MakeIconBtn("M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z", Loc.T("btn_close"));
        closeBtn.Click += (_, _) => dlg.Close();

        connectBtn = MakeIconBtn("M8,5.14V19.14L19,12.14L8,5.14Z", Loc.T("tip_connect_portal"));
        connectBtn.Click += async (_, _) =>
        {
            if (!SaveFormToCurrent() || current == null) return;
            connectBtn.IsEnabled = false;
            SetStatus($"Verbinde mit {current.Name} â€¦");
            try { await vm.ActivatePortalAsync(current); dlg.Close(); }
            catch (Exception ex) { SetStatus($"Fehler: {ex.Message}", error: true); UpdateButtonStates(); }
        };

        nameBox.TextChanged += (_, _) => { if (!loadingFields) UpdateButtonStates(); };
        urlBox.TextChanged += (_, _) => { if (!loadingFields) UpdateButtonStates(); };
        macsBox.TextChanged += (_, _) => { if (!loadingFields) UpdateButtonStates(); };
        m3uBox.TextChanged += (_, _) => { if (!loadingFields) UpdateButtonStates(); };
        epgBox.TextChanged += (_, _) => { if (!loadingFields) UpdateButtonStates(); };

        var buttonBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { infoBtn, newBtn, saveBtn, delBtn, connectBtn } };
        DockPanel.SetDock(buttonBar, Dock.Bottom);

        var fieldsStack = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = Loc.T("lbl_portal_name"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, nameBox,
                new TextBlock { Text = Loc.T("lbl_portal_url"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, urlBox,
                new TextBlock { Text = Loc.T("lbl_portal_macs"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, macsBox,
                new TextBlock { Text = Loc.T("lbl_portal_m3u"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, m3uRow,
                new TextBlock { Text = Loc.T("lbl_portal_epg"), FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0") }, epgBox,
                statusLbl
            }
        };

        var form = new DockPanel { LastChildFill = true, Children = { buttonBar, fieldsStack } };
        var rootGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("240,16,*"), Margin = new Thickness(16) };
        Grid.SetColumn(listBox, 0); Grid.SetColumn(form, 2);
        rootGrid.Children.Add(listBox); rootGrid.Children.Add(form);
        DialogChrome.Apply(dlg, Loc.T("dlg_portals_title"), rootGrid);

        RefreshList(current);
        LoadToForm(current);
        var tcs = new TaskCompletionSource(); dlg.Closed += (_, _) => tcs.TrySetResult(); dlg.Show(owner); return tcs.Task;
    }
}