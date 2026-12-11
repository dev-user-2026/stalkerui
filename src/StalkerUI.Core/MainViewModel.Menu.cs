namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Menü ─────────────

    void OpenMainMenu()
    {
        ModalDialogOpen = false;
        InfoBarVisible = false;
        CloseInfoBar();
        _menu.Clear();
        PushMenu("menu_main", MainRows);
        Mode = UiMode.Menu;
    }

    /// <summary>Neue Menüebene; Titel (Schlüssel) und Zeilen werden beim Sprachwechsel neu aufgebaut.</summary>
    void PushMenu(string titleKey, Func<List<Row>> build)
    {
        if (_menu.Count > 0) _menu.Peek().Index = MenuPager.Index;
        var level = new MenuLevel { TitleKey = titleKey, Build = build, Title = Loc.T(titleKey), Rows = build() };
        _menu.Push(level);
        MenuTitle = level.Title;
        MenuPager.Load(level.Rows, 0);
    }

    /// <summary>Sprachwechsel: alle Anzeigetexte neu lesen und ein offenes Menü neu aufbauen.</summary>
    void OnLanguageChanged()
    {
        SyncFavoritesBouquet();
        foreach (var p in new[] { nameof(F1Text), nameof(SortText), nameof(BouquetName), nameof(StatusText), nameof(VolumeText) }) Raise(p);                       // alle gebundenen Texte neu abfragen
        if (_menu.Count == 0) return;

        int index = MenuPager.Index;
        foreach (var level in _menu)
        {
            level.Title = Loc.T(level.TitleKey);
            level.Rows = level.Build();
        }
        var top = _menu.Peek();
        top.Index = index;
        MenuTitle = top.Title;
        MenuPager.Load(top.Rows, index);
    }

    public void MenuBack()
    {
        if (_menu.Count <= 1) { CloseMenu(); return; }
        _menu.Pop();
        var top = _menu.Peek();
        MenuTitle = top.Title;
        MenuPager.Load(top.Rows, top.Index);
    }

    public void CloseMenu()
    {
        _menu.Clear();
        Mode = UiMode.Tv;
    }

        int _savedMenuIndex;
    public void SaveMenuSelection() => _savedMenuIndex = MenuPager.Index;
    public void ReopenMainMenu()
    {
        if (Mode != UiMode.Menu) ToggleMenu();
        if (_savedMenuIndex >= 0 && _savedMenuIndex < MenuPager.AllRows.Count)
            MenuPager.Move(_savedMenuIndex - MenuPager.Index);
    }

    public string GetPortalInfoSummary() => string.Join(Environment.NewLine, InfoRows().Select(r => $"{r.Title}: {r.Right}"));

    List<Row> MainRows()
    {
        var activeName = PortalStore.LoadAll(_settings)
            .FirstOrDefault(p => p.PortalUrl.Trim().Equals(_settings.PortalUrl.Trim(), StringComparison.OrdinalIgnoreCase))?.Name
            ?? _settings.PortalHost.Host;
        return new()
        {
            new Row { Left = "1", Title = Loc.T("menu_settings"), Right = "\u203A", Action = () => PushMenu("menu_settings", SettingsRows) },
            new Row { Left = "2", Title = Loc.T("menu_portals"), Right = $"{activeName} ›", Action = () => { SaveMenuSelection(); CloseMenu(); PortalManagerRequested?.Invoke(); } },
            new Row { Left = "3", Title = Loc.T("menu_central_playlist"), Right = File.Exists(AppPaths.PlaylistFile) ? Loc.T("fmt_entries", Playlist.Parse(File.ReadAllText(AppPaths.PlaylistFile)).Count) + " ›" : "Keine ›", Action = () => { SaveMenuSelection(); CloseMenu(); CentralPlaylistRequested?.Invoke(); } },
            new Row { Left = "4", Title = Loc.T("menu_update_all_epg"), Action = () => { CloseMenu(); _ = UpdateAllPortalsEpgAsync(); } },
            new Row { Left = "5", Title = Loc.T("menu_restart_playback"), Action = () => { CloseMenu(); RestartPlayback(); } },
            new Row
            {
                Left = "6", Title = Loc.T("menu_reload_lists"),
                Right = _cacheSavedAt?.ToString("g", Loc.Culture) ?? "",
                Action = () => { CloseMenu(); _ = ReloadChannelListsAsync(); },
            },
            new Row { Left = "7", Title = Loc.T("menu_sat_import"), Right = _satBouquets.Count > 0 ? $"{_satBouquets.Count} Bouquets" : "", Action = () => { SaveMenuSelection(); CloseMenu(); SatImportDialogRequested?.Invoke(); } },
            new Row { Left = "8", Title = Loc.T("menu_keys"), Right = "\u203A", Action = () => PushMenu("menu_keys", KeyRows) },
            new Row { Left = "9", Title = Loc.T("menu_version"), Right = AppInfo.Version },
        };
    }

    Row Cycle(string key, string title, string[] options, int slot, Action? changed = null)
    {
        var row = new Row { Left = key, Title = title, Tag = slot };
        void Update() => row.Right = $"‹ {options[_settingSlots[slot]]} ›";
        Update();
        row.LeftAction = () => { _settingSlots[slot] = (_settingSlots[slot] - 1 + options.Length) % options.Length; Update(); changed?.Invoke(); };
        row.Action = () =>
        {
            _settingSlots[slot] = (_settingSlots[slot] + 1) % options.Length;
            Update();
            changed?.Invoke();
        };
        return row;
    }

    Row ClockRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_clock") };
        void Update() => row.Right = $"‹ {Loc.T(_settings.ShowClock ? "opt_on" : "opt_off")} ›";
        Update();
        row.Action = () => { ToggleClock(); Update(); };
        return row;
    }

    Row RemainingRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_remaining") };
        void Update() => row.Right = $"‹ {Loc.T(_settings.ShowRemaining ? "opt_on" : "opt_off")} ›";
        Update();
        row.Action = () =>
        {
            _settings.ShowRemaining = !_settings.ShowRemaining;
            _settings.Save();
            Raise(nameof(TopRemainingVisible));
            Update();
        };
        return row;
    }

    Row LanguageRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_language"), Right = $"‹ {Loc.Current.Name} ›", Tag = -1 };
        row.Action = () =>
        {
            var next = Loc.Next();
            _settings.Language = next.Code;
            _settings.Save();
            Loc.SetLanguage(next.Code);
        };
        return row;
    }

    static readonly string[] VideoBackends = { "", "mpv" };

    Row VideoBackendRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_video_backend") };
        void Update() => row.Right = $"‹ {(_settings.VideoBackend == "mpv" ? "mpv" : "LibVLC")} ›";
        Update();
        row.Action = () =>
        {
            int i = Array.IndexOf(VideoBackends, _settings.VideoBackend);
            _settings.VideoBackend = VideoBackends[(i + 1) % VideoBackends.Length];
            _settings.Save();
            Update();
            Notify(Loc.T("msg_restart_needed"));
        };
        return row;
    }

    static readonly string[] AudioOutputs = { "", "opensles", "audiotrack" };

    Row AudioOutputRow(string key)
    {
        string Label(string v) => v switch { "opensles" => "OpenSL ES", "audiotrack" => "AudioTrack", _ => Loc.T("opt_auto") };
        var row = new Row { Left = key, Title = Loc.T("menu_audio_output") };
        void Update() => row.Right = $"‹ {Label(_settings.AudioOutput)} ›";
        Update();
        row.Action = () =>
        {
            int i = Array.IndexOf(AudioOutputs, _settings.AudioOutput);
            _settings.AudioOutput = AudioOutputs[(i + 1) % AudioOutputs.Length];
            _settings.Save();
            Update();
            Notify(Loc.T("msg_restart_needed"));
        };
        return row;
    }

    List<Row> SettingsRows() => new List<Row>
    {
        Cycle("1", Loc.T("menu_infobar_dur"), new[] { "3 s", "5 s", "8 s", "10 s" }, 0),
        Cycle("8", Loc.T("menu_chanlist_timeout"), new[] { "10 s", "15 s", "20 s", "30 s", Loc.T("opt_off_never") }, 3, () => { _settings.ChannelListTimeout = _settingSlots[3]; _settings.Save(); }),
        Cycle("2", Loc.T("menu_transparency"), new[] { "0 %", "20 %", "40 %", "60 %" }, 2, () =>
        {
            UpdateBrushes();
            _settings.Transparency = _settingSlots[2];
            _settings.Save();
        }),
        ClockRow("3"),
        RemainingRow("4"),
        Cycle("5", Loc.T("menu_sort"), new[] { Loc.T("opt_number"), Loc.T("opt_name") }, 1, () =>
        {
            _sortByName = _settingSlots[1] == 1;
            Raise(nameof(SortText));
        }),
        LanguageRow("6"),
        new Row { Left = "9", Title = Loc.T("menu_add_language"), Right = "\u203A", Action = () => { SaveMenuSelection(); CloseMenu(); AddLanguageRequested?.Invoke(); } },
        new Row { Left = "10", Title = Loc.T("menu_remote_learn"), Right = "\u203A", Action = () => { SaveMenuSelection(); CloseMenu(); RemoteLearnRequested?.Invoke(); } },
    }.Concat(OperatingSystem.IsAndroid() ? new[] { AudioOutputRow("7") } : new[] { VideoBackendRow("7") }).ToList();

    List<Row> InfoRows()
    {
        var (host, port) = _settings.PortalHost;
        var provider = ProviderList.Load();
        var expires = _api?.ActiveEntry?.Expires;
        return new List<Row>
        {
            new Row { Title = Loc.T("info_version"), Right = AppInfo.Version },
            new Row { Title = Loc.T("info_portal"), Right = $"{host}:{port}" },
            new Row { Title = Loc.T("info_mac"), Right = _api?.Mac ?? "–" },
            new Row { Title = Loc.T("info_valid_until"), Right = expires?.ToString("g", Loc.Culture) ?? (_api?.AccountText is { Length: > 0 } t ? t : "–") },
            new Row { Title = Loc.T("info_macs"), Right = Loc.T("info_macs_value", provider.Macs.Count, provider.ValidCount(DateTime.Now)) },
            new Row { Title = Loc.T("info_playlist"), Right = Loc.T("info_playlist_value", _bouquets.Count, ChannelTotal) },
            new Row { Title = Loc.T("info_matched"), Right = $"{_matched} / {ChannelTotal}" },
            new Row { Title = Loc.T("info_epg"), Right = _xmltv == null ? "–" : Loc.T("info_epg_value", _xmltv.Events.Count, _xmltv.SavedAt.ToString("g", Loc.Culture)) },
        };
    }

    List<Row> KeyRows() => new() { new Row { Title = Loc.T("k_zap"), Right = "\u2191 / \u2193" }, new Row { Title = Loc.T("k_volume"), Right = Loc.T("k_volume_r") }, new Row { Title = Loc.T("k_mute"), Right = Loc.T("k_mute_r") }, new Row { Title = Loc.T("k_chanlist"), Right = "Enter" }, new Row { Title = Loc.T("bouquet_all"), Right = Loc.T("k_allchan_r") }, new Row { Title = Loc.T("menu_main"), Right = Loc.T("k_mainmenu_r") }, new Row { Title = Loc.T("k_infobar"), Right = "I" }, new Row { Title = "EPG", Right = "E" }, new Row { Title = Loc.T("k_direct"), Right = Loc.T("k_direct_r") }, new Row { Title = Loc.T("k_colors"), Right = "F1 / F2 / F3 / F4" }, new Row { Title = Loc.T("k_fullscreen"), Right = "F11" }, new Row { Title = Loc.T("menu_quit"), Right = Loc.T("k_quit_r") }, new Row { Title = Loc.T("k_mouse"), Right = Loc.T("k_mouse_r") }, new Row { Title = Loc.T("k_mouse_right"), Right = Loc.T("k_mouse_right_r") }, new Row { Title = Loc.T("k_mouse_mid"), Right = Loc.T("k_mouse_mid_r") }, new Row { Title = Loc.T("k_clock"), Right = Loc.T("k_clock_r") } };
}
