using Avalonia.Controls;
using Avalonia.Interactivity;

namespace StalkerUI;

public partial class ConnectionView : UserControl
{
    readonly ConnectionSettings _settings;
    ProviderList _provider = new();
    List<MacEntry> _macs = new();
    string _pickedPlaylistPath = "";
    List<PlaylistEntry> _pickedPlaylistEntries = new();

    public event Action<ConnectionSettings?>? Finished;

    public ConnectionView() : this(new ConnectionSettings()) { }

    public ConnectionView(ConnectionSettings settings)
    {
        InitializeComponent();
        SeedData.EnsureDefaults();
        _settings = settings;
        _provider = PortalStore.LoadProvider(settings);
        PortalBox.Text = settings.PortalUrl.Length > 0 ? settings.PortalUrl : _provider.Portal;
        RefreshFileInfo();
        FillMacs(settings.Mac);
    }

    public void FocusHost() => PortalBox.Focus();
    public void RaiseCancel() => Finished?.Invoke(null);
    void OnCancel(object? sender, RoutedEventArgs e) => Finished?.Invoke(null);

    void FillMacs(string selected)
    {
        _macs = _provider.Macs;
        var now = DateTime.Now;
        var items = new List<string> { Loc.T("conn_mac_auto") };
        items.AddRange(_macs.Select(m => $"{m.Mac}  ·  " + (m.IsExpired(now) ? Loc.T("conn_mac_expired") + " " + m.ExpiresText : Loc.T("valid_until", m.ExpiresText))));
        MacBox.ItemsSource = items;
        int idx = _macs.FindIndex(m => m.Mac.Equals(selected, StringComparison.OrdinalIgnoreCase));
        MacBox.SelectedIndex = idx >= 0 ? idx + 1 : 0;
    }

    void RefreshFileInfo()
    {
        ProviderInfo.Text = _provider.Macs.Count == 0
            ? Loc.T("conn_provider_none")
            : Loc.T("conn_provider_info", _provider.Macs.Count, _provider.ValidCount(DateTime.Now));
        var entriesList = _pickedPlaylistEntries.Count > 0 ? _pickedPlaylistEntries : Playlist.Load();
        var (entries, groups) = Playlist.Count(entriesList);
        PlaylistInfo.Text = entries == 0 ? "Optional (ohne Playlist: Portal-Genres werden verwendet)" : Loc.T("conn_playlist_info", entries, groups);
    }

    Task<string?> PickTextAsync(string title, params string[] patterns) => AvaloniaFilePicker.PickTextFileAsync(this, title, patterns);

    async void OnPickProvider(object? sender, RoutedEventArgs e)
    {
        try
        {
            var text = await PickTextAsync(Loc.T("conn_pick_provider"), "*.txt");
            if (text == null) return;
            var parsed = ProviderList.Parse(text);
            if (parsed.Macs.Count == 0) { ShowError(Loc.T("conn_err_provider")); return; }

            _provider = parsed;
            if (parsed.Portal.Length > 0) PortalBox.Text = parsed.Portal;
            ErrorText.IsVisible = false;
            RefreshFileInfo();
            FillMacs("");
        }
        catch (Exception ex) { AppLog.Write(ex); ShowError(ex.Message); }
    }

    async void OnPickPlaylist(object? sender, RoutedEventArgs e)
    {
        try
        {
            var initDir = !string.IsNullOrWhiteSpace(_settings.LastPlaylistDir) && Directory.Exists(_settings.LastPlaylistDir) ? _settings.LastPlaylistDir : null;
            var path = await AvaloniaFilePicker.PickFilePathAsync(this, Loc.T("conn_pick_playlist"), initDir, "*.m3u", "*.m3u8");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            var text = await File.ReadAllTextAsync(path, System.Text.Encoding.UTF8);
            var parsed = Playlist.Parse(text);
            if (parsed.Count == 0) { ShowError(Loc.T("conn_err_playlist")); return; }

            _pickedPlaylistPath = path;
            _pickedPlaylistEntries = parsed;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) _settings.LastPlaylistDir = dir;
            var (entries, groups) = Playlist.Count(parsed);
            PlaylistInfo.Text = Loc.T("conn_playlist_info", entries, groups);
            ErrorText.IsVisible = false;
        }
        catch (Exception ex) { AppLog.Write(ex); ShowError(ex.Message); }
    }

    void OnConnect(object? sender, RoutedEventArgs e)
    {
        var portal = (PortalBox.Text ?? "").Trim().TrimEnd('/');
        if (portal.Length == 0) { ShowError(Loc.T("conn_err_portal")); return; }
        if (!portal.Contains("://")) portal = "http://" + portal;
        if (!Uri.TryCreate(portal, UriKind.Absolute, out _)) { ShowError(Loc.T("conn_err_portal")); return; }
        if (_provider.Macs.Count == 0) { ShowError(Loc.T("conn_provider_none")); return; }

        int sel = MacBox.SelectedIndex;
        _settings.PortalUrl = portal;
        _settings.Mac = sel > 0 && sel - 1 < _macs.Count ? _macs[sel - 1].Mac : "";

        var portals = PortalStore.LoadAll(_settings);
        var active = portals.FirstOrDefault(p => p.PortalUrl.Trim().TrimEnd('/').Equals(portal, StringComparison.OrdinalIgnoreCase));
        var macLines = _provider.Macs.Select(m => m.Expires.HasValue ? $"{m.Mac}, {m.Expires.Value:yyyy-MM-dd HH:mm}" : m.Mac).ToList();
        if (macLines.Count == 0 && !string.IsNullOrWhiteSpace(_settings.Mac)) macLines.Add(_settings.Mac);

        if (active == null)
        {
            active = new PortalProfile { Name = Uri.TryCreate(portal, UriKind.Absolute, out var u) ? u.Host : portal, PortalUrl = portal, MacsText = string.Join(Environment.NewLine, macLines), PlaylistPath = _pickedPlaylistPath, SortBouquets = !PortalUrlHelper.IsLocalPortal(portal) };
            portals.Add(active);
        }
        else
        {
            active.MacsText = string.Join(Environment.NewLine, macLines);
            if (!string.IsNullOrEmpty(_pickedPlaylistPath)) active.PlaylistPath = _pickedPlaylistPath;
        }
        PortalStore.SaveAll(portals);
        if (_pickedPlaylistEntries.Count > 0) PortalStore.SavePlaylistEntries(active.Id, _pickedPlaylistEntries);

        Finished?.Invoke(_settings);
    }

    void ShowError(string text) { ErrorText.Text = text; ErrorText.IsVisible = true; }
}