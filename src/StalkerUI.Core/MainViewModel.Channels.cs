using Avalonia.Input;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Sender & EPG laden ─────────────

    DateTime? _cacheSavedAt;     // Zeitpunkt der lokalen Kopie der Senderlisten
    int _matched;                // Sender, die einem Kanal des Portals zugeordnet sind
    string? _listNote;           // Hinweis nach dem Laden (z. B. Kanalliste des Portals nicht lesbar)

    /// <summary>
    /// Senderlisten bereitstellen: Es wird immer die lokale Kopie verwendet. Nur wenn es (noch) keine gibt, die Playlist
    /// ausgetauscht wurde oder <paramref name="reload"/> gesetzt ist, werden die Bouquets aus der Playlist gelesen, die
    /// Kanalliste des Portals geholt, beides zugeordnet und die Kopie neu geschrieben.
    /// </summary>
    async Task EnsureChannelListsAsync(bool reload)
    {
        _listNote = null;
        if (!reload && ChannelCache.Load(_settings) is { } cache)
        {
            _bouquets = cache.Bouquets;
            _services.Clear();
            foreach (var (key, list) in cache.Services)
                _services[key] = list.Select(c => new Channel
                {
                    Number = c.Number, Name = ChannelKey.CleanTitle(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName), RawName = string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName, Ref = c.Ref, BouquetRef = c.BouquetRef, Url = c.Url, PortalId = c.PortalId, Cmd = c.Cmd, TvgId = c.TvgId,
                }).ToList();
            FinishLists(cache.SavedAt, cache.Matched);
            return;
        }

        var entries = Playlist.Load();
        var portal = new List<PortalChannel>();
        string? portalError = null;

        List<Bouquet> bouquets;
        Dictionary<string, List<Channel>> services;
        int matched;

        if (entries.Count > 0)
        {

            try { portal = await _api!.GetAllChannelsAsync(); }
            catch (Exception ex)
            {
                AppLog.Write(ex);
                portal = new List<PortalChannel>();
                portalError = Short(ex);
            }
            (bouquets, services, matched) = ChannelBuilder.Build(entries, portal);
        }
        else if (_api != null)
        {
            try
            {
                var gMap = await _api.GetGenresAsync();
                portal = await _api.GetChannelsForGenresAsync(gMap);
                (bouquets, services, matched) = ChannelBuilder.BuildFromPortal(portal, gMap, PortalStore.GetActivePortal(_settings)?.SortBouquets ?? true);
            }
            catch (Exception ex)
            {
                AppLog.Write(ex);
                portalError = Short(ex);
                (bouquets, services, matched) = (new List<Bouquet>(), new Dictionary<string, List<Channel>>(), 0);
            }
        }
        else
        {
            var provider = ProviderList.Load();
            var allMacs = provider.Candidates(_settings.Mac, _settings.ActiveMac, DateTime.Now);
            if (allMacs.Count == 0 && !string.IsNullOrWhiteSpace(_api?.Mac))
                allMacs.Add(new MacEntry(_api.Mac, null));

            var mergedGenres = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var mergedChannels = new List<PortalChannel>();
            var seenChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? lastErr = null;

            void AddChannels(IEnumerable<PortalChannel> list)
            {
                foreach (var ch in list)
                {
                    string key = $"{ch.GenreId}|{ch.Id}|{ch.Name.Trim()}";
                    if (seenChannels.Add(key))
                        mergedChannels.Add(ch);
                }
            }

            MergeProgressMax = Math.Max(1, allMacs.Count);
            MergeProgressValue = 0;
            MergeProgressTitle = "Portal-Genres & Sender laden";
            MergeProgressText = $"Starte Abruf für {allMacs.Count} MAC-Adresse(n) …";
            MergeProgressVisible = true;

            async Task RunMultiMacScanAsync()
            {
                using var scanCts = new CancellationTokenSource();
                void WatchClose(object? s, System.ComponentModel.PropertyChangedEventArgs pe)
                {
                    if (pe.PropertyName == nameof(MergeProgressVisible) && !MergeProgressVisible)
                        try { scanCts.Cancel(); } catch { }
                }
                PropertyChanged += WatchClose;
                try
                {
                    int done = 0;
                    void LogScan(string line) => PortalLog.Write(_settings.PortalUrl, line);
                    LogScan($"--- Genre-Merge gestartet: {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({allMacs.Count} MACs) ---");

                    using var gate = new SemaphoreSlim(2, 2);
                    var tasks = allMacs.Select(async (entry, idx) =>
                    {
                        if (scanCts.IsCancellationRequested) return;
                        if (idx > 0) await Task.Delay(Math.Min(idx * 350, 700), scanCts.Token);
                        await gate.WaitAsync(scanCts.Token);
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        int cur = Interlocked.Increment(ref done);
                        try
                        {
                            if (scanCts.IsCancellationRequested) return;
                            int gCnt, cCnt;
                            lock (mergedChannels) { gCnt = mergedGenres.Count; cCnt = mergedChannels.Count; }
                            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            {
                                if (cur > MergeProgressValue)
                                {
                                    MergeProgressValue = cur;
                                    MergeProgressText = $"MAC {cur}/{allMacs.Count}  |  {entry.Mac} ({gCnt} Genres, {cCnt} Sender) …";
                                }
                            });

                            if (_api != null && entry.Mac.Equals(_api.Mac, StringComparison.OrdinalIgnoreCase))
                            {
                                var gMap = await _api.GetGenresAsync();
                                sw.Stop();
                                lock (mergedChannels)
                                {
                                    foreach (var kv in gMap)
                                        if (!string.IsNullOrWhiteSpace(kv.Value)) mergedGenres[kv.Key] = kv.Value;
                                }
                                LogScan($"[{cur:D3}/{allMacs.Count:D3}] {entry.Mac} | Dauer: {sw.Elapsed.TotalSeconds:F2}s | AKTIVE MAC -> {gMap.Count} Genres");
                                var chs = await _api.GetChannelsForGenresAsync(gMap);
                                lock (mergedChannels) AddChannels(chs);
                            }
                            else
                            {
                                using var tempApi = new StalkerClient(_settings.PortalUrl) { LoadUrl = _api?.LoadUrl ?? "" };
                                var authTask = tempApi.AuthenticateSingleAsync(entry.Mac, fast: true);
                                var cancelTask = Task.Delay(Timeout.Infinite, scanCts.Token);
                                if (await Task.WhenAny(authTask, cancelTask) == cancelTask) return;
                                await authTask;
                                sw.Stop();

                                var gMap = tempApi.CachedGenres;
                                bool hasNewGenre = false;
                                bool needChannels;
                                lock (mergedChannels)
                                {
                                    foreach (var kv in gMap)
                                    {
                                        if (!string.IsNullOrWhiteSpace(kv.Value) && !mergedGenres.ContainsKey(kv.Key))
                                        {
                                            mergedGenres[kv.Key] = kv.Value;
                                            hasNewGenre = true;
                                        }
                                    }
                                    needChannels = mergedChannels.Count == 0 || hasNewGenre;
                                }
                                LogScan($"[{cur:D3}/{allMacs.Count:D3}] {entry.Mac} | Dauer: {sw.Elapsed.TotalSeconds:F2}s | OK -> {gMap.Count} Genres{(hasNewGenre ? " (NEUE GENRES!)" : "")}");
                                if (needChannels && !scanCts.IsCancellationRequested)
                                {
                                    var chs = await tempApi.GetChannelsForGenresAsync(gMap);
                                    lock (mergedChannels) AddChannels(chs);
                                }
                            }
                        }
                        catch (OperationCanceledException) { }
                        catch (Exception ex)
                        {
                            sw.Stop();
                            LogScan($"[{cur:D3}/{allMacs.Count:D3}] {entry.Mac} | Dauer: {sw.Elapsed.TotalSeconds:F2}s | FEHLER: {Short(ex)}");
                            lock (mergedChannels) lastErr ??= Short(ex);
                        }
                        finally { gate.Release(); }
                    }).ToList();

                    var cancelAllTcs = new TaskCompletionSource();
                    using var regAll = scanCts.Token.Register(() => cancelAllTcs.TrySetResult());
                    await Task.WhenAny(Task.WhenAll(tasks), cancelAllTcs.Task);

                    if (!scanCts.IsCancellationRequested)
                    {
                        MergeProgressValue = allMacs.Count;
                        MergeProgressText = $"Abgeschlossen: {mergedGenres.Count} Genres & {mergedChannels.Count} Sender.";
                        await Task.Delay(200);
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    PropertyChanged -= WatchClose;
                    MergeProgressVisible = false;
                }
            }

            if (!MergeProgressVisible && MergeModalWorkRequested != null)
                await MergeModalWorkRequested.Invoke(RunMultiMacScanAsync);
            else
                await RunMultiMacScanAsync();

            List<PortalChannel> finalChannels;
            Dictionary<string, string> finalGenres;
            lock (mergedChannels)
            {
                finalChannels = mergedChannels.ToList();
                finalGenres = new Dictionary<string, string>(mergedGenres, StringComparer.OrdinalIgnoreCase);
            }
            if (finalChannels.Count == 0 && lastErr != null) throw new InvalidOperationException(lastErr);
            portal = finalChannels;
            portalError = lastErr;
            (bouquets, services, matched) = ChannelBuilder.BuildFromPortal(finalChannels, finalGenres, PortalStore.GetActivePortal(_settings)?.SortBouquets ?? true);
        }
        if (bouquets.Count == 0) throw new InvalidOperationException(Loc.T("err_no_bouquets"));

        _bouquets = bouquets;
        _services.Clear();
        foreach (var (key, list) in services) _services[key] = list;

        var savedAt = DateTime.Now;
        FinishLists(savedAt, matched);

        if (portal.Count > 0) ChannelCache.Save(_settings, bouquets, services, matched, savedAt);
        else _listNote = Loc.T("msg_portal_list_failed", portalError ?? "–");   // Kopie nicht schreiben: nächster Start versucht es erneut
    }

    /// <summary>„Alle Kanäle“ = alle Sender der Playlist (jeder Schlüssel einmal); gleiche Objekte wie in den Bouquets.</summary>
    void FinishLists(DateTime savedAt, int matched)
    {
        var seen = new HashSet<string>();
        var all = new List<Channel>();
        foreach (var b in _bouquets)
            if (_services.TryGetValue(b.Ref, out var list))
                foreach (var c in list)
                    if (seen.Add(ChannelKey.Of(c.Ref))) all.Add(c);

        ChannelBuilder.LinkEpg(_services.Values.SelectMany(l => l));
        _services[AllRef] = all;
        _cacheSavedAt = savedAt;
        _matched = matched;
        _epgBulk = null;
        _bulkFailures = 0;
        _extraPortal = null;
        _extraIndex = null;
        _stalkerBouquets = _bouquets.Where(b => b.Ref != FavRef && b.Ref != AllRef && !b.Ref.StartsWith(SatPrefix)).ToList();
        if (Playlist.Load().Count > 0) BuildSatBouquetsFrom(OpenAtvImporter.LoadSaved()); else _satBouquets.Clear();
        ChannelBuilder.LinkEpg(_services.Values.SelectMany(l => l));
        _xmltv ??= XmltvStore.Load();
        if (EpgFullStore.Load(_settings) is { } cachedEpg && cachedEpg.PortalEvents.Count > 0)
            ApplyFullStoreToChannels(cachedEpg, all);
        if (_xmltv != null)
        {
            foreach (var kv in _services)
                if (kv.Key != AllRef)
                    foreach (var c in kv.Value) ApplyXmltvTo(c);
        }
        ShareSiblingEpg();
        ApplyBouquetWorld(useSat: _satMode && _satBouquets.Count > 0, preserveCurrentBouquet: true); Raise(nameof(ActivePortalDisplayName)); Raise(nameof(ActivePortalDisplayName));
    }

    /// <summary>Anzahl aller Sender in den Bouquets (ohne „Alle Kanäle“).</summary>
    int ChannelTotal => _services.Where(kv => kv.Key != AllRef).Sum(kv => kv.Value.Count);

    /// <summary>Menü „Senderlisten neu laden“ / F2 in der Kanalliste: Playlist neu einlesen, Portal-Kanalliste holen und die lokale Kopie ersetzen.</summary>
    public async Task ReloadChannelListsAsync(bool forceRebuild = true)
    {
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        Notify(Loc.T("msg_lists_reloading"));

        var bouquetRef = _bouquets.Count > 0 ? _bouquets[Math.Min(_bouquet, _bouquets.Count - 1)].Ref : null;
        var currentRef = Current?.Ref;
        var selectedRef = (ChannelPager.Selected?.Tag as Channel)?.Ref;
        try { await EnsureChannelListsAsync(reload: forceRebuild); }
        catch (Exception ex) { Notify(Loc.T("msg_list_error", Short(ex))); return; }

        _bouquet = Math.Max(0, _bouquets.FindIndex(b => b.Ref == bouquetRef));
        _detailChannel = null;
        _hoverChannel = null;
        if (currentRef != null && FindChannel(currentRef) is { } cur) Current = cur;   // Sender-Objekte stammen jetzt aus der neuen Liste
        Raise(nameof(BouquetName)); Raise(nameof(SortText));
        ApplyXmltvAll();
        StartBackgroundEpgPreload();

        if (Mode == UiMode.ChannelList)
        {
            var sel = selectedRef != null ? FindChannel(selectedRef) : null;
            await ReloadListAsync(sel ?? Current, ChannelPager.Index, refreshEpg: true);
        }
        Notify(Loc.T("msg_lists_reloaded", _bouquets.Count, ChannelTotal, _matched) + (_listNote != null ? " – " + _listNote : ""));
    }

    List<Channel> CollapseVariants(List<Channel> list)
    {
        var now = DateTime.Now;
        return list.GroupBy(c => ChannelKey.CleanKey(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName))
            .Select(g =>
            {
                var ordered = OrderVariants(g.ToList());
                var primary = ordered.First();
                primary.Variants = ordered;
                var bestWithNow = ordered.FirstOrDefault(v => v.Epg.FromXmltv && v.Now(now) != null)
                    ?? ordered.FirstOrDefault(v => v.Now(now) != null);
                if (bestWithNow != null && !ReferenceEquals(primary, bestWithNow))
                    primary.Epg = bestWithNow.Epg;
                else if (primary.Now(now) == null)
                {
                    var donor = ordered.FirstOrDefault(v => v.Events.Any(e => e.End > now));
                    if (donor != null) primary.Epg = donor.Epg;
                }
                return primary;
            })
            .ToList();
    }

    Task<List<Channel>> GetChannelsAsync(int bouquetIndex) =>
        Task.FromResult(bouquetIndex >= 0 && bouquetIndex < _bouquets.Count && _services.TryGetValue(_bouquets[bouquetIndex].Ref, out var list) ? CollapseVariants(list) : new List<Channel>());

    Task<List<Channel>> GetAllChannelsAsync() =>
        Task.FromResult(_services.TryGetValue(AllRef, out var list) ? CollapseVariants(list) : new List<Channel>());

    Channel? FindChannel(string sref)
    {
        var norm = ChannelKey.Of(sref);
        if (_bouquets.Count > 0 && _services.TryGetValue(_bouquets[_bouquet].Ref, out var cur))
        {
            var f = cur.FirstOrDefault(c => ChannelKey.Of(c.Ref) == norm);
            if (f != null) return f;
        }
        return _services.Values.SelectMany(x => x).FirstOrDefault(c => ChannelKey.Of(c.Ref) == norm);
    }

    List<Channel> Sorted(List<Channel> list) =>
        (_sortByName || ViewingAll   // "Alle Kanäle" immer alphabetisch, ohne Rücksicht auf Bouquets
            ? list.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Number)
            : list.OrderBy(c => c.Number)).ToList();

    Task LoadBulkEpgAsync(int bouquetIndex) => LoadBulkEpgForAsync(bouquetIndex);

    /// <summary>"Alle Kanäle": Jetzt/Nächste laden.</summary>
    async Task LoadBulkEpgAllAsync()
    {
        if (_api == null || !_services.TryGetValue(AllRef, out var list)) return;
        try { await LoadBulkEpgAsync(AllRef, list); }
        catch { /* ohne EPG-Daten bleiben die Balken leer */ }
        _lastBulk = DateTime.Now;
    }

    async Task LoadBulkEpgForAsync(int bouquetIndex)
    {
        if (_api == null) return;
        var list = await GetChannelsAsync(bouquetIndex);
        await LoadBulkEpgAsync(_bouquets[bouquetIndex].Ref, list);
    }

    // EPG aller Kanäle auf einmal (get_epg_info), höchstens alle 5 Minuten; Portale ohne diese Funktion werden nur selten erneut gefragt
    Dictionary<string, List<EpgEvent>>? _epgBulk;
    DateTime _epgBulkAt = DateTime.MinValue;
    int _bulkFailures;
    readonly SemaphoreSlim _bulkGate = new(1, 1);

    async Task<bool> EnsureBulkEpgAsync()
    {
        if (_api == null) return false;
        if (_epgBulk != null && DateTime.Now - _epgBulkAt < TimeSpan.FromMinutes(5)) return true;
        if (_bulkFailures >= 2 && DateTime.Now - _epgBulkAt < TimeSpan.FromMinutes(10)) return _epgBulk != null;

        await _bulkGate.WaitAsync();
        try
        {
            if (_api == null) return false;
            if (_epgBulk != null && DateTime.Now - _epgBulkAt < TimeSpan.FromMinutes(5)) return true;
            try
            {
                _epgBulk = await _api.GetEpgBulkAsync();
                _bulkFailures = 0;
            }
            catch (Exception ex)
            {
                if (++_bulkFailures == 1) AppLog.Write(ex);
            }
            _epgBulkAt = DateTime.Now;
            return _epgBulk != null;
        }
        finally { _bulkGate.Release(); }
    }

    async Task LoadBulkEpgAsync(string bRef, List<Channel> list)
    {
        if (_api == null) return;

        var now = DateTime.Now;
        if (await EnsureBulkEpgAsync() && _epgBulk != null)
        {
            foreach (var c in list)
            {
                if (c.EpgLoaded || c.PortalId.Length == 0) continue;
                if (c.Epg.FromXmltv && c.Now(now) != null) continue;
                if (!_epgBulk.TryGetValue(c.PortalId, out var events)) continue;
                c.Events.Clear();
                c.Events.AddRange(events);
                c.Epg.FromXmltv = false;
            }
        }

        foreach (var c in list) ApplyXmltvTo(c);      // fehlendes/abgelaufenes Portal-EPG aus den öffentlichen Quellen ergänzen
        _lastBulk = DateTime.Now;
    }

    async Task LoadEpgAsync(Channel c)
    {
        if (_api == null) return;
        var now = DateTime.Now;
        if (c.PortalId.Length > 0 && !(c.Epg.FromXmltv && c.Now(now) != null))
        {
            try
            {
                var events = await _api.GetShortEpgAsync(c.PortalId);
                if (events.Count > 0)
                {
                    c.Events.Clear();
                    c.Events.AddRange(events);
                    c.EpgLoaded = true;
                    c.Epg.FromXmltv = false;
                }
            }
            catch { /* EPG ist optional */ }
        }
        ApplyXmltvTo(c);                              // Sender ohne Portal-EPG (z. B. nicht zugeordnet) bzw. längere Vorschau
        c.EpgLoadedAt = DateTime.Now;

        if (Current != null && (ChannelKey.Of(Current.Ref) == ChannelKey.Of(c.Ref) || (c.PortalId.Length > 0 && Current.PortalId == c.PortalId))) RefreshInfo();
        if (Mode == UiMode.Epg && ReferenceEquals(_epgChannel, c)) BuildEpgRows(c);
        if (Mode == UiMode.ChannelList && (ReferenceEquals(_detailChannel, c) || ReferenceEquals(_hoverChannel, c))) RefreshDetail();
    }

    CancellationTokenSource? _epgPreloadCts;
    DateTime _lastAutoEpgCheck = DateTime.MinValue;
    DateTime _lastFullEpgRefresh = DateTime.MinValue;

    public void StartBackgroundEpgPreload(bool forceRefresh = false)
    {
        _epgPreloadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _epgPreloadCts = cts;
        _ = RunFullEpgPreloadAsync(cts.Token, forceRefresh);
    }

    public bool HasAnyChannelMissingNextEpg()
    {
        if (!_services.TryGetValue(AllRef, out var all) || all.Count == 0) return false;
        var now = DateTime.Now;
        int missingNow = 0;
        foreach (var c in all)
        {
            if (Is247(c)) continue;
            if (c.Events.All(e => e.Placeholder || e.Title == "Stream (24/7)")) continue;
            if (c.Now(now) == null) missingNow++;
            else if (c.Next(now) == null) return true;
        }
        return missingNow > all.Count / 3;
    }

    async Task RunFullEpgPreloadAsync(CancellationToken ct, bool forceRefresh = false)
    {
        _epgPreloadComplete = false;
        try
        {
            if (_api == null || !_services.TryGetValue(AllRef, out var all) || all.Count == 0) { _epgPreloadComplete = true; return; }
            _xmltv ??= await Task.Run(XmltvStore.Load, ct);

            if (!forceRefresh)
            {
                var stored = await Task.Run(() => EpgFullStore.Load(_settings), ct);
                if (stored != null && stored.IsFresh)
                {
                    ApplyFullStoreToChannels(stored, all);
                    if (XmltvDue() || HasAnyChannelMissingNextEpg()) await UpdateXmltvAsync(manual: false);
                    ApplyXmltvAll();
                    ShareSiblingEpg();
                    _epgPreloadComplete = true;
                    _lastFullEpgRefresh = DateTime.Now;
                    RefreshAllViewsAfterEpg();
                    ExportMissingEpgToClipboard();
                    return;
                }
            }

            var ordered = BuildOrderedEpgQueue(all);
            var unique = ordered.Where(c => c.PortalId.Length > 0).DistinctBy(c => c.PortalId).ToList();
            var map = new Dictionary<string, List<EpgEvent>>();

            try
            {
                var bulk = await _api.GetEpgBulkAsync(6);
                foreach (var (pid, evs) in bulk) if (evs.Count > 0) map[pid] = evs;
            }
            catch (Exception ex) { AppLog.Write(ex); }

            var now = DateTime.Now;
            var missing = unique.Where(c => !(c.Epg.FromXmltv && c.Now(now) != null) && (!map.TryGetValue(c.PortalId, out var evs) || !evs.Any(e => e.Start <= now && now < e.End) || !evs.Any(e => e.Start >= now))).ToList();

            using var gate = new SemaphoreSlim(2, 2);
            var tasks = missing.Select(async c =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    if (ct.IsCancellationRequested || _api == null) return;
                    var events = await _api.GetShortEpgAsync(c.PortalId, 20);
                    if (events.Count > 0) lock (map) map[c.PortalId] = events;
                    await Task.Delay(50, ct);
                }
                catch { }
                finally { gate.Release(); }
            });

            await Task.WhenAll(tasks);
            if (ct.IsCancellationRequested) return;

            var newStore = new EpgFullStore { SavedAt = DateTime.Now, PortalEvents = map };
            await Task.Run(() => newStore.Save(_settings), ct);

            ApplyFullStoreToChannels(newStore, all);
            ApplyXmltvAll();
            ShareSiblingEpg();

            if (forceRefresh || XmltvDue()) await UpdateXmltvAsync(manual: false);
            ApplyXmltvAll();
            ShareSiblingEpg();
            _epgPreloadComplete = true;
            _lastFullEpgRefresh = DateTime.Now;
            RefreshAllViewsAfterEpg();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Notify(Loc.T("msg_epg_updated")));
            ExportMissingEpgToClipboard();
        }
        catch (Exception ex) { AppLog.Write(ex); _epgPreloadComplete = true; RefreshAllViewsAfterEpg(); }
    }
    void UpdateModalProgress(int done, int total)
    {
        double pct = Math.Clamp(5.0 + (done * 95.0 / Math.Max(1, total)), 5.0, 99.0);
        EpgModalProgress = pct;
        EpgModalStatus = $"Lade Kanal {done} von {total} … ({(int)pct} %)";
    }

    List<Channel> BuildOrderedEpgQueue(List<Channel> all)
    {
        var res = new List<Channel>(all.Count);
        var seen = new HashSet<string>();
        void Add(Channel? c) { if (c != null && seen.Add(ChannelKey.Of(c.Ref))) res.Add(c); }
        Add(Current);
        if (_bouquets.Count > 0 && _bouquet >= 0 && _bouquet < _bouquets.Count && _services.TryGetValue(_bouquets[_bouquet].Ref, out var curList))
            foreach (var c in curList) Add(c);
        foreach (var b in _bouquets)
            if (_services.TryGetValue(b.Ref, out var list)) foreach (var c in list) Add(c);
        foreach (var c in all) Add(c);
        return res;
    }

    static void ApplyFullStoreToChannels(EpgFullStore store, List<Channel> all)
    {
        var now = DateTime.Now;
        foreach (var c in all)
        {
            if (c.Epg.FromXmltv && c.Now(now) != null) continue;
            if (c.PortalId.Length == 0 || !store.PortalEvents.TryGetValue(c.PortalId, out var events) || events.Count == 0) continue;
            c.Events.Clear(); c.Events.AddRange(events);
            c.EpgLoaded = true; c.EpgLoadedAt = now; c.Epg.FromXmltv = false;
        }
    }

    void RefreshAllViewsAfterEpg()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshInfo();
            if (Mode == UiMode.ChannelList) { RefreshListRows(); RefreshDetail(); }
            else if (Mode == UiMode.Epg && _epgChannel != null) BuildEpgRows(_epgChannel);
        });
    }

    /// <summary>
    /// Überträgt EPG-Daten vom gleichen Sender (gleiche tvg-id oder gleicher normalisierter Name)
    /// aus anderen Bouquets auf Sender, die noch kein eigenes EPG haben.
    /// </summary>
    void ShareSiblingEpg()
    {
        if (!_services.TryGetValue(AllRef, out var all) || all.Count == 0) return;
        var now = DateTime.Now;

        var byTvg = new Dictionary<string, EpgData>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, EpgData>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in all.OrderByDescending(x => x.Now(now) != null && x.Next(now) != null).ThenByDescending(x => x.Now(now) != null).ThenByDescending(x => x.Epg.FromXmltv))
        {
            if (c.Events.Count == 0 || c.Events.All(e => e.Placeholder || e.Title == "Stream (24/7)" || e.End <= now)) continue;
            if (c.TvgId.Length > 0) byTvg.TryAdd(c.TvgId, c.Epg);
            var nameKey = ChannelKey.EpgName(c.Name);
            if (nameKey.Length > 0) byName.TryAdd(nameKey, c.Epg);
        }

        foreach (var kv in _services)
        {
            foreach (var c in kv.Value)
            {
                if (c.Events.Count > 0 && c.Events.Any(e => !e.Placeholder && e.Title != "Stream (24/7)" && e.End > now)) continue;

                EpgData? donor = null;
                if (c.TvgId.Length > 0) byTvg.TryGetValue(c.TvgId, out donor);
                if (donor == null)
                {
                    var nameKey = ChannelKey.EpgName(c.Name);
                    if (nameKey.Length > 0) byName.TryGetValue(nameKey, out donor);
                }

                if (donor != null && !ReferenceEquals(c.Epg, donor))
                    c.Epg = donor;
            }
        }
    }

    void ExportMissingEpgToClipboard()
    {
        try
        {
            var now = DateTime.Now;
            var allChannels = _services.Where(kv => kv.Key != AllRef).SelectMany(kv => kv.Value).ToList();
            var missing = allChannels.Where(c => c.Now(now) == null).ToList();

            var lines = new List<string>
            {
                $"EPG-Diagnose ({now:yyyy-MM-dd HH:mm:ss}) | Gesamt: {allChannels.Count} | Mit laufender Sendung: {allChannels.Count - missing.Count} | Ohne laufende Sendung: {missing.Count}",
                "--------------------------------------------------------------------------------"
            };

            foreach (var c in missing)
            {
                string status = c.Events.Count == 0
                    ? "KEINE_EVENTS"
                    : $"NUR_ZUKUNFT/VERGANGEN (Anzahl={c.Events.Count}, Erstes={c.Events.Min(e => e.Start):HH:mm}, Letztes={c.Events.Max(e => e.End):HH:mm})";
                lines.Add($"[{c.BouquetRef}] {c.Name} | PortalId={c.PortalId} | TvgId={c.TvgId} | EpgKey={c.EpgKey} | {status}");
            }

            var report = string.Join(Environment.NewLine, lines);
            File.WriteAllText(Path.Combine(AppPaths.DataDirectory, "missing-epg.txt"), report);
            
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }
}