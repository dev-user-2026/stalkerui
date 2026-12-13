using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace StalkerUI;

public static class DialogChrome
{
    public static void Apply(Window win, string title, Control body, bool showClose = true)
    {
        win.Title = title;
        win.Focusable = true;
        win.SystemDecorations = SystemDecorations.None;
        win.ShowInTaskbar = false;
        win.ExtendClientAreaToDecorationsHint = true;

        if (!double.IsNaN(win.Height) && win.Height > 0)
            win.Height += 42;
        else
            win.SizeToContent = SizeToContent.Height;

        bool backEnabled = true;
        win.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (e.Key is Key.Escape or Key.Back) { e.Handled = true; if (showClose && backEnabled) win.Close(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);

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
            Content = new Viewbox { Width = 18, Height = 18, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M20,11H7.83L13.42,5.41L12,4L4,12L12,20L13.41,18.59L7.83,13H20V11Z"), Fill = Brushes.White, Stretch = Stretch.Uniform } },
            Width = 42,
            Height = 46,
            Padding = new Thickness(0),
            FontSize = 15,
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        closeBtn.Click += (_, _) => { if (showClose && backEnabled) win.Close(); };
        void SetWinBack(bool en) { backEnabled = en; closeBtn.IsEnabled = en; closeBtn.Opacity = en ? 1.0 : 0.35; if (closeBtn.Content is Control c) c.Opacity = en ? 1.0 : 0.35; }
        win.Tag = (Action<bool>)SetWinBack;

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Height = 46,
            Background = SolidColorBrush.Parse("#FF0F172A")
        };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) win.BeginMoveDrag(e); };
        Grid.SetColumn(closeBtn, 0);
        Grid.SetColumn(titleText, 1);
        if (showClose) header.Children.Add(closeBtn);
        header.Children.Add(titleText);

        var outer = new Border
        {
            BorderBrush = SolidColorBrush.Parse("#FF334155"),
            BorderThickness = new Thickness(1),
            Background = SolidColorBrush.Parse("#FF162036")
        };

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(body);
        outer.Child = dock;
        win.Content = outer;
    }
}