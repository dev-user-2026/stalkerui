using Avalonia.Controls;

namespace StalkerUI;

/// <summary>Modaler Dialog für die Verbindungsdaten (Desktop); der Inhalt ist die <see cref="ConnectionView"/>.</summary>
public sealed class ConnectionDialog : Window
{
    public ConnectionDialog(ConnectionSettings settings)
    {
        Title = Loc.T("conn_title");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var view = new ConnectionView(settings);
        view.Finished += result => Close(result);
        Content = view;
        Opened += (_, _) => view.FocusHost();
    }
}
