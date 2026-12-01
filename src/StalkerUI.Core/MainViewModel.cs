using System.Globalization;
using Avalonia.Threading;

namespace StalkerUI;

public enum UiMode { Tv, ChannelList, Menu, Epg }

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{

    const string AllRef = "ALL";                                   // virtuelles Bouquet mit allen KanÃ¤len (alle Sender der Playlist)

    static readonly string[] InfoProps =
    {
        nameof(CurrentName), nameof(ChannelNumberText), nameof(NowTitle), nameof(NowTimes),
        nameof(NextTitle), nameof(NextTimes), nameof(Progress), nameof(RemainingText),
        nameof(Clock), nameof(DateText), nameof(ClockSeconds),
        nameof(InfoLineText), nameof(QualityText), nameof(QualityVisible), nameof(TopChannelText), nameof(TopRemainingText), nameof(TopRemainingVisible), nameof(InfoLongVisible), nameof(InfoLongTitle), nameof(InfoLongTimes), nameof(InfoLongText), nameof(DetailTimes), nameof(EpgDetailTimes),
    };

    sealed class MenuLevel { public string TitleKey = ""; public Func<List<Row>> Build = null!; public string Title = ""; public List<Row> Rows = new(); public int Index; }

    // Verbindung
    ConnectionSettings _settings = new();
    StalkerClient? _api;
    bool _connected;
    string _portalText = "";
    int _failures;
    bool _polling;

    // Senderdaten
    List<Bouquet> _bouquets = new();
    readonly Dictionary<string, List<Channel>> _services = new();
    int _bouquet;
    bool _sortByName;
    Channel? _zapTarget;
    bool _pendingPlay;

    // Video (LibVLC / libmpv)
    IVideoPlayer? _video;
    string? _backendNote;                                  // Hinweis, wenn das gewÃ¤hlte Video-Backend nicht startet
    string? _videoError;
    Avalonia.Media.IBrush _panelBrush = Avalonia.Media.Brushes.Transparent;
    Avalonia.Media.IBrush _headerBrush = Avalonia.Media.Brushes.Transparent;

    // UI-Zustand
    readonly Stack<MenuLevel> _menu = new();
    readonly int[] _settingSlots = { 1, 0, 1, 1 };         // Infobar-Dauer, Sortierung, Transparenz, Kanallisten-Timeout
    readonly int[] _listDurations = { 10, 15, 20, 30, 0 };
    readonly int[] _infoDurations = { 3, 5, 8, 10 };
    static readonly byte[] PanelAlphas = { 0xFA, 0xCC, 0x99, 0x66 };   // 0 / 20 / 40 / 60 % transparent
    UiMode _mode, _epgReturn;
    Channel? _epgChannel;
    bool _infoBarVisible, _volumeVisible, _messageVisible, _muted;
    string _messageText = "", _numberBuffer = "", _menuTitle = "";
    int _volume = 50, _ticks;

    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer _infoTimer = new();
    readonly DispatcherTimer _volTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer _msgTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly DispatcherTimer _numTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer _zapTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    readonly DispatcherTimer _listTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    public event Action? ExitRequested;
    public event Action<ConnectionSettings>? ConnectionDialogRequested;

    public Pager ChannelPager { get; } = new(18);
    public Pager EventPager { get; } = new(6);      // Sendungen des markierten Senders (rechts neben der Kanalliste)
    public Pager MenuPager { get; } = new(10);
    public Pager EpgPager { get; } = new(18);

    public Channel? Current { get; private set; }

    public MainViewModel()
    {
        foreach (var p in new[] { ChannelPager, MenuPager, EpgPager })
            p.PropertyChanged += (_, _) => Raise(nameof(ListDescription));

        ChannelPager.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Pager.Selected)) OnListSelectionChanged(); };
        EventPager.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Pager.Selected)) UpdateDetail(); };
        EpgPager.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Pager.Selected)) return;
            Raise(nameof(EpgDetailTitle));
            Raise(nameof(EpgDetailTimes));
            Raise(nameof(EpgDetailText));
        };
        _detailTimer.Tick += async (_, _) => await LoadDetailEpgAsync();
        _hoverEpgTimer.Tick += async (_, _) => await LoadHoverEpgAsync();
        _hoverClearTimer.Tick += (_, _) => { _hoverClearTimer.Stop(); ClearHover(); };

        _tick.Tick += (_, _) => OnTick();
        _infoTimer.Tick += (_, _) => { _infoTimer.Stop(); InfoBarVisible = false; };
        _volTimer.Tick += (_, _) => { _volTimer.Stop(); VolumeVisible = false; };
        _msgTimer.Tick += (_, _) => { _msgTimer.Stop(); MessageVisible = false; };
        _numTimer.Tick += (_, _) => { _numTimer.Stop(); CommitNumber(); };
        _zapTimer.Tick += async (_, _) => await SendZapAsync();
        _listTimer.Tick += (_, _) => { _listTimer.Stop(); if (Mode == UiMode.ChannelList && Current != null) Mode = UiMode.Tv; };
        var startSettings = ConnectionSettings.Load();
        Loc.SetLanguage(startSettings.Language);   // vor der ersten Meldung/OberflÃ¤che

        // Video-Backend: libmpv (Prototyp, nur Desktop) oder LibVLC; startet mpv nicht, wird LibVLC verwendet
        IVideoPlayer? player = null;
        if (startSettings.VideoBackend == "mpv" && !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
        {
            try { player = new MpvPlayer(); }
            catch (Exception ex)
            {
                AppLog.Write(ex);
                _backendNote = Loc.T("msg_mpv_fallback", ex.GetBaseException().Message);
            }
        }
        try { player ??= new VideoPlayer(startSettings.AudioOutput); }
        catch (Exception ex) { _videoError = ex.Message; }

        if (player != null)
        {
            _video = player;
            _video.Error += () => Dispatcher.UIThread.Post(OnStreamError);
            _video.VideoStarted += () => Dispatcher.UIThread.Post(OnVideoStarted);
            _video.AudioStalled += () => Dispatcher.UIThread.Post(() =>
            {
                SetPhaseHint("Bild ohne Ton â†’ MAC-Wechsel â€¦");
                OnStreamError();
            });
        }

        _hintTimer.Tick += (_, _) =>
        {
            _hintTimer.Stop();
            _hintsActive = false;
            Raise(nameof(HintVisible));
        };
        _hintTimer.Start();                       // beim Start kurz sichtbar

        Loc.SetLanguage(ConnectionSettings.Load().Language);   // vor dem Aufbau der OberflÃ¤che
        Loc.Changed += OnLanguageChanged;

        UpdateBrushes();
        _tick.Start();
    }

    public void Dispose()
    {
        foreach (var t in new[] { _tick, _infoTimer, _volTimer, _msgTimer, _numTimer, _zapTimer, _listTimer, _hintTimer, _detailTimer, _hoverEpgTimer, _hoverClearTimer })
            t.Stop();
        Loc.Changed -= OnLanguageChanged;
        _xmltvCts?.Cancel();
        _api?.Dispose();
        _video?.Dispose();
    }
}
