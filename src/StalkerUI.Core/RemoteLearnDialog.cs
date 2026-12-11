using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace StalkerUI;

public static class RemoteLearnDialog
{
    sealed record ActionRow(RemoteActionDef Def, string DisplayName, string BoundText)
    {
        public override string ToString() => $"{DisplayName,-24}  →  {BoundText}";
    }

    public static async Task ShowAsync(Control anchor)
    {
        var top = TopLevel.GetTopLevel(anchor);
        var tcs = new TaskCompletionSource();
        bool capturing = false;
        Action<Key, PhysicalKey>? onCaptured = null;

        void AttachCapture(InputElement target) => target.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (!capturing) return;
            e.Handled = true;
            if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt) return;
            capturing = false;
            onCaptured?.Invoke(e.Key, e.PhysicalKey);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        if (top is Window owner)
        {
            var dlg = new Window { Title = Loc.T("dlg_remote_title"), Width = 540, Height = 520, CanResize = false, ShowInTaskbar = false, SystemDecorations = SystemDecorations.None, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = SolidColorBrush.Parse("#FF162036"), Foreground = Brushes.White };
            AttachCapture(dlg);
            var body = BuildBody(c => capturing = c, cb => onCaptured = cb, () => { tcs.TrySetResult(); dlg.Close(); }, out var listBox);
            dlg.Content = MobileDialogs.BuildWindowFrame(Loc.T("dlg_remote_title"), body, () => { if (!capturing) { tcs.TrySetResult(); dlg.Close(); } }, () => !capturing);
            dlg.Opened += (_, _) => Dispatcher.UIThread.Post(() => { listBox.Focus(); listBox.ContainerFromIndex(0)?.Focus(); }, DispatcherPriority.Input);
            dlg.Closed += (_, _) => tcs.TrySetResult();
            await dlg.ShowDialog(owner); await tcs.Task; return;
        }
        if (top?.Content is Panel rootPanel)
        {
            Control? ov = null; AttachCapture(rootPanel);
            var body = BuildBody(c => capturing = c, cb => onCaptured = cb, () => { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(); }, out var listBox);
            ov = MobileDialogs.BuildChrome(Loc.T("dlg_remote_title"), body, () => { if (!capturing) { if (ov != null) rootPanel.Children.Remove(ov); tcs.TrySetResult(); } }, () => !capturing);
            rootPanel.Children.Add(ov); listBox.Focus(); await tcs.Task;
        }
    }

    static Control BuildBody(Action<bool> setCapturing, Action<Action<Key, PhysicalKey>> registerCapture, Action close, out ListBox listOut)
    {
        var listBox = listOut = new ListBox { Background = SolidColorBrush.Parse("#FF0F172A"), Foreground = Brushes.White, FontSize = 15, FontFamily = new FontFamily("Consolas, DejaVu Sans Mono, monospace") };
        var statusLbl = new TextBlock { Text = Loc.T("rem_hint_idle"), FontSize = 14, Foreground = SolidColorBrush.Parse("#FF9DB7E0"), TextWrapping = TextWrapping.Wrap, MinHeight = 38 };
        var learnBtn = new Button { Content = Loc.T("btn_rem_learn"), Padding = new Thickness(14, 8) };
        var clearBtn = new Button { Content = Loc.T("btn_rem_clear"), Padding = new Thickness(12, 8) };
        var resetBtn = new Button { Content = Loc.T("btn_rem_reset"), Padding = new Thickness(12, 8) };
        var closeBtn = new Button { Content = Loc.T("btn_close"), Padding = new Thickness(14, 8) };

        void RefreshList(int keepIdx = -1)
        {
            int idx = keepIdx >= 0 ? keepIdx : Math.Max(0, listBox.SelectedIndex);
            var rows = RemoteKeyMapper.Actions.Select(a => new ActionRow(a, Loc.T(a.LabelKey) == a.LabelKey ? a.FallbackLabel : Loc.T(a.LabelKey), RemoteKeyMapper.DescribeBinding(a.Id))).ToList();
            listBox.ItemsSource = rows;
            if (rows.Count > 0) listBox.SelectedIndex = Math.Clamp(idx, 0, rows.Count - 1);
        }
        void SetEn(bool en) => learnBtn.IsEnabled = clearBtn.IsEnabled = resetBtn.IsEnabled = closeBtn.IsEnabled = listBox.IsEnabled = en;
        registerCapture((k, pk) => { SetEn(true); if (listBox.SelectedItem is ActionRow r) { RemoteKeyMapper.SetBinding(r.Def.Id, k, pk); statusLbl.Foreground = SolidColorBrush.Parse("#FF81C784"); statusLbl.Text = Loc.T("rem_learned", r.DisplayName, RemoteKeyMapper.DescribeBinding(r.Def.Id)); RefreshList(listBox.SelectedIndex); } Dispatcher.UIThread.Post(() => listBox.Focus(), DispatcherPriority.Input); });
        void StartLearn() { if (listBox.SelectedItem is not ActionRow r) return; SetEn(false); statusLbl.Foreground = SolidColorBrush.Parse("#FFFDD835"); statusLbl.Text = Loc.T("rem_press_key", r.DisplayName); setCapturing(true); }

        learnBtn.Click += (_, _) => StartLearn(); listBox.DoubleTapped += (_, _) => StartLearn(); listBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; StartLearn(); } };
        clearBtn.Click += (_, _) => { if (listBox.SelectedItem is ActionRow r) { RemoteKeyMapper.ClearBinding(r.Def.Id); statusLbl.Foreground = SolidColorBrush.Parse("#FF9DB7E0"); statusLbl.Text = Loc.T("rem_cleared", r.DisplayName); RefreshList(listBox.SelectedIndex); } };
        resetBtn.Click += (_, _) => { RemoteKeyMapper.ResetAll(); statusLbl.Foreground = SolidColorBrush.Parse("#FF9DB7E0"); statusLbl.Text = Loc.T("rem_reset_done"); RefreshList(listBox.SelectedIndex); };
        closeBtn.Click += (_, _) => close();
        RefreshList(0);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { learnBtn, clearBtn, resetBtn, closeBtn } };
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,10,Auto,10,Auto"), Margin = new Thickness(16) };
        Grid.SetRow(listBox, 0); Grid.SetRow(statusLbl, 2); Grid.SetRow(btnRow, 4);
        grid.Children.AddRange(new Control[] { listBox, statusLbl, btnRow });
        return grid;
    }
}