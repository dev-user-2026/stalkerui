using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace StalkerUI;

public static class PortalSwitchDialog
{
    public static Task ShowAsync(Window owner, MainViewModel vm)
    {
        var activeUrl = vm.Settings.PortalUrl.Trim().TrimEnd('/');
        var others = PortalStore.LoadAll(vm.Settings)
            .Where(p => !p.PortalUrl.Trim().TrimEnd('/').Equals(activeUrl, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (others.Count == 0) return Task.CompletedTask;

        var dlg = new Window
        {
            Title = "Portal wechseln",
            Width = 460,
            Height = 320,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = SolidColorBrush.Parse("#FF162036"),
            Foreground = Brushes.White
        };

        var listBox = new ListBox
        {
            Background = SolidColorBrush.Parse("#FF0F172A"),
            Foreground = Brushes.White,
            FontSize = 16
        };

        foreach (var p in others)
        {
            int macCount = (p.MacsText ?? "").Split('\n').Count(l => l.Trim().Contains(':'));
            listBox.Items.Add(new ListBoxItem { Content = $"{p.Name}   ({macCount} MAC)", Tag = p });
        }
        listBox.SelectedIndex = 0;

        bool starting = false;
        async Task StartSelectedAsync()
        {
            if (starting || listBox.SelectedItem is not ListBoxItem { Tag: PortalProfile chosen }) return;
            starting = true;
            dlg.Close();
            await vm.ActivatePortalAsync(chosen);
        }

        listBox.DoubleTapped += async (_, _) => await StartSelectedAsync();
        listBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await StartSelectedAsync();
            }
        };

        var body = new Grid { Margin = new Thickness(16) };
        body.Children.Add(listBox);
        DialogChrome.Apply(dlg, "Portal wechseln", body);

        dlg.Opened += (_, _) =>
        {
            dlg.Activate();
            Dispatcher.UIThread.Post(() =>
            {
                listBox.Focus();
                listBox.ContainerFromIndex(0)?.Focus();
            }, DispatcherPriority.Input);
        };

        return dlg.ShowDialog(owner);
    }
}