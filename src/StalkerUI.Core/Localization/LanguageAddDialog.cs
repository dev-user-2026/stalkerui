using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace StalkerUI;

public static class LanguageAddDialog
{
    public static async Task<WorldLanguage?> ShowAsync(Control anchor)
    {
        var top = TopLevel.GetTopLevel(anchor);
        var tcs = new TaskCompletionSource<WorldLanguage?>();
        if (top is Window owner)
        {
            var dlg = new Window { Title = Loc.T("dlg_add_lang_title"), Width = 520, Height = 500, CanResize = false, ShowInTaskbar = false, SystemDecorations = SystemDecorations.None, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White };
            bool busy = false;
            Action<bool>? setBack = null;
            var body = BuildBody(r => { busy = false; setBack?.Invoke(true); tcs.TrySetResult(r); dlg.Close(); }, b => { busy = b; setBack?.Invoke(!b); }, out var listBox);
            dlg.Content = MobileDialogs.BuildWindowFrame(Loc.T("dlg_add_lang_title"), body, () => { if (!busy) { tcs.TrySetResult(null); dlg.Close(); } }, () => !busy, cb => setBack = cb);
            dlg.Opened += (_, _) => Dispatcher.UIThread.Post(() => { listBox.Focus(); listBox.ContainerFromIndex(0)?.Focus(); }, DispatcherPriority.Input);
            dlg.Closed += (_, _) => tcs.TrySetResult(null);
            await dlg.ShowDialog(owner);
            return await tcs.Task;
        }
        if (top?.Content is Panel rootPanel)
        {
            Control? ov = null;
            bool busy = false;
            Action<bool>? setBack = null;
            var body = BuildBody(r => { busy = false; if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(r); }, b => { busy = b; setBack?.Invoke(!b); }, out var listBox);
            ov = MobileDialogs.BuildChrome(Loc.T("dlg_add_lang_title"), body, () => { if (!busy) { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(null); } }, () => !busy, cb => setBack = cb);
            rootPanel.Children.Add(ov);
            listBox.Focus();
            return await tcs.Task;
        }
        return null;
    }

    static Control BuildBody(Action<WorldLanguage?> done, Action<bool> setBusy, out ListBox listOut)
    {
        var searchBox = new TextBox { Watermark = Loc.T("wm_search_lang"), FontSize = 15, IsTabStop = false };
        var listBox = listOut = new ListBox { Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White, FontSize = 16 };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, IsVisible = false };
        var statusLbl = new TextBlock { FontSize = 13, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), IsVisible = false };
        var dlBtn = new Button { Content = Loc.T("btn_download_lang"), Padding = new Thickness(16, 10), HorizontalAlignment = HorizontalAlignment.Right };

        void Filter()
        {
            var q = (searchBox.Text ?? "").Trim();
            var items = string.IsNullOrEmpty(q) ? LanguageCatalog.All
                : LanguageCatalog.All.Where(l => l.NativeName.Contains(q, StringComparison.OrdinalIgnoreCase) || l.Iso3.Contains(q, StringComparison.OrdinalIgnoreCase) || l.Iso2.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            listBox.ItemsSource = items;
            if (items.Count > 0) listBox.SelectedIndex = 0;
        }

        listBox.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<WorldLanguage>((l, _) =>
        {
            if (l == null) return new TextBlock();
            var img = new Image { Source = l.FlagBitmap, Width = 28, Height = 20, Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center };
            var iso = new TextBlock { Text = l.Iso3, FontWeight = FontWeight.Bold, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), Width = 44, VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = l.NativeName, VerticalAlignment = VerticalAlignment.Center };
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(4, 3), Children = { img, iso, name } };
        });

        searchBox.TextChanged += (_, _) => Filter();
        Filter();

        async void StartDownload()
        {
            if (listBox.SelectedItem is not WorldLanguage lang || !dlBtn.IsEnabled) return;
            dlBtn.IsEnabled = searchBox.IsEnabled = listBox.IsEnabled = false;
            setBusy(true);
            bar.IsVisible = statusLbl.IsVisible = true;
            try
            {
                await LanguageDownloader.DownloadAndInstallAsync(lang, (cur, tot) => Dispatcher.UIThread.Post(() =>
                {
                    bar.Maximum = Math.Max(1, tot); bar.Value = cur;
                    statusLbl.Text = Loc.T("msg_translating", cur, tot);
                }));
                done(lang);
            }
            catch (Exception ex) { statusLbl.Text = ex.Message; dlBtn.IsEnabled = searchBox.IsEnabled = listBox.IsEnabled = true; setBusy(false); }
        }

        dlBtn.Click += (_, _) => StartDownload();
        listBox.DoubleTapped += (_, _) => StartDownload();
        listBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; StartDownload(); } };

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,8,*,8,Auto,6,Auto,10,Auto"), Margin = new Thickness(16) };
        Grid.SetRow(searchBox, 0); Grid.SetRow(listBox, 2); Grid.SetRow(statusLbl, 4); Grid.SetRow(bar, 6); Grid.SetRow(dlBtn, 8);
        grid.Children.AddRange(new Control[] { searchBox, listBox, statusLbl, bar, dlBtn });
        return grid;
    }
}