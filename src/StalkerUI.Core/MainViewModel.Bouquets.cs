using Avalonia.Input;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Bouquetliste (F5 / Klick auf den Kopf der Kanalliste) ─────────────

    bool _pickerActive;
    Channel? _pickerReturn;        // Markierung der Kanalliste vor dem Öffnen (zum Wiederherstellen)

    public event Action? PortalSwitchDialogRequested;

    public bool BouquetPickerActive => _pickerActive;

    /// <summary>F5 bzw. Klick auf den Kopf der Kanalliste: Liste aller Bouquets ein-/ausblenden.</summary>
    public void ToggleBouquetPicker()
    {
        if (Mode != UiMode.ChannelList || _favMoveMode) return;
        var active = PortalStore.GetActivePortal(_settings);
        int curMode = PortalStore.ResolveEffectiveListMode(active);
        if (!_pickerActive && curMode != 0 && _bouquets.Count > 0)
        {
            OpenBouquetPicker();
            return;
        }
        _pickerActive = false;
        RaisePickerState();
        _ = CycleListSourceModeAsync();
    }

    public async Task CycleListSourceModeAsync()
    {
        var active = PortalStore.GetActivePortal(_settings);
        int cur = PortalStore.ResolveEffectiveListMode(active);
        bool hasPortalPl = PortalStore.HasPortalPlaylist(active);
        bool hasGlobalPl = PortalStore.HasGlobalPlaylist();

        var available = new List<int> { 0 };
        if (hasPortalPl) available.Add(1);
        if (hasGlobalPl) available.Add(2);

        if (available.Count <= 1)
        {
            if (_bouquets.Count > 0 && !_pickerActive) OpenBouquetPicker();
            else Notify("Keine weitere Playlist (Portal / Global) vorhanden");
            return;
        }

        int pos = available.IndexOf(cur);
        int next = available[(pos + 1) % available.Count];
        PortalStore.SetPortalListMode(_settings, next);
        var (savedB, savedCh) = PortalStore.LoadPortalChannelState(_settings, next);
        _settings.LastBouquet = savedB;
        _settings.LastChannel = savedCh;
        _settings.Save();
        _satMode = false;

        string label = next == 2 ? "Globale Playlist" : (next == 1 ? "Portal-Playlist" : "Portal-Genres");
        Notify($"Quelle: {label}");
        await ReloadChannelListsAsync(forceRebuild: false);
    }

    void OpenBouquetPicker()
    {
        ClearHover();
        _pickerReturn = ChannelPager.Selected?.Tag as Channel;
        _pickerActive = true;
        _detailChannel = null;
        BuildDetail(null, null);

        var rows = new List<Row>();
        int selected = 0;
        for (int i = 0; i < _bouquets.Count; i++)
        {
            if (_bouquets[i].Ref == AllRef) continue;
            if (i == _bouquet && !AllMode) selected = rows.Count;
            int count = _services.TryGetValue(_bouquets[i].Ref, out var list) ? list.Count : 0;
            rows.Add(new Row { Left = (rows.Count + 1).ToString(), Title = _bouquets[i].Name, Right = count > 0 ? count.ToString() : "", Tag = i });
        }
        ChannelPager.Load(rows, selected);
        RaisePickerState();
    }

    /// <summary>Bouquetliste schließen, ohne ein Bouquet zu wählen: die vorherige Kanalliste kommt zurück.</summary>
    void CloseBouquetPicker()
    {
        _pickerActive = false;
        RaisePickerState();
        _detailChannel = null;
        _ = ReloadListAsync(_pickerReturn ?? Current, 0, refreshEpg: true);
    }

    /// <summary>
    /// Bouquet gewählt: dessen Kanalliste wird angezeigt, markiert ist der zuletzt gewählte Sender dieses Bouquets,
    /// sonst der erste.
    /// </summary>
    void ChooseBouquet(int index)
    {
        if (index < 0 || index >= _bouquets.Count) return;

        _pickerActive = false;
        AllMode = false;
        _bouquet = index;
        _settings.LastBouquet = _bouquets[index].Ref;
        _settings.Save();
        RaisePickerState();
        Raise(nameof(SortText));

        _detailChannel = null;
        BuildDetail(null, null);
        Channel? select = _settings.BouquetLast.TryGetValue(_bouquets[index].Ref, out var last) ? new Channel { Ref = last } : null;
        _ = ReloadListAsync(select, 0, refreshEpg: true);       // fehlt der Sender (mehr), bleibt der erste Eintrag markiert
    }

    void RaisePickerState()
    {
        Raise(nameof(BouquetName)); if (_bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref != AllRef) { _settings.LastBouquet = _bouquets[_bouquet].Ref; _settings.Save(); }
        Raise(nameof(BouquetNavVisible));
        Raise(nameof(BouquetPickerActive));
    }

    void KeyPicker(Key k)
    {
        switch (k)
        {
            case Key.Up: ChannelPager.Move(-1); break;
            case Key.Down: ChannelPager.Move(1); break;
            case Key.PageUp: ChannelPager.MovePage(-1); break;
            case Key.PageDown: ChannelPager.MovePage(1); break;
            case Key.Enter: if (ChannelPager.Selected?.Tag is int i) ChooseBouquet(i); break;
            case Key.Escape: case Key.Back: case Key.M: CloseBouquetPicker(); break;
        }
    }
}
