using System.Globalization;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    string _channelFilter = "";
    public string ChannelFilter { get => _channelFilter; set { if (Set(ref _channelFilter, value ?? "")) { Raise(nameof(BouquetName)); _ = ReloadListAsync(null, 0, false); } } }
    public event Action? GlobalPlaylistImportRequested;
    public event Func<Func<Task>, Task>? MergeModalWorkRequested;
    public TaskCompletionSource? MergeCompletedTcs;
    bool _mergeProgressVisible;
    public bool MergeProgressVisible { get => _mergeProgressVisible; set => Set(ref _mergeProgressVisible, value); }
    bool _mergeCanCancel = true;
    public bool MergeCanCancel { get => _mergeCanCancel; set => Set(ref _mergeCanCancel, value); }
    string _mergeProgressTitle = Loc.T("merge_modal_title");
    public string MergeProgressTitle { get => _mergeProgressTitle; set => Set(ref _mergeProgressTitle, value); }
    string _mergeProgressText = "";
    public string MergeProgressText { get => _mergeProgressText; set => Set(ref _mergeProgressText, value); }
    public string LastConnectionError { get; set; } = "";
    double _mergeProgressValue;
    public double MergeProgressValue { get => _mergeProgressValue; set => Set(ref _mergeProgressValue, value); }
    double _mergeProgressMax = 1;
    public double MergeProgressMax { get => _mergeProgressMax; set => Set(ref _mergeProgressMax, value); }
    // ───────────── Bindbare Eigenschaften ─────────────

    public ConnectionSettings Settings => _settings;
    bool _modalDialogOpen;
    public bool ModalDialogOpen { get => _modalDialogOpen; set { if (Set(ref _modalDialogOpen, value)) Raise(nameof(MenuBackEnabled)); } }
    public bool MenuBackEnabled => !_modalDialogOpen;
    bool _isFullScreen;
    double _viewportHeight = 742;
    public bool IsFullScreen
    {
        get => _isFullScreen;
        set { if (_isFullScreen != value) { _isFullScreen = value; Raise(); Raise(nameof(ListMargin)); } }
    }
    public double ViewportHeight
    {
        get => _viewportHeight;
        set
        {
            if (value <= 100 || Math.Abs(_viewportHeight - value) < 1) return;
            _viewportHeight = value;
            int rows = Math.Max(10, (int)Math.Floor((ListHeight - 122) / 35.0));
            ChannelPager.SetPageSize(rows);
            EpgPager.SetPageSize(rows);
            EventPager.SetPageSize(Math.Max(4, rows / 3));
            Raise(nameof(ListHeight));
        }
    }
    public Avalonia.Thickness ListMargin => _isFullScreen ? new Avalonia.Thickness(128, 0) : new Avalonia.Thickness(24, 0);
    public double ListHeight => Math.Max(500, Math.Round(_viewportHeight * 0.93));
    public bool TopActionVisible => !string.IsNullOrEmpty(_topActionHint);
    string _topActionHint = "";
    public string TopActionHint { get => _topActionHint; private set { if (Set(ref _topActionHint, value)) { Raise(nameof(TopChannelText)); Raise(nameof(HintVisible)); Raise(nameof(TopActionVisible)); } } }
    bool _epgModalVisible, _epgPreloadComplete; double _epgModalProgress; string _epgModalStatus = "";
    public bool EpgModalVisible { get => _epgModalVisible; private set => Set(ref _epgModalVisible, value); }
    public double EpgModalProgress { get => _epgModalProgress; private set => Set(ref _epgModalProgress, value); }
    public string EpgModalStatus { get => _epgModalStatus; private set => Set(ref _epgModalStatus, value); }
    public UiMode Mode
    {
        get => _mode;
        private set
        {
            if (value == UiMode.Tv || value == UiMode.Menu) AllMode = false;
            if (value != UiMode.ChannelList) _pickerActive = false;   // Bouquetliste gehört zur Kanalliste
            ClearHover();
            if (value != UiMode.Tv)
            {
                CloseInfoBar();
                _numTimer.Stop();
                NumberBuffer = "";
                NumberPadVisible = false;
            }
            if (!Set(ref _mode, value)) return;
            _listTimer.Stop();
            if (value == UiMode.ChannelList && Current != null) ResetChannelListTimer();
            if (value != UiMode.ChannelList) { _favMoveMode = false; _favGrabbed = false; if (_channelFilter.Length > 0) _channelFilter = ""; }
            foreach (var n in new[] { nameof(ChannelListVisible), nameof(MenuVisible), nameof(EpgVisible),
                                      nameof(HintVisible), nameof(ListDescription) })
                Raise(n);
            RaiseFavMoveProps();
        }
    }

    public bool ChannelListVisible => Mode == UiMode.ChannelList;
    public bool MenuVisible => Mode == UiMode.Menu;
    public bool EpgVisible => Mode == UiMode.Epg;
    bool _isFullscreen;
    public bool IsFullscreen
    {
        get => _isFullscreen;
        set { if (Set(ref _isFullscreen, value)) { Raise(nameof(ChannelListColumns)); Raise(nameof(EpgListWidth)); Raise(nameof(EpgDetailWidth)); } }
    }
    public string ChannelListColumns => _isFullscreen ? "*,12,680" : "*,12,480";
    public double EpgListWidth => _isFullscreen ? 540 : 600;
    public double EpgDetailWidth => _isFullscreen ? 780 : 600;
    public bool HintVisible => Mode == UiMode.Tv && ((!InfoBarVisible && _hintsActive) || _topActionHint.Length > 0);

    public bool InfoBarVisible
    {
        get => _infoBarVisible;
        private set
        {
            if (!Set(ref _infoBarVisible, value)) return;
            if (!value) _infoHeld = false;      // Infobar weg: kein „Halten“ mehr (Maus kann nicht mehr darüber sein)
            Raise(nameof(HintVisible)); Raise(nameof(TopActionVisible));
            Raise(nameof(InfoLongVisible));
        }
    }

    public bool VolumeVisible { get => _volumeVisible; private set => Set(ref _volumeVisible, value); }
    public bool MessageVisible { get => _messageVisible; private set => Set(ref _messageVisible, value); }
    public string MessageText { get => _messageText; private set => Set(ref _messageText, value); }
    public string MenuTitle { get => _menuTitle; private set => Set(ref _menuTitle, value); }

    public string NumberBuffer
    {
        get => _numberBuffer;
        private set { if (Set(ref _numberBuffer, value)) Raise(nameof(NumberVisible)); }
    }
    public bool NumberVisible => NumberBuffer.Length > 0;

    public int Volume
    {
        get => _volume;
        private set { if (Set(ref _volume, value)) Raise(nameof(VolumeText)); }
    }

    public bool IsMuted
    {
        get => _muted;
        private set { if (Set(ref _muted, value)) Raise(nameof(VolumeText)); }
    }

    public string VolumeText => IsMuted ? Loc.T("vol_muted") : Loc.T("vol_text", Volume);

    public bool Connected
    {
        get => _connected;
        private set { if (Set(ref _connected, value)) Raise(nameof(StatusText)); }
    }

    /// <summary>Adresse des Portals (Host), z. B. „marvelhd.eu“.</summary>
    public string PortalText
    {
        get => _portalText;
        private set { if (Set(ref _portalText, value)) Raise(nameof(StatusText)); }
    }

    public string StatusText => Connected
        ? $"● {PortalText} · {_api?.Mac}"
        : _settings.IsConfigured ? Loc.T("status_not_connected") : Loc.T("status_not_configured");

    /// <summary>
    /// Infobar, links neben der Qualitätsmarke: Bouquet (Genre) des Senders, angemeldete MAC und deren Ablaufdatum,
    /// z. B. „DE DEUTSCHLAND · 00:1A:79:7C:6C:50 · gültig bis 21.08.2027“.
    /// </summary>
    public string InfoLineText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(Current?.BouquetRef)) parts.Add(Current!.BouquetRef);
            if (_api is { Mac.Length: > 0 } api)
            {
                parts.Add(api.Mac);
                if (api.ActiveEntry?.Expires is { } e) parts.Add(Loc.T("valid_until", e.ToString("d", Loc.Culture)));
                else if (api.AccountText.Length > 0) parts.Add(api.AccountText);
            }
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Qualitätsmarke aus dem Sendernamen („4K“, „FHD“, „HD“).</summary>
    public string QualityText => Current?.Quality ?? "";
    public bool QualityVisible => QualityText.Length > 0;

    bool UseStream => _video != null;

    public LibVLCSharp.Shared.MediaPlayer? MediaPlayer => (_video as VideoPlayer)?.MediaPlayer;

    /// <summary>Das aktive Video-Backend (für die passende Bildansicht: VideoView/SoftwareVideoView/MpvVideoView).</summary>
    public IVideoPlayer? Video => _video;
    public string BackdropHint => _video == null ? Loc.T("backdrop_novlc") : Loc.T("backdrop_wait");
    public Avalonia.Media.IBrush PanelBrush => _panelBrush;
    public Avalonia.Media.IBrush HeaderBrush => _headerBrush;

    public string CurrentName => Current?.Name ?? "";
    /// <summary>Oben mittig bei Mausbewegung über dem TV-Bild: Nummer und Name des laufenden Senders.</summary>
    public string TopChannelText
    {
        get
        {
            if (Current == null) return "";
            var real = Current.BouquetRef.StartsWith(SatPrefix) || string.IsNullOrWhiteSpace(Current.RawName) ? Current.Name : Current.RawName;
            return Current.Number > 0 ? $"{Current.Number}  {real}" : real;
        }
    }

    /// <summary>Dritte Zeile bei Mausbewegung über dem TV-Bild: verbleibende Laufzeit der laufenden Sendung.</summary>
    public string TopRemainingText => NowEvent is { } n
        ? Loc.T("remaining", Math.Max(0, (int)Math.Ceiling((n.End - DateTime.Now).TotalMinutes))) : "";
    public bool TopRemainingVisible => _settings.ShowRemaining && NowEvent != null;

    public string ChannelNumberText => Current is { Number: > 0 } c ? c.Number.ToString() : "–";
    public string Clock => DateTime.Now.ToString("HH:mm");
    public string ClockSeconds => DateTime.Now.ToString("HH:mm:ss");
    public bool ClockVisible => _settings.ShowClock;

    // Info: Langer EPG der laufenden Sendung (wie in der Kanalliste), erscheint über der Infobar
    public bool InfoLongVisible => InfoBarVisible && NowEvent != null;
    public string InfoLongTitle => NowEvent?.Title ?? "";
    /// <summary>
    /// Zeitzeile des Langen EPG: „Fr 20:15 – 21:00 · 45 min“; läuft die Sendung gerade, steht neben der Gesamtlaufzeit
    /// die Restlaufzeit („· noch 23 min“).
    /// </summary>
    static string TimesText(EpgEvent ev)
    {
        var now = DateTime.Now;
        var text = $"{ev.Start.ToString("ddd HH:mm", Loc.Culture)} – {ev.End:HH:mm} · {(int)ev.Duration.TotalMinutes} min";
        if (ev.Start <= now && now < ev.End)
            text += " · " + Loc.T("remaining", Math.Max(0, (int)Math.Ceiling((ev.End - now).TotalMinutes)));
        return text;
    }

    public string InfoLongTimes => NowEvent is { } n ? TimesText(n) : "";
    public string InfoLongText => NowEvent is { } n
        ? (string.IsNullOrWhiteSpace((n.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n")) ? Loc.T("epg_no_desc") : (n.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n")) : "";
    public string DateText => DateTime.Now.ToString(Loc.T("date_long"), Loc.Culture);

    EpgEvent? NowEvent => Current?.Now(DateTime.Now);
    EpgEvent? NextEvent => Current?.Next(DateTime.Now);

    public string NowTitle => NowEvent?.Title ?? (Current == null ? "" : Loc.T("epg_none"));
    public string NowTimes => NowEvent is { } n ? $"{n.Start:HH:mm} – {n.End:HH:mm}" : "";
    public string NextTitle => NextEvent?.Title ?? "";
    public string NextTimes => NextEvent is { } n ? $"{n.Start:HH:mm} – {n.End:HH:mm}" : "";
    public double Progress => NowEvent?.ProgressAt(DateTime.Now) ?? 0;
    public string RemainingText => NowEvent is { } n
        ? $"+{Math.Max(0, (int)Math.Ceiling((n.End - DateTime.Now).TotalMinutes))} min" : "";

    public string ActivePortalDisplayName => PortalStore.GetActivePortal(_settings)?.Name ?? (_portalText.Length > 0 ? _portalText : _settings.PortalHost.Host);
    public string BouquetName
    {
        get
        {
            int srcMode = PortalStore.ResolveEffectiveListMode(PortalStore.GetActivePortal(_settings));
            string tag = srcMode == 2 ? " [Global]" : (srcMode == 1 ? " [Playlist]" : "");
            var coreName = _favMoveMode ? Loc.T("fav_move_mode")
                : _pickerActive ? (_satMode ? "Sat-Bouquets" : Loc.T("bouquet_picker_title"))
                : _allMode ? Loc.T("bouquet_all")
                : _bouquets.Count > 0 ? _bouquets[_bouquet].Name
                : (_satMode ? "Sat-Bouquets" : Loc.T("bouquet_picker_title"));
            return coreName + tag + (_channelFilter.Length > 0 ? $"  [{_channelFilter}]" : "");
        }
    }
    public string SortText => ViewingAll ? "A–Z" : _sortByName ? Loc.T("opt_name") : Loc.T("opt_number");
    public string EpgChannelName => _epgChannel == null ? ""
        : _epgChannel.Number > 0 ? $"{_epgChannel.Number}  {_epgChannel.Name}" : _epgChannel.Name;

    // EPG-Bildschirm: Text der markierten Sendung (Langer EPG, volle Höhe)
    EpgEvent? SelectedEpgEvent => _epgHoverEvent ?? (EpgPager.Selected?.Tag as EpgEvent);
    public string EpgDetailTitle => SelectedEpgEvent?.Title ?? EpgPager.Selected?.Title ?? "";
    public string EpgDetailTimes => SelectedEpgEvent is { } ev ? TimesText(ev) : "";
    public string EpgDetailText => SelectedEpgEvent is { } ev
        ? (string.IsNullOrWhiteSpace((ev.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n")) ? Loc.T("epg_no_desc") : (ev.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n")) : "";

    public string DetailChannelName => _detailChannelName;
    public string DetailTitle => _detailTitle;
    public string DetailTimes => _detailEvent is { } ev ? TimesText(ev) : "";
    public string DetailText => _detailText;

    public string ListDescription => Mode switch
    {
        UiMode.ChannelList => (ChannelPager.Selected?.Tag as Channel)?.Now(DateTime.Now)?.Description ?? "",
        UiMode.Epg => (EpgPager.Selected?.Tag as EpgEvent)?.Description ?? "",
        _ => "",
    };

    void RefreshInfo()
    {
        foreach (var n in InfoProps) Raise(n);
    }
}
