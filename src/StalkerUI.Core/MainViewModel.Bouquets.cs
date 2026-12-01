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
        if (Mode != UiMode.ChannelList || _bouquets.Count == 0) return;
        if (PortalStore.LoadAll(_settings).Count > 1 && PortalSwitchDialogRequested != null) { PortalSwitchDialogRequested.Invoke(); return; }
        if (!_pickerActive) { OpenBouquetPicker(); return; } if (_satBouquets.Count > 0 && _stalkerBouquets.Count > 0) { ApplyBouquetWorld(useSat: !_satMode); OpenBouquetPicker(); } else CloseBouquetPicker();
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
