using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace StalkerUI;

public static class AvaloniaFilePicker
{
    sealed record Item(string Path, string Name, bool IsDir) { public override string ToString() => Name; }
    static string _lastDir = "";

    public static async Task<string?> PickTextFileAsync(Control anchor, string title, params string[] patterns)
    {
        var p = await PickFilePathAsync(anchor, title, null, patterns);
        return string.IsNullOrEmpty(p) || !File.Exists(p) ? null : await File.ReadAllTextAsync(p, Encoding.UTF8);
    }

    public static Task<string?> PickFilePathAsync(Control anchor, string title, params string[] patterns)
        => PickFilePathAsync(anchor, title, null, patterns);

    public static async Task<string?> PickFilePathAsync(Control anchor, string title, string? initialPath, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(anchor);
        var tcs = new TaskCompletionSource<string?>();
        if (top is Window owner)
        {
            MobileDialogs.SetBackEnabled(owner, false); if (owner.Tag is Action<bool> sb1) sb1(false);
            var dlg = new Window { Title = title, Width = 860, Height = 520, CanResize = false, ShowInTaskbar = false, SystemDecorations = SystemDecorations.None, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White };
            dlg.Content = MobileDialogs.BuildWindowFrame(title, BuildUi(initialPath, patterns, s => { tcs.TrySetResult(s); dlg.Close(); }), () => { tcs.TrySetResult(null); dlg.Close(); });
            dlg.Closed += (_, _) => tcs.TrySetResult(null);
            try { await dlg.ShowDialog(owner); } finally { MobileDialogs.SetBackEnabled(owner, true); if (owner.Tag is Action<bool> sb2) sb2(true); } return await tcs.Task;
        }
        if (top?.Content is Panel rootPanel)
        {
            Control? ov = null;
            ov = MobileDialogs.BuildChrome(title, BuildUi(initialPath, patterns, s => { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(s); }), () => { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(null); });
            rootPanel.Children.Add(ov);
            return await tcs.Task;
        }
        return null;
    }

    static Control BuildUi(string? initialPath, string[] patterns, Action<string?> done)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? preselectFile = !string.IsNullOrWhiteSpace(initialPath) && File.Exists(initialPath) ? Path.GetFullPath(initialPath) : null;
        string? initDir = preselectFile != null ? Path.GetDirectoryName(preselectFile) : (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath) ? initialPath : null);
        Directory.CreateDirectory(AppPaths.DataDirectory);

        string cur = new[] { initDir, _lastDir, AppPaths.DataDirectory, Path.Combine(user, "Downloads"), Environment.CurrentDirectory }
            .First(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))!;
        bool all = patterns == null || patterns.Length == 0;

        var pathBox = new TextBox { Text = cur, FontSize = 14 };
        var places = new ListBox { Width = 180, Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White };
        var list = new ListBox { Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White, FontSize = 15 };

        var pItems = new List<Item>();
        void AddPlace(string lbl, string? p) { if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) pItems.Add(new Item(p, lbl, true)); }
        AddPlace(Loc.T("place_appdata"), AppPaths.DataDirectory);
        AddPlace(Loc.T("place_downloads"), Path.Combine(user, "Downloads"));
        AddPlace(Loc.T("place_docs"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddPlace(Loc.T("place_desktop"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady)) AddPlace(d.Name.TrimEnd('\\'), d.RootDirectory.FullName);
        places.ItemsSource = pItems;

        void Load(string dir, string? selectFile = null)
        {
            if (!Directory.Exists(dir)) return;
            cur = _lastDir = Path.GetFullPath(dir);
            pathBox.Text = cur;
            var items = new List<Item>();
            if (Directory.GetParent(cur) is { } par) items.Add(new Item(par.FullName, "[..]", true));
            items.AddRange(Directory.GetDirectories(cur).OrderBy(x => x).Select(d => new Item(d, "[" + Path.GetFileName(d) + "]", true)));
            items.AddRange(Directory.GetFiles(cur).OrderBy(x => x).Where(f => all || patterns!.Any(p => f.EndsWith(p.TrimStart('*'), StringComparison.OrdinalIgnoreCase))).Select(f => new Item(f, Path.GetFileName(f), false)));
            list.ItemsSource = items;

            int idx = !string.IsNullOrEmpty(selectFile)
                ? items.FindIndex(x => !x.IsDir && x.Path.Equals(selectFile, StringComparison.OrdinalIgnoreCase))
                : -1;
            if (idx < 0) idx = items.FindIndex(x => !x.IsDir);
            list.SelectedIndex = idx >= 0 ? idx : (items.Count > 0 ? 0 : -1);
            if (list.SelectedIndex >= 0) list.ScrollIntoView(list.SelectedIndex);
        }

        void OpenSel() { if (list.SelectedItem is Item it) { if (it.IsDir) Load(it.Path); else done(it.Path); } }
        places.SelectionChanged += (_, _) => { if (places.SelectedItem is Item it) Load(it.Path); };
        list.DoubleTapped += (_, _) => OpenSel();
        list.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; OpenSel(); } else if (e.Key == Key.Escape) { e.Handled = true; done(null); } };
        pathBox.KeyDown += (_, e) => { if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(pathBox.Text)) Load(pathBox.Text.Trim()); };

        var filterBtn = new Button { Content = all ? Loc.T("filter_all") : string.Join(", ", patterns!), Padding = new Thickness(10, 6) };
        filterBtn.Click += (_, _) => { all = !all; filterBtn.Content = all ? Loc.T("filter_all") : string.Join(", ", patterns!); Load(cur); };
        var cancelBtn = new Button { Content = Loc.T("btn_cancel"), Padding = new Thickness(14, 8) }; cancelBtn.Click += (_, _) => done(null);
        var okBtn = new Button { Content = Loc.T("btn_open"), Padding = new Thickness(18, 8) }; okBtn.Click += (_, _) => OpenSel();

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(pathBox, 0); Grid.SetColumn(filterBtn, 1); top.Children.Add(pathBox); top.Children.Add(filterBtn);

        var mid = new Grid { ColumnDefinitions = new ColumnDefinitions("180,8,*"), Margin = new Thickness(0, 8, 0, 8) };
        Grid.SetColumn(places, 0); Grid.SetColumn(list, 2); mid.Children.Add(places); mid.Children.Add(list);

        var bot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { okBtn, cancelBtn } };
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(14) };
        Grid.SetRow(top, 0); Grid.SetRow(mid, 1); Grid.SetRow(bot, 2);
        grid.Children.Add(top); grid.Children.Add(mid); grid.Children.Add(bot);

        Load(cur, preselectFile);
        return grid;
    }
}