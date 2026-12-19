using Avalonia.Input;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── TV-Funktionen ─────────────

    Channel? _previousChannel;     // der Sender davor (für „0“ / rechten Doppelklick)
    Channel? _prevSnapshot;        // Stand von _previousChannel vor der letzten Wahl (für das Zurücksetzen)
    Channel? _playing;             // Sender, dessen Stream zuletzt gestartet wurde (läuft)
    Channel? _fallback;            // Sender, der davor lief (Rückfall, wenn der neue nicht abspielbar ist)
    int _streamRetry;              // Wiederholungen nach Streamfehler für den aktuellen Sender

    void SetChannel(Channel c, bool fromUser = true)
    {
        _zapSequenceCts?.Cancel();
        _zapSequenceCts = new CancellationTokenSource();
        _videoWatchCts?.Cancel();
        _prevSnapshot = _previousChannel;
        if (Current != null && ChannelKey.Of(Current.Ref) != ChannelKey.Of(c.Ref)) _previousChannel = Current;
        Current = c;
        RefreshInfo();
        if (Mode == UiMode.ChannelList) RefreshListRows();
        _infoTimer.Stop();
        InfoBarVisible = false;

        // entprellt: nur der zuletzt gewählte Sender wird abgespielt
        _zapTarget = c;
        _pendingPlay = UseStream;
        _zapTimer.Stop();
        _zapTimer.Start();
    }

    /// <summary>„0“ allein bzw. rechter Doppelklick im TV-Bild: zwischen den beiden letzten Sendern umschalten.</summary>
    public void ToggleLastChannel()
    {
        if (Mode != UiMode.Tv) return;
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        if (_previousChannel is not { } prev) { Notify(Loc.T("msg_no_previous")); return; }
        SelectBouquetOf(prev);          // Zappen mit ↑/↓ läuft danach im Bouquet dieses Senders
        SetChannel(prev);               // merkt sich den bisherigen Sender als „letzten“ → nächstes Mal wieder zurück
    }

    bool _playbackPaused;

    /// <summary>Wiedergabe neu starten (Menü, App wieder im Vordergrund): neuer Link, neuer Player-Start, auch der Ton wird neu aufgebaut.</summary>
    public void RestartPlayback()
    {
        _playbackPaused = false;
        if (!UseStream || Current is not { } c || _api == null) return;
        _video?.Stop();
        _zapTarget = c;
        _pendingPlay = true;
        _ = SendZapAsync();
    }

    /// <summary>App geht in den Hintergrund (Android): Wiedergabe beenden, damit Bild- und Tonausgabe freigegeben werden.</summary>
    public void PausePlayback()
    {
        if (!UseStream) return;
        _playbackPaused = true;
        _video?.Stop();
    }

    /// <summary>App wieder im Vordergrund: die beendete Wiedergabe neu starten.</summary>
    public void ResumePlayback()
    {
        if (_playbackPaused) RestartPlayback();
    }

    async Task SendZapAsync()
    {
        _zapTimer.Stop();
        var c = _zapTarget;
        bool play = _pendingPlay;
        _pendingPlay = false;
        if (c == null || _api == null) return;

        _streamRetry = 0;
        if (play && _video != null) await PlayChannelAsync(c, rotateMac: false);   // merkt sich den Sender erst, wenn er abspielbar ist
        else PersistSelection(c);

        _ = LoadEpgAsync(c);
    }

    /// <summary>Sender und Bouquet als zuletzt benutzt speichern (Startsender, „zuletzt gewählter Sender je Bouquet“).</summary>
    void PersistSelection(Channel c)
    {
        bool changed = false;
        if (_settings.LastChannel != c.Ref) { _settings.LastChannel = c.Ref; changed = true; }

        if (_bouquets.Count > 0 && _bouquet < _bouquets.Count)
        {
            var bref = _bouquets[_bouquet].Ref;
            var key = ChannelKey.Of(c.Ref);
            if (bref != AllRef && _services.TryGetValue(bref, out var inBouquet) && inBouquet.Any(x => ChannelKey.Of(x.Ref) == key)
                && !(_settings.BouquetLast.TryGetValue(bref, out var old) && old == c.Ref))
            {
                _settings.BouquetLast[bref] = c.Ref;
                changed = true;
            }
        }
        if (changed)
        {
            _settings.Save();
            int mode = PortalStore.ResolveEffectiveListMode(PortalStore.GetActivePortal(_settings));
            PortalStore.SavePortalChannelState(_settings, mode, _settings.LastBouquet, c.Ref);
        }
    }

    /// <summary>
    /// Der gewählte Sender ist nicht abspielbar: Auswahl (Sender und Bouquet) wieder auf den laufenden Sender zurücksetzen.
    /// Läuft kein anderer Sender (z. B. erster Start), bleibt die Auswahl stehen.
    /// </summary>
    void RevertSelection(Channel failed, bool replay)
    {
        // replay = false: der alte Stream läuft noch (_playing); replay = true: der neue wurde schon gestartet, der alte war _fallback
        var target = replay ? _fallback : _playing;
        if (target == null || ReferenceEquals(target, failed) || _api == null) return;
        target = FindChannel(target.Ref) ?? target;      // nach „Senderlisten neu laden“ stammt der Sender aus der neuen Liste

        _zapTimer.Stop();
        _zapTarget = target;
        _previousChannel = _prevSnapshot;
        Current = target;
        SelectBouquetOf(target);
        PersistSelection(target);
        RefreshInfo();
        _infoTimer.Stop();
        InfoBarVisible = false;
        Raise(nameof(BouquetName)); Raise(nameof(SortText));
        if (Mode == UiMode.ChannelList) _ = ReloadListAsync(target, ChannelPager.Index, refreshEpg: false);

        Notify(Loc.T("msg_no_stream_back", failed.Name, target.Name));

        if (replay)
        {
            // der Stream des zuletzt laufenden Senders ist bereits beendet/gestört -> neu starten
            _fallback = null;
            _playing = target;
            _streamRetry = 0;
            _ = PlayChannelAsync(target, rotateMac: false);
        }
        _ = LoadEpgAsync(target);
    }

    /// <summary>Stream-Adresse beim Portal erzeugen und abspielen. Bei Fehlern einmal neu anmelden, dann (optional) zur nächsten MAC wechseln.</summary>
    static int QualityRank(Channel c) => c.Quality switch { "4K" => 4, "FHD" => 3, "HD" => 2, _ => 1 };
    string VariantGroupKey(Channel c) => $"{c.BouquetRef}|{ChannelKey.CleanKey(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName)}";

    List<Channel> OrderVariants(List<Channel> variants)
    {
        if (variants.Count <= 1) return variants;
        _settings.PreferredVariant.TryGetValue(VariantGroupKey(variants.First()), out var prefRef);
        return variants
            .OrderByDescending(x => !string.IsNullOrEmpty(prefRef) && ChannelKey.Of(x.Ref) == ChannelKey.Of(prefRef))
            .ThenByDescending(QualityRank)
            .ThenBy(x => x.Number)
            .ToList();
    }

    List<Channel> GetVariantsFor(Channel c)
    {
        if (c.Variants.Count > 1) return OrderVariants(c.Variants); var key = ChannelKey.CleanKey(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName);
        if (c.BouquetRef.Length > 0 && _services.TryGetValue(c.BouquetRef, out var bList))
        {
            var matches = bList.Where(x => ChannelKey.CleanKey(string.IsNullOrEmpty(x.RawName) ? x.Name : x.RawName) == key).ToList();
            if (matches.Count > 0) return OrderVariants(matches);
        }
        return new List<Channel> { c };
    }
    List<Channel> _activeVariants = new();
    int _variantIdx;
    bool _variantMacRotated;

    void RememberWorkingVariant(Channel c)
    {
        var gKey = VariantGroupKey(c);
        if (!_settings.PreferredVariant.TryGetValue(gKey, out var old) || old != c.Ref)
        {
            _settings.PreferredVariant[gKey] = c.Ref;
            _settings.Save();
        }
    }

    CancellationTokenSource? _hintClearCts;
    CancellationTokenSource? _videoWatchCts;
    CancellationTokenSource? _zapSequenceCts;

    void SetPhaseHint(string text, int autoClearMs = 0)
    {
        _hintClearCts?.Cancel();
        TopActionHint = text;
        if (autoClearMs > 0)
        {
            var cts = _hintClearCts = new CancellationTokenSource();
            _ = Task.Delay(autoClearMs, cts.Token).ContinueWith(t =>
            {
                if (!t.IsCanceled) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (ReferenceEquals(_hintClearCts, cts)) TopActionHint = ""; Raise(nameof(TopActionVisible)); });
            });
        }
    }

    async Task PlayChannelAsync(Channel c, bool rotateMac)
    {
        var api = _api;
        if (api == null) return;

        if (_streamRetry == 0 && !rotateMac)
        {
            _activeVariants = GetVariantsFor(c);
            _variantIdx = Math.Max(0, _activeVariants.FindIndex(x => ChannelKey.Of(x.Ref) == ChannelKey.Of(c.Ref)));
            _variantMacRotated = false;
            SetPhaseHint($"Stream wird geladen (MAC {api.Mac}) …");
        }

        try
        {
            if (rotateMac)
            {
                SetPhaseHint($"Wechsle MAC (aktuell {api.Mac}) …");
                if (await api.RotateAsync())
                {
                    _settings.ActiveMac = api.Mac;
                    _settings.Save();
                    RefreshInfo();
                    Raise(nameof(StatusText));
                    SetPhaseHint($"MAC gewechselt → {api.Mac} · lade Stream …");
                }
                else
                {
                    SetPhaseHint($"Keine weitere MAC verfügbar ({api.Mac}) …");
                }
            }
            else if (_streamRetry > 0)
            {
                SetPhaseHint($"Verbinde Variante {_variantIdx + 1}/{Math.Max(1, _activeVariants.Count)} (MAC {api.Mac}) …");
            }

            string? url;
            try { url = await ResolveStreamAsync(api, c); }
            catch (StalkerAuthException)
            {
                SetPhaseHint($"Token erneuern (MAC {api.Mac}) …");
                await api.ReauthAsync();
                url = await ResolveStreamAsync(api, c);
            }

            if (!ReferenceEquals(_zapTarget, c) || _api != api) return;
            if (url == null) { OnStreamError(); return; }

            if (!ReferenceEquals(_playing, c)) { _fallback = _playing; _playing = c; }
            PersistSelection(c);
            StartVideoWatchdog(c);
            PortalLog.Write(_settings.PortalUrl, $"STREAM [{api.Mac}] {c.Name} -> {url}");
            _video?.Stop();
            _video?.Play(url, new[] { "http-user-agent=" + StalkerClient.StreamUserAgent, "http-reconnect=true" });
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            if (ReferenceEquals(_zapTarget, c)) OnStreamError();
        }
    }

    /// <summary>Kein Stream für den gewählten Sender: Meldung und – falls ein anderer Sender läuft – Auswahl zurücksetzen.</summary>
    void FailChannel(Channel c, string message)
    {
        if (_playing != null && !ReferenceEquals(_playing, c)) RevertSelection(c, replay: false);   // der alte Stream läuft unverändert weiter
        else Notify(message);
    }

    // Kanäle, die get_all_channels nicht liefert (z. B. Erwachsenen-Genres): einmal je Sitzung über get_ordered_list nachladen
    List<PortalChannel>? _extraPortal;
    ChannelBuilder.PortalIndex? _extraIndex;

    /// <summary>
    /// cmd des zugeordneten Portal-Kanals; danach Varianten aus der Playlist-Adresse (ffrt/ffmpeg/ohne Präfix, „…/ch/&lt;ID&gt;“).
    /// Ist der Sender keinem Portal-Kanal zugeordnet, wird die Kanalliste des Portals einmal vollständig (get_ordered_list) nachgeladen.
    /// </summary>
    async Task<string?> ResolveStreamAsync(StalkerClient api, Channel c)
    {
        var url = await TryCmdsAsync(api, c);
        if (url != null) return url;

        if (c.PortalId.Length == 0 && await RematchAsync(api, c)) url = await TryCmdsAsync(api, c);
        return url;
    }

    async Task<string?> TryCmdsAsync(StalkerClient api, Channel c)
    {
        if (c.Cmd.Length > 0)
        {
            var trimmedCmd = c.Cmd.Trim();
            if ((trimmedCmd.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmedCmd.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                && Uri.TryCreate(trimmedCmd, UriKind.Absolute, out var directUri) && !directUri.IsLoopback && directUri.Host != "localhost")
                return trimmedCmd;
        }
        var cmds = new List<string>();
        void Add(string cmd) { if (cmd.Length > 0 && !cmds.Contains(cmd)) cmds.Add(cmd); }

        Add(c.Cmd);
        Add("ffrt " + c.Url); Add("ffmpeg " + c.Url); Add(c.Url);
        var digits = new string(c.Ref.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
        if (digits.Length > 0) { Add("ffrt http://localhost/ch/" + digits); Add("ffmpeg http://localhost/ch/" + digits); }

        Exception? last = null;
        foreach (var cmd in cmds)
        {
            try
            {
                var url = await api.CreateLinkAsync(cmd);
                if (url == null) continue;
                if (c.Cmd != cmd) c.Cmd = cmd;               // funktionierende Variante merken
                return url;
            }
            catch (StalkerAuthException) { throw; }
            catch (Exception ex) { last = ex; AppLog.Write($"create_link \"{cmd}\": {ex.Message}"); }
        }

        if (c.Cmd.Length > 0)
        {
            var direct = StalkerClient.StripCmd(c.Cmd);
            if (Uri.TryCreate(direct, UriKind.Absolute, out var u) && !u.IsLoopback && u.Host != "localhost") return direct;
        }
        if (last is StalkerLinkException le) throw le;     // Grund des Portals (z. B. Limit) anzeigen
        return null;
    }

    /// <summary>Ordnet einen bisher unzugeordneten Sender anhand der vollständigen Portal-Kanalliste zu.</summary>
    async Task<bool> RematchAsync(StalkerClient api, Channel c)
    {
        if (_extraPortal == null)
        {
            Notify(Loc.T("msg_loading_portal_channels"));
            try { _extraPortal = await api.GetExtraChannelsAsync(); }
            catch (StalkerAuthException) { throw; }
            catch (Exception ex) { AppLog.Write(ex); _extraPortal = new List<PortalChannel>(); }
            _extraIndex = new ChannelBuilder.PortalIndex(_extraPortal);
            AppLog.Write($"Portal-Kanäle nachgeladen (get_ordered_list): {_extraPortal.Count}");
        }

        var entry = new PlaylistEntry(c.Name, c.BouquetRef, c.Url, c.Ref, "", "");
        if (_extraIndex?.Find(entry) is not { } p) return false;

        // alle Einträge mit demselben Schlüssel übernehmen
        var key = ChannelKey.Of(c.Ref);
        foreach (var x in _services.Values.SelectMany(l => l).Where(x => x.PortalId.Length == 0 && ChannelKey.Of(x.Ref) == key))
        {
            x.PortalId = p.Id;
            x.Cmd = p.Cmd;
            _matched++;
        }
        ChannelBuilder.LinkEpg(_services.Values.SelectMany(l => l));
        SaveCache();
        return true;
    }

    /// <summary>Lokale Kopie der Senderlisten mit dem aktuellen Stand (Zuordnungen) neu schreiben.</summary>
    void SaveCache()
    {
        if (_listNote != null || _cacheSavedAt == null) return;      // ohne vollständige Portal-Liste keine Kopie schreiben
        var groups = _services.Where(kv => kv.Key != AllRef).ToDictionary(kv => kv.Key, kv => kv.Value);
        ChannelCache.Save(_settings, _bouquets, groups, _matched, _cacheSavedAt.Value);
    }

    /// <summary>Player meldet einen Fehler: erst neuen Link holen, dann zur nächsten MAC wechseln, dann zurück zum vorher laufenden Sender.</summary>
    void StartVideoWatchdog(Channel c)
    {
        _videoWatchCts?.Cancel();
        var cts = _videoWatchCts = new CancellationTokenSource();
        _ = Task.Delay(15000, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (ReferenceEquals(_videoWatchCts, cts) && ReferenceEquals(Current, c))
                        OnStreamError();
                });
        });
    }
    void OnVideoStarted()
    {
        _videoWatchCts?.Cancel();
        _hintClearCts?.Cancel();
        TopActionHint = "";
       
        Raise(nameof(TopActionVisible));
        ShowInfoBar();
        if (Current is { } cur) _ = Task.Delay(5500).ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (ReferenceEquals(Current, cur)) RememberWorkingVariant(cur); }));
    }
    void OnStreamError()
    {
        AppLog.Write($"OnStreamError: Kanal='{Current?.Name}', Retry={_streamRetry}, VariantIdx={_variantIdx}, MAC={_api?.Mac}");
        if (Current is not { } c || _api == null || !UseStream) return;
        _streamRetry++;

        // Schritt 0: Frischen Stream-Link auf aktueller MAC anfordern (schnellster Neustart bei Stream-Abriss)
        if (_streamRetry == 1)
        {
            SetPhaseHint($"Stream abgebrochen → verbinde neu (MAC {_api.Mac}) …");
            _zapTarget = c;
            _ = PlayChannelAsync(c, rotateMac: false);
            return;
        }

        // Schritt 1: Aktuelle Variante mit MAC-Wechsel wiederholen
        if (!_variantMacRotated)
        {
            _variantMacRotated = true;
            SetPhaseHint(string.IsNullOrEmpty(TopActionHint) ? "Stream abgebrochen → MAC-Wechsel …" : "Kein Bild/Ton → MAC-Wechsel …");
            _zapTarget = c;
            _ = PlayChannelAsync(c, rotateMac: true);
            return;
        }

        // Schritt 2: Nächste gleichnamige Variante (z. B. FHD -> HD) mit neuer MAC versuchen
        if (_variantIdx + 1 < _activeVariants.Count)
        {
            _variantIdx++;
            var nextVar = _activeVariants[_variantIdx];
            var realName = !string.IsNullOrWhiteSpace(nextVar.RawName) ? nextVar.RawName : nextVar.Name;
            SetPhaseHint($"Kein Bild → Variante {_variantIdx + 1}/{_activeVariants.Count} ({realName}) + MAC-Wechsel …");

            Current = nextVar;
            RefreshInfo();
            _zapTarget = nextVar;
            _ = PlayChannelAsync(nextVar, rotateMac: true);
            return;
        }

        // Schritt 3: Alle Varianten einmal durch -> Sequenz sofort von vorn wiederholen (mit neuer MAC + Variante 1)
        _variantIdx = 0;
        _variantMacRotated = true;
        var firstVar = _activeVariants.Count > 0 ? _activeVariants[0] : c;
        var firstReal = !string.IsNullOrWhiteSpace(firstVar.RawName) ? firstVar.RawName : firstVar.Name;
        SetPhaseHint($"Wiederhole Sequenz ({firstReal}) + MAC-Wechsel …");

        Current = firstVar;
        RefreshInfo();
        _zapTarget = firstVar;
        _ = PlayChannelAsync(firstVar, rotateMac: true);
    }

    /// <summary>Menü Portal → MAC wechseln: zur nächsten angenommenen MAC wechseln und den Sender neu starten.</summary>
    async Task SwitchMacAsync()
    {
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        SetPhaseHint($"Wechsle MAC (aktuell {_api.Mac}) …");
        if (!await _api.RotateAsync()) { SetPhaseHint($"Keine weitere MAC verfügbar ({_api.Mac})", 3000); return; }
        _settings.ActiveMac = _api.Mac;
        _settings.Save();
        RefreshInfo();
        Raise(nameof(StatusText));
        Notify(Loc.T("msg_mac_switched", _api.Mac));
        RestartPlayback();
    }

    async Task ZapAsync(int delta)
    {
        if (_api == null || _bouquets.Count == 0) return;
        try
        {
            var list = Sorted(await GetChannelsAsync(_bouquet));
            if (list.Count == 0) return;

            int i = Current == null ? -1
                : list.FindIndex(c => ChannelKey.Of(c.Ref) == ChannelKey.Of(Current.Ref));
            i = i < 0 ? (delta > 0 ? 0 : list.Count - 1) : (i + delta + list.Count) % list.Count;
            SetChannel(list[i]);
        }
        catch (Exception ex) { Notify(Loc.T("msg_list_error", Short(ex))); }
    }
}
