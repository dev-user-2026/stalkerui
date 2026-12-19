using System.Net;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Start / Verbindung ─────────────

    public async Task StartAsync()
    {
        SeedData.EnsureDefaults();
        PortalLog.ResetSession();                       // erster Start: mitgelieferte provider.txt / playlist.m3u in den Datenordner
        _settings = ConnectionSettings.Load();
        var osIso = string.IsNullOrEmpty(_settings.Language) ? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _settings.Language;
        {
            var langFile = Path.Combine(AppPaths.LanguagesDirectory, $"{osIso.ToLowerInvariant()}.json"); if (!Loc.Available.Any(l => l.Code.Equals(osIso, StringComparison.OrdinalIgnoreCase)) && !File.Exists(langFile) && LanguageCatalog.FindByIso2(osIso) is { } osLang)
            {
                async Task DownloadOsLangAsync()
                {
                    MergeProgressTitle = osLang.LoadingText;
                    MergeProgressMax = 100;
                    MergeProgressValue = 0;
                    MergeProgressText = osLang.LoadingText;
                    MergeCanCancel = false;
                    MergeProgressVisible = true;
                    try
                    {
                        await LanguageDownloader.DownloadAndInstallAsync(osLang, (cur, tot) =>
                            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            {
                                MergeProgressMax = Math.Max(1, tot);
                                MergeProgressValue = cur;
                                MergeProgressText = $"{osLang.LoadingText} ({cur}/{tot})";
                            }));
                    }
                    catch (Exception ex) { AppLog.Write(ex); }
                    finally { MergeProgressVisible = false; MergeCanCancel = true; }
                }
                MergeProgressTitle = osLang.LoadingText; MergeCanCancel = false; if (MergeModalWorkRequested != null) await MergeModalWorkRequested.Invoke(DownloadOsLangAsync); else await DownloadOsLangAsync();
            }
        }
        Loc.SetLanguage(_settings.Language);
        Raise(nameof(ClockVisible));
        _settingSlots[2] = Math.Clamp(_settings.Transparency, 0, PanelAlphas.Length - 1);
        _settingSlots[3] = Math.Clamp(_settings.ChannelListTimeout, 0, _listDurations.Length - 1);
        UpdateBrushes();

        if (!_settings.IsConfigured)                     // Portal-Adresse steht in der ersten Zeile von provider.txt
        {
            var portal = ProviderList.Load().Portal;
            if (portal.Length > 0) { _settings.PortalUrl = portal; _settings.Save(); }
        }
        Raise(nameof(StatusText));
        if (!_settings.IsConfigured) { RequestConnectionDialog(); return; }
        if (_services.Count == 0 && ChannelCache.LoadFallback(_settings) is { } preCache)
            await RestoreFromCacheAsync(preCache);
        await ConnectAsync(reopenDialogOnFail: false);
    }

    public async Task ApplySettingsAsync(ConnectionSettings s)
    {
        _settings = s;
        _settings.Save();
        await ConnectAsync(reopenDialogOnFail: true);
    }

    public event Action? PortalManagerRequested;
    public event Action? AddLanguageRequested;
    public event Action? RemoteLearnRequested;

    public async Task UpdateAllPortalsEpgAsync()
    {
        _epgBulk = null;
        _epgBulkAt = DateTime.MinValue;
        await UpdateXmltvAsync(manual: true);
        ApplyXmltvAll();
        ShareSiblingEpg();
        RefreshAllViewsAfterEpg();
        StartBackgroundEpgPreload(forceRefresh: true);
    }

    public async Task ActivatePortalAsync(PortalProfile p)
    {
        PortalStore.ApplyToProviderFile(p);
        var parsed = ProviderList.Load();
        _settings.PortalUrl = p.PortalUrl.Trim();
        var keepActive = !string.IsNullOrWhiteSpace(_settings.ActiveMac) && parsed.Macs.Any(m => m.Mac.Equals(_settings.ActiveMac, StringComparison.OrdinalIgnoreCase) && !m.IsExpired(DateTime.Now));
        _settings.Mac = keepActive ? _settings.ActiveMac : "";
        int nextMode = PortalStore.ResolveEffectiveListMode(p);
        var (savedModeB, savedModeCh) = PortalStore.LoadPortalChannelState(_settings, nextMode);
        _settings.LastBouquet = savedModeB;
        _settings.LastChannel = savedModeCh;
        _settings.Save();
        _satMode = false;
        _bouquets.Clear();
        _stalkerBouquets.Clear();
        _services.Clear();
        Current = null;
        Raise(nameof(BouquetName));
        Raise(nameof(SatMode));
        await ConnectAsync(reopenDialogOnFail: false);
    }
    async Task RestoreFromCacheAsync(ChannelCache cache)
    {
        _bouquets = cache.Bouquets;
        _services.Clear();
        foreach (var (k, l) in cache.Services)
            _services[k] = l.Select(c => new Channel
            {
                Number = c.Number,
                Name = ChannelKey.CleanTitle(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName),
                RawName = string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName,
                Ref = c.Ref,
                BouquetRef = c.BouquetRef,
                Url = c.Url,
                PortalId = c.PortalId,
                Cmd = c.Cmd,
                TvgId = c.TvgId
            }).ToList();

        FinishLists(cache.SavedAt, cache.Matched);

        int idx = !string.IsNullOrEmpty(_settings.LastBouquet)
            ? _bouquets.FindIndex(b => b.Ref == _settings.LastBouquet && _services.TryGetValue(b.Ref, out var sl) && sl.Count > 0)
            : -1;
        if (idx < 0)
            idx = _bouquets.FindIndex(b => b.Ref != AllRef && b.Ref != FavRef && _services.TryGetValue(b.Ref, out var sl) && sl.Count > 0);
        if (idx < 0)
            idx = _bouquets.FindIndex(b => _services.TryGetValue(b.Ref, out var sl) && sl.Count > 0);

        _bouquet = Math.Max(0, idx);
        if (_bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref != AllRef)
            AllMode = false;

        var list = await GetChannelsAsync(_bouquet);
        var bRef = (_bouquet >= 0 && _bouquet < _bouquets.Count) ? _bouquets[_bouquet].Ref : "";
        _settings.BouquetLast.TryGetValue(bRef, out var bLast);
        var target = !string.IsNullOrEmpty(bLast) ? bLast : _settings.LastChannel;

        Current = (!string.IsNullOrEmpty(target)
            ? list.FirstOrDefault(c => c.Ref == target || ChannelKey.Of(c.Ref) == ChannelKey.Of(target))
            : null) ?? list.FirstOrDefault();

        Raise(nameof(BouquetName));
        Raise(nameof(SortText));
        RefreshInfo();
    }
    void RequestConnectionDialog() => ConnectionDialogRequested?.Invoke(_settings.Clone());

    async Task ConnectAsync(bool reopenDialogOnFail)
    {
        _api?.Dispose();
        _api = null;
        _video?.Stop();
        Connected = false;
        Raise(nameof(BackdropHint));
        Notify(Loc.T("msg_connecting"));

        try
        {
            var provider = ProviderList.Load();
            var macs = provider.Candidates(_settings.Mac, _settings.ActiveMac, DateTime.Now);
            if (macs.Count == 0) throw new InvalidOperationException(Loc.T("err_no_mac_list"));

            bool isInitialScan = ChannelCache.Load(_settings) == null;
            bool needModal = isInitialScan && Playlist.Load().Count == 0 && MergeModalWorkRequested != null;

            async Task ConnectAndLoadAsync()
            {
                var api = new StalkerClient(_settings.PortalUrl);
                try
                {
                    PortalLog.Write(_settings.PortalUrl, $"=== Verbindungsversuch gestartet ({macs.Count} MACs) ===");
                    void LogConn(string line) => PortalLog.Write(_settings.PortalUrl, line);

                    await api.ConnectAsync(macs, (m, i, n) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        SetPhaseHint(Loc.T("msg_trying_mac", m.Mac, i, n));
                        MergeProgressValue = i;
                        MergeProgressText = $"Verbinde MAC {i}/{n}  |  {m.Mac} …";
                    }), 500, LogConn);
                    _api = api;
                    Notify(Loc.T("msg_loading_lists"));
                    await EnsureChannelListsAsync(reload: false);
                }
                catch { _api = null; api.Dispose(); throw; }
            }

            if (needModal)
            {
                MergeProgressTitle = "Portal verbinden & Genres laden";
                MergeProgressMax = Math.Max(1, macs.Count);
                MergeProgressValue = 0;
                MergeProgressText = $"Suche aktive MAC (0/{macs.Count}) …";
                MergeCanCancel = false;
                    MergeProgressVisible = true;
                Exception? innerEx = null;
                await MergeModalWorkRequested!.Invoke(async () =>
                {
                    try { await ConnectAndLoadAsync(); }
                    catch (Exception ex) { innerEx = ex; }
                });
                MergeProgressVisible = false;
                if (innerEx != null) throw innerEx;
            }
            else
            {
                await ConnectAndLoadAsync();
            }

            if (_api != null && _settings.ActiveMac != _api.Mac) { _settings.ActiveMac = _api.Mac; _settings.Save(); }

            int curMode = PortalStore.ResolveEffectiveListMode(PortalStore.GetActivePortal(_settings));
            var (modeB, modeCh) = PortalStore.LoadPortalChannelState(_settings, curMode);
            if (!string.IsNullOrEmpty(modeB)) _settings.LastBouquet = modeB;
            if (!string.IsNullOrEmpty(modeCh)) _settings.LastChannel = modeCh;

            int savedB = !string.IsNullOrEmpty(_settings.LastBouquet) ? _bouquets.FindIndex(b => b.Ref == _settings.LastBouquet) : -1;
            if (savedB < 0 && _satMode) savedB = _bouquets.FindIndex(b => b.Ref.StartsWith(SatPrefix));
            if (savedB < 0) savedB = _bouquets.FindIndex(b => b.Ref != AllRef && b.Ref != FavRef);
            _bouquet = Math.Max(0, savedB);
            if (_bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref != AllRef) AllMode = false;
            PortalText = _settings.PortalHost.Host;
            _failures = 0;
            Connected = true;
            Raise(nameof(BouquetName)); Raise(nameof(SortText));
            RefreshInfo();

            var list = await GetChannelsAsync(_bouquet);
            var bRef = (_bouquet >= 0 && _bouquet < _bouquets.Count) ? _bouquets[_bouquet].Ref : "";
            var targetRef = !string.IsNullOrEmpty(_settings.LastChannel) ? _settings.LastChannel
                : (_settings.BouquetLast.TryGetValue(bRef, out var bLastRef) ? bLastRef : "");
            var savedCh = !string.IsNullOrEmpty(targetRef)
                ? list.FirstOrDefault(c => c.Ref == targetRef || ChannelKey.Of(c.Ref) == ChannelKey.Of(targetRef) ||
                    (c.Variants != null && c.Variants.Any(v => v.Ref == targetRef || ChannelKey.Of(v.Ref) == ChannelKey.Of(targetRef))))
                : null;
            if (savedCh == null && !string.IsNullOrEmpty(targetRef))
            {
                savedCh = FindChannel(targetRef);
                if (savedCh != null) SelectBouquetOf(savedCh);
            }
            var (channel, startSource) = savedCh != null ? (savedCh, "last") : ResolveStartChannel(list);
            InitVolume();

            if (channel != null) SetChannel(channel, fromUser: false);
            StartBackgroundEpgPreload();

            if (_videoError != null) Notify(Loc.T("msg_connected_novlc", _videoError));
            else if (_backendNote != null) Notify(_backendNote);
            else if (_listNote != null) Notify(_listNote);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            Connected = false;
            LastConnectionError = Short(ex);
            if (_services.Count == 0 && ChannelCache.LoadFallback(_settings) is { } fallbackCache)
                await RestoreFromCacheAsync(fallbackCache);
            else if (_services.Count == 0 && Playlist.Load() is { Count: > 0 } fbEntries)
            {
                var (fbBouquets, fbServices, fbMatched) = ChannelBuilder.Build(fbEntries, Array.Empty<PortalChannel>());
                _bouquets = fbBouquets; _services.Clear(); foreach (var (k, l) in fbServices) _services[k] = l;
                FinishLists(DateTime.Now, fbMatched);
                _bouquet = Math.Max(0, _bouquets.FindIndex(b => b.Ref != AllRef && b.Ref != FavRef));
                Current = (await GetChannelsAsync(_bouquet)).FirstOrDefault();
                Raise(nameof(BouquetName)); Raise(nameof(SortText)); RefreshInfo();
            }
            PortalLog.Write(_settings.PortalUrl, $"=== Verbindung fehlgeschlagen: {LastConnectionError} ===");
            SetPhaseHint(Loc.T("msg_conn_failed", LastConnectionError));
            if (reopenDialogOnFail) RequestConnectionDialog();
        }
    }

    /// <summary>Startsender = zuletzt benutzter Sender, sonst der erste Eintrag des Bouquets.</summary>
    (Channel? Channel, string Source) ResolveStartChannel(List<Channel> list)
    {
        if (!string.IsNullOrEmpty(_settings.LastChannel) && FindChannel(_settings.LastChannel) is { } last)
            return (last, "start_last");
        return (list.FirstOrDefault(), "start_first");
    }

    static string Short(Exception ex) => ex switch
    {
        TaskCanceledException or TimeoutException => Loc.T("err_timeout"),
        StalkerAuthException a => a.Message,
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => Loc.T("err_auth"),
        HttpRequestException h => h.Message,
        _ => ex.Message,
    };

    // ───────────── Timer / Polling ─────────────

    void OnTick()
    {
        _ticks++;
        RefreshInfo();
        if (_api == null) return;

        if (Mode == UiMode.ChannelList)
        {
            RefreshListRows();   // Fortschritt aller Kanäle läuft live mit
            if (!_bulkBusy && DateTime.Now - _lastBulk > TimeSpan.FromSeconds(AllMode ? 300 : 60)) _ = RefreshBulkAsync();
        }

        if (_ticks % 60 == 0) _ = PollAsync();
        if (_ticks % 600 == 0 && XmltvDue()) _ = UpdateXmltvAsync(manual: false);     // alle 10 Minuten prüfen, ob die Programmdaten zu alt sind

        if (_epgPreloadComplete && DateTime.Now - _lastAutoEpgCheck > TimeSpan.FromSeconds(60)
            && DateTime.Now - _lastFullEpgRefresh > TimeSpan.FromMinutes(15))
        {
            _lastAutoEpgCheck = DateTime.Now;
            if (HasAnyChannelMissingNextEpg())
                StartBackgroundEpgPreload(forceRefresh: true);
        }

        // Sendung zu Ende -> EPG des aktuellen Senders nachladen
        if (Current != null && Current.Now(DateTime.Now) == null && !_zapTimer.IsEnabled
            && DateTime.Now - Current.EpgLoadedAt > TimeSpan.FromSeconds(30))
        {
            Current.EpgLoadedAt = DateTime.Now;
            _ = LoadEpgAsync(Current);
        }
    }

    /// <summary>Sitzung halten (watchdog) und bei abgelaufenem Token neu anmelden.</summary>
    async Task PollAsync()
    {
        if (_polling || _api == null) return;
        _polling = true;
        try
        {
            try
            {
                await _api.KeepAliveAsync();
            }
            catch (StalkerAuthException)
            {
                await _api.ReauthAsync();
            }
            _failures = 0;
            Connected = true;
        }
        catch
        {
            if (++_failures >= 2) Connected = false;
        }
        finally { _polling = false; }
    }
}
