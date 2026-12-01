using System.Globalization;
using Avalonia.Input;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€ Langer EPG + EPG-Events (rechts neben der Kanalliste) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

    void OnListSelectionChanged()
    {
        if (Mode != UiMode.ChannelList) return;

        var c = ChannelPager.Selected?.Tag as Channel;
        if (ReferenceEquals(c, _detailChannel)) return;   // nur wenn wirklich ein anderer Sender markiert wurde

        _detailChannel = c;
        BuildDetail(c, null);

        _detailTimer.Stop();
        if (c != null) _detailTimer.Start();               // volles EPG erst nachladen, wenn die Auswahl ruht
    }

    void BuildDetail(Channel? c, EpgEvent? keep)
    {
        var now = DateTime.Now;
        var rows = new List<Row>();
        if (c != null)
        {
            foreach (var e in c.Events.Where(x => x.End > now).OrderBy(x => x.Start).Take(40))
            {
                rows.Add(new Row
                {
                    Left = e.Start.Date == now.Date ? e.Start.ToString("HH:mm") : e.Start.ToString("ddd HH:mm", Loc.Culture),
                    Title = e.Title,
                    Right = $"{(int)e.Duration.TotalMinutes} min",
                    Progress = e.ProgressAt(now),
                    ShowProgress = e.Start <= now && now < e.End,
                    Tag = e,
                });
            }
        }

        int idx = keep == null ? 0 : rows.FindIndex(r => r.Tag is EpgEvent ev && ev.Start == keep.Start);
        EventPager.Load(rows, Math.Max(0, idx), 0);        // lÃ¶st UpdateDetail() aus
    }

    public void RefreshDetail()
    {
        if (Mode != UiMode.ChannelList) return;
        var shown = _hoverChannel ?? _detailChannel;      // angezeigt wird der Sender unter der Maus, sonst der markierte
        if (shown == null) return;
        BuildDetail(shown, ReferenceEquals(shown, _detailChannel) ? EventPager.Selected?.Tag as EpgEvent : null);
    }

    void UpdateDetail()
    {
        var ev = _hoverActive ? _hoverEvent : EventPager.Selected?.Tag as EpgEvent;
        var c = _hoverActive && _hoverChannel != null ? _hoverChannel : _detailChannel;

        _detailChannelName = c == null ? "" : c.Number > 0 ? $"{c.Number}  {c.Name}" : c.Name;
        _detailTitle = ev?.Title ?? (_hoverActive ? Loc.T("epg_none")
            : c == null ? "" : c.EpgLoadedAt == default ? Loc.T("epg_loading") : Loc.T("epg_none"));
        _detailEvent = ev;
        _detailText = ev == null ? ""
            : string.IsNullOrWhiteSpace((ev.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n")) ? Loc.T("epg_no_desc") : (ev.Description ?? "").Replace("\\r\\n", "\n").Replace("\\n", "\n");

        Raise(nameof(DetailChannelName));
        Raise(nameof(DetailTitle));
        Raise(nameof(DetailTimes));
        Raise(nameof(DetailText));
    }

    async Task LoadDetailEpgAsync()
    {
        _detailTimer.Stop();
        var c = _detailChannel;
        if (!_epgPreloadComplete || c == null || _api == null || Mode != UiMode.ChannelList) return;
        if (c.EpgLoaded && DateTime.Now - c.EpgLoadedAt < TimeSpan.FromMinutes(5)) return;
        await LoadEpgAsync(c);
    }

    /// <summary>Aktualisiert Fortschritt und Sendungstitel aller Kanalzeilen.</summary>
    void RefreshListRows()
    {
        var now = DateTime.Now;
        if (_hoverChannel != null) MarkHoverRow();      // Zeilen kÃ¶nnen neu aufgebaut worden sein
        foreach (var row in ChannelPager.AllRows)
        {
            if (row.Tag is not Channel c) continue;
            var e = c.Now(now);
            row.Progress = e?.ProgressAt(now) ?? 0;
            row.Right = e?.Title ?? "";
            row.Title = ListTitle(c);
            row.IsPlaying = IsCurrent(c);
        }

        foreach (var row in EventPager.AllRows)
        {
            if (row.Tag is not EpgEvent ev) continue;
            row.Progress = ev.ProgressAt(now);
            row.ShowProgress = ev.Start <= now && now < ev.End;
        }
    }

    /// <summary>LÃ¤dt "jetzt/nÃ¤chste" fÃ¼r alle Sender des Bouquets neu (solange die Kanalliste offen ist).</summary>
    async Task RefreshBulkAsync()
    {
        if (!_epgPreloadComplete) return;
        _bulkBusy = true;
        try { if (AllMode) await LoadBulkEpgAllAsync(); else await LoadBulkEpgAsync(_bouquet); }
        catch { /* beim nÃ¤chsten Intervall erneut */ }
        finally
        {
            _bulkBusy = false;
            _lastBulk = DateTime.Now;
        }
        RefreshListRows();
        RefreshDetail();
    }

    /// <summary>Kommt der Sender in mindestens einem Bouquet vor?</summary>
    bool InAnyBouquet(Channel c)
    {
        var key = ChannelKey.Of(c.Ref);
        foreach (var b in _bouquets)
            if (_services.TryGetValue(b.Ref, out var list) && list.Any(x => ChannelKey.Of(x.Ref) == key))
                return true;
        return false;
    }

    /// <summary>
    /// Enter bzw. Klick im TV-Bild: Steht der aktuelle Sender in keinem Bouquet, Ã¶ffnet â€žAlle KanÃ¤leâ€œ
    /// (nur dort lÃ¤sst er sich markieren), sonst die Kanalliste des Bouquets.
    /// </summary>
    void OpenChannelListSmart()
    {
        if (Current != null && _services.Count > 0 && !InAnyBouquet(Current)) OpenChannelListAll();
        else OpenChannelList();
    }

    /// <summary>F1 in der Kanalliste: Liste mit allen Sendern der Playlist, der laufende Sender ist markiert.</summary>
    void OpenChannelListAll()
    {
        if (_bouquets.Count == 0) return;

        CloseInfoBar();
        AllMode = true;                                 // eigene Liste, das Bouquet bleibt unverÃ¤ndert
        _detailChannel = null;
        BuildDetail(null, null);
        Mode = UiMode.ChannelList;
        _ = ReloadListAsync(Current, 0, refreshEpg: true);
    }

    void OpenChannelList()
    {
        CloseInfoBar();
        AllMode = false;
        SelectBouquetOf(Current);      // Liste startet im Bouquet des aktuellen Senders
        _detailChannel = null;
        BuildDetail(null, null);
        Mode = UiMode.ChannelList;
        _ = ReloadListAsync(Current, 0, refreshEpg: true);   // und markiert den aktuellen Sender
    }

    async Task ReloadListAsync(Channel? select, int fallback, bool refreshEpg)
    {
        if (_bouquets.Count == 0) return;
        int idx = _bouquet;
        bool all = AllMode;
        try
        {
            if (!_services.ContainsKey(all ? AllRef : _bouquets[idx].Ref))
                ChannelPager.Load(new List<Row> { new() { Title = Loc.T("list_loading") } });

            var list = all ? await GetAllChannelsAsync() : await GetChannelsAsync(idx);
            if (idx != _bouquet || all != AllMode) return;
            BuildListRows(list, select, fallback);
            Raise(nameof(BouquetName));
            Raise(nameof(SortText));
            Raise(nameof(F1Text));
            RaiseFavMoveProps();

            if (refreshEpg && _epgPreloadComplete)
            {
                if (all) await LoadBulkEpgAllAsync();
                else await LoadBulkEpgAsync(idx);

                if (idx == _bouquet && all == AllMode && Mode == UiMode.ChannelList)
                {
                    BuildListRows(list, ChannelPager.Selected?.Tag as Channel, ChannelPager.Index, ChannelPager.Top);
                    RefreshDetail();
                }
            }
        }
        catch (Exception ex) { Notify(Loc.T("msg_list_error", Short(ex))); }
    }

    void BuildListRows(List<Channel> channels, Channel? select, int fallback, int? top = null)
    {
        var list = Sorted(channels);
        if (_channelFilter.Length > 0) list = list.Where(c => c.Name.Contains(_channelFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        var now = DateTime.Now;
        var rows = list.Select(c =>
        {
            var e = c.Now(now);
            return new Row
            {
                Left = c.Number.ToString(),
                Title = ListTitle(c),
                IsPlaying = IsCurrent(c),
                Right = e?.Title ?? "",
                Progress = e?.ProgressAt(now) ?? 0,
                ShowProgress = true,
                ShowStar = true,
                IsFavorite = IsFavorite(c),
                Tag = c,
            };
        }).ToList();

        int idx = -1;
        if (select != null)
        {
            var selBaseRef = select.Ref.Split('|')[0];
            var selKey = ChannelKey.Of(selBaseRef);
            var selNameKey = ChannelKey.CleanKey(string.IsNullOrEmpty(select.RawName) ? select.Name : select.RawName);
            idx = list.FindIndex(c =>
                c.Ref == select.Ref ||
                c.Ref.Split('|')[0] == selBaseRef ||
                ChannelKey.Of(c.Ref.Split('|')[0]) == selKey ||
                (c.Variants != null && c.Variants.Any(v => v.Ref == selBaseRef || ChannelKey.Of(v.Ref) == selKey)));
            if (idx < 0 && selNameKey.Length > 0)
                idx = list.FindIndex(c => ChannelKey.CleanKey(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName) == selNameKey);
        }
        ChannelPager.Load(rows, idx >= 0 ? idx : fallback, top);
        ListRowsChanged?.Invoke();
    }
    public event Action? ListRowsChanged;
    async Task ChangeBouquetAsync(int delta) { if (_bouquets.Count == 0 || AllMode) return; _channelFilter = ""; _bouquet = (_bouquet + delta + _bouquets.Count) % _bouquets.Count; if (_bouquets[_bouquet].Ref != AllRef) { _settings.LastBouquet = _bouquets[_bouquet].Ref; _settings.Save(); } Raise(nameof(BouquetName)); Raise(nameof(SortText)); RaiseFavMoveProps(); await ReloadListAsync(Current, 0, refreshEpg: true); }
    Task RefreshBouquetAsync() => ReloadChannelListsAsync();
}