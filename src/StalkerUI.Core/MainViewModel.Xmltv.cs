namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Öffentliche EPG-Quellen (XMLTV), Aktualisierung im Hintergrund ─────────────

    static readonly TimeSpan XmltvMaxAge = TimeSpan.FromHours(6);        // so alt darf die Datenbasis werden, bevor neu geladen wird
    static readonly TimeSpan XmltvRetry = TimeSpan.FromHours(1);         // Wartezeit nach einem Versuch ohne Ergebnis

    XmltvStore? _xmltv;
    bool _xmltvBusy;
    DateTime _xmltvTriedAt = DateTime.MinValue;
    CancellationTokenSource? _xmltvCts;

    /// <summary>Nach dem Laden der Senderlisten: gespeicherte Programmdaten sofort verwenden, bei Bedarf im Hintergrund aktualisieren.</summary>
    void StartXmltv() => _ = InitXmltvAsync();

    async Task InitXmltvAsync()
    {
        try
        {
            _xmltv ??= await Task.Run(XmltvStore.Load);
            ApplyXmltvAll();
            if (XmltvDue()) await UpdateXmltvAsync(manual: false);
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }

    bool XmltvDue() =>
        !PortalUrlHelper.IsLocalPortal(_settings.PortalUrl) && !_xmltvBusy && _services.Count > 0 && DateTime.Now - _xmltvTriedAt > XmltvRetry
        && (_xmltv == null || DateTime.Now - _xmltv.SavedAt > XmltvMaxAge);

    /// <summary>Alle Quellen laden und auswerten (Hintergrund); <paramref name="manual"/> zeigt Meldungen an.</summary>
    public async Task UpdateXmltvAsync(bool manual)
    {
        if (_xmltvBusy) { if (manual) Notify(Loc.T("msg_epg_running")); return; }
        if (_services.Count == 0) { if (manual) Notify(Loc.T("msg_not_connected")); return; }

        _xmltvBusy = true;
        _xmltvTriedAt = DateTime.Now;
        _xmltvCts = new CancellationTokenSource();
        var ct = _xmltvCts.Token;
        try
        {
            if (manual)
            {
                Notify(Loc.T("msg_epg_updating"));
                SetPhaseHint(Loc.T("msg_epg_updating"));
                ClearAllEpgCaches();
            }

            var targets = _services.Where(kv => kv.Key != AllRef).SelectMany(kv => kv.Value)
                .Select(c => new EpgTarget(c.EpgKey, c.TvgId, ChannelKey.EpgName(c.Name)))
                .DistinctBy(t => t.Key + "|" + t.TvgId + "|" + t.NameKey).ToList();

            var store = await Task.Run(async () => await XmltvUpdater.UpdateAsync(XmltvSources.Load(), targets, null, ct), ct);

            if (store.Events.Count == 0)
            {
                if (manual) Notify(Loc.T("msg_epg_failed"));
                return;
            }

            // Sender, die in diesem Lauf nicht vorkamen (Quelle zeitweise nicht erreichbar), behalten ihr noch gültiges Programm
            if (_xmltv != null)
            {
                var now = DateTime.Now;
                foreach (var (key, events) in _xmltv.Events)
                {
                    if (store.Events.ContainsKey(key)) continue;
                    var valid = events.Where(e => e.End > now).ToList();
                    if (valid.Count > 0) store.Events[key] = valid;
                }
            }

            _xmltv = store;
            await Task.Run(store.Save, ct);
            ApplyXmltvAll();
            if (manual) Notify(Loc.T("msg_epg_done", store.Events.Count, store.SourcesUsed));
        }
        catch (OperationCanceledException) { /* App wird beendet */ }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            if (manual) Notify(Loc.T("msg_epg_failed"));
        }
        finally { _xmltvBusy = false; if (manual) SetPhaseHint(""); }
    }

    public void ClearAllEpgCaches()
    {
        _epgPreloadCts?.Cancel();
        _xmltv = null;
        _epgBulk = null;
        _epgBulkAt = DateTime.MinValue;
        _lastFullEpgRefresh = DateTime.MinValue;
        _lastAutoEpgCheck = DateTime.MinValue;
        try
        {
            if (Directory.Exists(AppPaths.CacheDirectory))
            {
                foreach (var f in Directory.GetFiles(AppPaths.CacheDirectory, "epg-*.*"))
                    try { File.Delete(f); } catch { }
            }
            var reportFile = Path.Combine(AppPaths.DataDirectory, "missing-epg.txt");
            if (File.Exists(reportFile)) try { File.Delete(reportFile); } catch { }
        }
        catch { }
        foreach (var kv in _services)
        {
            foreach (var ch in kv.Value)
            {
                ch.Epg = new EpgData();
                if (ch.Variants != null)
                    foreach (var v in ch.Variants) v.Epg = new EpgData();
            }
        }
        if (Current != null) Current.Epg = new EpgData();
        if (_detailChannel != null) _detailChannel.Epg = new EpgData();
        if (_hoverChannel != null) _hoverChannel.Epg = new EpgData();
        ChannelBuilder.LinkEpg(_services.Values.SelectMany(l => l));
        RefreshAllViewsAfterEpg();
    }

    /// <summary>Programmdaten der öffentlichen Quellen in alle Sender übernehmen und die Anzeige auffrischen.</summary>
    void ApplyXmltvAll()
    {
        if (_xmltv == null || PortalUrlHelper.IsLocalPortal(_settings.PortalUrl)) return;
        foreach (var kv in _services)
        {
            if (kv.Key == AllRef) continue;       // gleiche Objekte wie in den Bouquets
            foreach (var c in kv.Value) ApplyXmltvTo(c);
        }
        ShareSiblingEpg();
        RefreshInfo();
        if (Mode == UiMode.ChannelList) { RefreshListRows(); RefreshDetail(); }
    }

    static readonly System.Text.RegularExpressions.Regex Round247 = new(@"24\s*[-/]\s*7", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Sender aus einem Bouquet mit „24 - 7“ bzw. „24/7“ im Namen (Dauerprogramm).</summary>
    static bool Is247(Channel c) => c.BouquetRef.Contains("ADULT", StringComparison.OrdinalIgnoreCase) || c.BouquetRef.Contains("XXX", StringComparison.OrdinalIgnoreCase) ||  Round247.IsMatch(c.BouquetRef) || Round247.IsMatch(c.Name);

    /// <summary>
    /// Portal-EPG hat Vorrang. Fehlt es (oder ist es abgelaufen), kommt das Programm aus XMLTV; ist das Portal-Programm kürzer, wird es
    /// danach mit XMLTV-Sendungen fortgesetzt (längere Vorschau im Langen EPG).
    /// </summary>
    void ApplyXmltvTo(Channel c)
    {
        if (PortalUrlHelper.IsLocalPortal(_settings.PortalUrl)) return;
        var now = DateTime.Now;
        var epg = c.Epg;
        if (epg.Events.Count > 0 && !epg.FromXmltv && (_xmltv == null || !_xmltv.Events.ContainsKey(c.EpgKey)) && epg.Events.Any(e => e.Start <= now && now < e.End)) return;

        if (_xmltv == null || !_xmltv.Events.TryGetValue(c.EpgKey, out var xs) || xs.Count == 0)
        {
            // Dauerprogramm-Sender („… 24 - 7“) ohne EPG: gekennzeichneter Ganztageseintrag statt leerer Anzeige
            if (Is247(c) && c.Now(now) == null)
            {
                var today = now.Date;
                var nextStart = epg.Events.Where(e => e.Start > now).Select(e => (DateTime?)e.Start).Min();
                if (nextStart is { } ns)
                {
                    epg.Events.Insert(0, new EpgEvent(today, ns - today, "Stream (24/7)", "", Placeholder: false));
                    epg.Events.Sort((a, b) => a.Start.CompareTo(b.Start));
                }
                else
                {
                    epg.Events.Clear();
                    for (int d = 0; d < 2; d++)
                        epg.Events.Add(new EpgEvent(today.AddDays(d), TimeSpan.FromDays(1), "Stream (24/7)", "", Placeholder: false));
                    epg.FromXmltv = true;
                }
            }
            return;
        }

        epg.Events.RemoveAll(e => e.Title == "Stream (24/7)");
        var fresh = xs.Where(e => e.End > now - TimeSpan.FromHours(1)).ToList();
        bool xmlHasCurrent = fresh.Any(e => e.Start <= now && now < e.End);
        if (fresh.Count > 0 && (xmlHasCurrent || epg.Events.Count == 0 || epg.FromXmltv || epg.Events.All(e => e.End <= now)))
        {
            epg.Events.Clear();
            epg.Events.AddRange(fresh);
            epg.FromXmltv = true;
        }
        else
        {
            epg.Events.RemoveAll(e => e.Title == "Stream (24/7)");
            if (epg.Events.Count == 0) return;
            var first = epg.Events.Min(e => e.Start);
            var before = xs.Where(e => e.End > now - TimeSpan.FromHours(1) && e.Start < first).ToList();
            if (before.Count > 0)
            {
                epg.Events.InsertRange(0, before);
                epg.Events.Sort((a, b) => a.Start.CompareTo(b.Start));
            }
            var last = epg.Events.Max(e => e.End);
            foreach (var e in xs)
                if (e.Start >= last) epg.Events.Add(e);
        }
    }
}
