using Avalonia.Input;
using Avalonia.Threading;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Kanalliste ─────────────

    // ───────────── Maus ─────────────

    // Rechter Bereich der Kanalliste: Langer EPG (Sendungstext) + EPG-Events
    Channel? _detailChannel;

    // Hover (Maus über einer Zeile): zeigt den EPG der Sendung unter der Maus, ohne die Markierung zu ändern
    bool _hoverActive;                 // Kanalliste: Maus über einer Kanal- oder Event-Zeile
    EpgEvent? _hoverEvent;
    Channel? _hoverChannel;            // Kanalliste: Sender unter der Maus – die Sendungen rechts zeigen dessen Programm
    EpgEvent? _hoverKeepEvent;         // Markierung in den Sendungen des markierten Senders (zum Wiederherstellen)
    readonly DispatcherTimer _hoverClearTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer _hoverEpgTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    EpgEvent? _epgHoverEvent;          // EPG-Fenster: Maus über einer Sendung
    string _detailChannelName = "", _detailTitle = "", _detailText = "";
    EpgEvent? _detailEvent;            // Sendung im Langen EPG der Kanalliste (Zeitzeile wird live berechnet)
    readonly DispatcherTimer _detailTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    // Hinweisleiste im TV-Bild: nur sichtbar, solange die Maus bewegt wurde
    bool _hintsActive = true;
    readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    double _wheelAcc;
    DateTime _lastBulk = DateTime.MinValue;
    bool _bulkBusy;

    /// <summary>Rohwert des Mausrads: ein Rastschritt = ein Element, feine Touchpad-Werte werden aufsummiert.</summary>
    public void Wheel(double deltaY, bool overEvents = false)
    {
        _wheelAcc += -deltaY;
        int steps = (int)_wheelAcc;
        _wheelAcc -= steps;
        if (steps != 0) ScrollList(steps, overEvents);
    }

    /// <summary>Mausrad außerhalb aller Fenster der Oberfläche (freie Bildfläche): Lautstärke, in jedem Modus.</summary>
    public void WheelVolume(double deltaY)
    {
        _wheelAcc += -deltaY;
        int steps = (int)_wheelAcc;
        _wheelAcc -= steps;
        if (steps != 0 && _api != null) ChangeVolume(steps < 0 ? +2 : -2);
    }

    /// <summary>Mausrad: markiert in Listen das nächste/vorherige Element, im TV-Bild ändert es die Lautstärke.</summary>
    public void ScrollList(int steps, bool overEvents = false)
    {
        // Maus ist von einer Kanalzeile in die Sendungen gewechselt: es werden die kommenden Sendungen des Hover-Senders
        // gescrollt (nicht die des markierten Senders); der Hover bleibt dabei bestehen
        if (Mode == UiMode.ChannelList && overEvents && _hoverChannel != null && !ReferenceEquals(_hoverChannel, _detailChannel))
        {
            _hoverClearTimer.Stop();
            EventPager.MoveClamped(steps);
            _hoverActive = true;
            _hoverEvent = EventPager.Selected?.Tag as EpgEvent;     // Langer EPG zeigt die gewählte Sendung des Hover-Senders
            UpdateDetail();
            return;
        }

        ClearHover();
        switch (Mode)
        {
            case UiMode.ChannelList:
                if (overEvents) EventPager.MoveClamped(steps);   // Mausrad über den EPG-Events wählt die Sendung
                else ChannelPager.MoveClamped(steps);
                break;
            case UiMode.Menu: MenuPager.MoveClamped(steps); break;
            case UiMode.Epg: EpgPager.MoveClamped(steps); break;
            case UiMode.Tv: if (_api != null) ChangeVolume(steps < 0 ? +2 : -2); break;
        }
    }

    /// <summary>Linksklick auf eine Listenzeile.</summary>
    public void ClickRow(Row row)
    {
        switch (Mode)
        {
            case UiMode.ChannelList:
                if (row.Tag is int bouquetIndex) { ChannelPager.SelectRow(row); ChooseBouquet(bouquetIndex); break; }   // Bouquetliste
                if (row.Tag is EpgEvent) { EventPager.SelectRow(row); break; }   // Sendung im Langen EPG anzeigen
                if (_favMoveMode) { if (!_favGrabbed) ChannelPager.SelectRow(row); ToggleFavGrab(); break; }
                ChannelPager.SelectRow(row);
                ActivateChannelSelection();
                break;
            case UiMode.Menu: MenuPager.SelectRow(row); row.Action?.Invoke(); break;
            case UiMode.Epg: EpgPager.SelectRow(row); break;
        }
    }

    /// <summary>
    /// Rechtsklick auf eine Zeile der Kanalliste (auch „Alle Kanäle“): EPG-Liste dieses Senders öffnen
    /// (der Hover-Sender, nicht die Markierung). Zurück (Esc/Rechtsklick) führt in die Kanalliste.
    /// </summary>
    public bool RightClickRow(Row row)
    {
        if (Mode != UiMode.ChannelList || row.Tag is not Channel c) return false;
        ClearHover();
        OpenEpg(c, UiMode.ChannelList);
        return true;
    }

    /// <summary>Infobar ein-/ausblenden (Taste I bzw. Rechtsklick im TV-Bild).</summary>
    public void ToggleInfoBar()
    {
        if (Mode != UiMode.Tv || _api == null) return;
        if (InfoBarVisible) { InfoBarVisible = false; _infoTimer.Stop(); }
        else ShowInfoBar();
    }

    /// <summary>Maus bewegt sich über dem Langen EPG der Info: Infobar stehen lassen (Ausblend-Zeit startet neu).</summary>
    public void KeepInfoBar()
    {
        if (InfoBarVisible) ShowInfoBar();
    }

    /// <summary>Rechter Doppelklick im TV-Bild: EPG des aktuellen Senders.</summary>
    public void OpenCurrentEpg()
    {
        if (Mode == UiMode.Tv && _api != null && Current != null) OpenEpg(Current, UiMode.Tv);
    }

    /// <summary>Klick auf den Anzeigebereich der Uhr (oben rechts): Uhr ein-/ausblenden.</summary>
    public void ToggleClock()
    {
        _settings.ShowClock = !_settings.ShowClock;
        _settings.Save();
        Raise(nameof(ClockVisible));
    }

    /// <summary>
    /// Maus über einer Listenzeile (null = nicht über einer Zeile). Zeigt den EPG der Sendung unter der Maus an:
    /// Kanalzeile → laufende Sendung des Senders, Event-Zeile → diese Sendung. Die Markierung bleibt unverändert.
    /// </summary>
    public void HoverRow(Row? row)
    {
        switch (Mode)
        {
            case UiMode.ChannelList:
            {
                // Verlässt die Maus eine Kanalzeile ohne auf eine andere zu treffen: kurze Schonfrist, damit sie in das
                // EPG-Fenster wechseln kann (der Spalt zwischen den Fenstern liegt in keinem davon)
                if (row == null && _hoverChannel != null)
                {
                    if (!_hoverClearTimer.IsEnabled) _hoverClearTimer.Start();
                    return;
                }
                _hoverClearTimer.Stop();

                EpgEvent? ev = null;
                bool active = false;
                if (row?.Tag is Channel c)
                {
                    // Zurück aus dem EPG-Fenster in die Kanalliste: Hover gilt wieder dem Sender unter der Maus, auch wenn es
                    // derselbe wie vorher ist (Sendungsliste und Langer EPG beginnen wieder bei seiner laufenden Sendung)
                    bool fromDetail = _hoverFromDetail;
                    _hoverFromDetail = false;
                    SetHoverChannel(c);
                    if (fromDetail && ReferenceEquals(c, _hoverChannel) && !ReferenceEquals(c, _detailChannel))
                    {
                        BuildDetail(c, null);
                        _hoverEpgTimer.Stop();
                        _hoverEpgTimer.Start();
                    }
                    ev = c.Now(DateTime.Now);
                    active = true;
                }
                else if (row?.Tag is EpgEvent e) { ev = e; active = true; _hoverFromDetail = true; }   // Maus auf den Sendungen: der Hover-Sender bleibt
                else SetHoverChannel(null);

                if (active == _hoverActive && ReferenceEquals(ev, _hoverEvent)) return;
                _hoverActive = active;
                _hoverEvent = ev;
                UpdateDetail();
                break;
            }
            case UiMode.Epg:
            {
                var ev = row?.Tag as EpgEvent;
                if (ReferenceEquals(ev, _epgHoverEvent)) return;
                _epgHoverEvent = ev;
                RaiseEpgDetail();
                break;
            }
        }
    }

    /// <summary>Maus ist im EPG-Fenster der Kanalliste (Langer EPG/Sendungen, nicht auf einer Zeile): der Hover-Zustand bleibt.</summary>
    public void HoverDetailArea()
    {
        _hoverClearTimer.Stop();
        if (_hoverChannel != null) _hoverFromDetail = true;
    }

    bool _hoverFromDetail;    // Maus war im EPG-Fenster (Hover-Sender bleibt dort stehen)

    /// <summary>
    /// Maus über einer Kanalzeile: Die Sendungen rechts (EPG-Events) zeigen die kommenden Sendungen dieses Senders,
    /// ohne die Markierung zu ändern. Das volle EPG des Senders wird bei ruhender Maus nachgeladen.
    /// </summary>
    /// <summary>Hover-Markierung der Kanalzeile setzen: nur die Zeile des Hover-Senders (auch wenn die Maus im EPG-Fenster ist).</summary>
    void MarkHoverRow()
    {
        foreach (var row in ChannelPager.AllRows)
            row.IsHovered = _hoverChannel != null && ReferenceEquals(row.Tag, _hoverChannel);
    }

    void SetHoverChannel(Channel? c)
    {
        if (ReferenceEquals(c, _hoverChannel)) return;
        var previous = _hoverChannel;
        _hoverChannel = c;
        MarkHoverRow();

        if (c == null || ReferenceEquals(c, _detailChannel))
        {
            _hoverEpgTimer.Stop();
            if (previous != null && !ReferenceEquals(previous, _detailChannel))
                BuildDetail(_detailChannel, _hoverKeepEvent);     // zurück zu den Sendungen des markierten Senders
            UpdateDetail();
            return;
        }

        if (previous == null || ReferenceEquals(previous, _detailChannel))
            _hoverKeepEvent = EventPager.Selected?.Tag as EpgEvent;   // Auswahl des markierten Senders merken

        BuildDetail(c, null);
        UpdateDetail();
        _hoverEpgTimer.Stop();
        _hoverEpgTimer.Start();
    }

    async Task LoadHoverEpgAsync()
    {
        _hoverEpgTimer.Stop();
        var c = _hoverChannel;
        if (c == null || _api == null || Mode != UiMode.ChannelList) return;
        if (c.EpgLoaded && DateTime.Now - c.EpgLoadedAt < TimeSpan.FromMinutes(5)) return;
        await LoadEpgAsync(c);
    }

    /// <summary>Hover zurücknehmen (z. B. wenn Tastatur oder Mausrad die Markierung bewegen).</summary>
    public void ClearHover()
    {
        _hoverClearTimer.Stop();
        _hoverFromDetail = false;
        if (_hoverChannel != null) SetHoverChannel(null);   // Sendungen des markierten Senders wiederherstellen
        if (_hoverActive)
        {
            _hoverActive = false;
            _hoverEvent = null;
            UpdateDetail();
        }
        if (_epgHoverEvent != null)
        {
            _epgHoverEvent = null;
            RaiseEpgDetail();
        }
    }

    void RaiseEpgDetail()
    {
        Raise(nameof(EpgDetailTitle));
        Raise(nameof(EpgDetailTimes));
        Raise(nameof(EpgDetailText));
    }

    /// <summary>Mausbewegung/-klick: Hinweisleiste im TV-Bild einblenden, nach Ruhe wieder ausblenden.</summary>
    public void ResetChannelListTimer() { _listTimer.Stop(); if (_favMoveMode) return; int sec = _listDurations[_settingSlots[3]]; if (sec > 0 && Mode == UiMode.ChannelList && Current != null) { _listTimer.Interval = TimeSpan.FromSeconds(sec); _listTimer.Start(); } }

    public void NotifyMouseActivity()
    {
        if (!_hintsActive)
        {
            _hintsActive = true;
            Raise(nameof(HintVisible));
        }
        ResetChannelListTimer();
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    /// <summary>Mittlere Maustaste: öffnet das Hauptmenü nur im TV-Bild; ein offenes Menü wird geschlossen.</summary>
    public void ToggleMenu()
    {
        if (Mode == UiMode.Menu) CloseMenu();
        else if (Mode == UiMode.Tv) OpenMainMenu();
    }

    /// <summary>Linksklick ins Videobild (TV-Modus) öffnet die Kanalliste.</summary>
    public void ClickBackground()
    {
        if (Mode == UiMode.Tv && (_api != null || _bouquets.Count > 0)) OpenChannelListSmart();
    }

    /// <summary>Klick neben ein Fenster (Kanalliste, EPG, Menü) schließt es.</summary>
    public void CloseCurrentView()
    {
        switch (Mode)
        {
            case UiMode.ChannelList: Mode = UiMode.Tv; break;
            case UiMode.Epg: Mode = _epgReturn; break;
            case UiMode.Menu: CloseMenu(); break;
        }
    }

    /// <summary>Pfeil-Buttons im Titel des EPG: anderen Sender des Bouquets anzeigen (schaltet nicht um).</summary>
    public void ChangeEpgChannelBy(int delta)
    {
        var cur = _epgChannel;
        if (Mode != UiMode.Epg || cur == null || _bouquets.Count == 0) return;
        if (!_services.TryGetValue(AllMode ? AllRef : _bouquets[_bouquet].Ref, out var all)) return;

        var list = Sorted(all);
        if (list.Count == 0) return;

        int i = list.FindIndex(c => ChannelKey.Of(c.Ref) == ChannelKey.Of(cur.Ref));
        i = i < 0 ? (delta > 0 ? 0 : list.Count - 1) : (i + delta + list.Count) % list.Count;

        _epgChannel = list[i];
        BuildEpgRows(_epgChannel);
        Raise(nameof(EpgChannelName));
        _ = LoadEpgAsync(_epgChannel);
    }

    /// <summary>Farbtasten der Kanalliste (F1–F4 bzw. Mausklick auf die Fußzeile).</summary>
    public void ColorKey(int n)
    {
        if (Mode != UiMode.ChannelList) return;
        if (_favMoveMode || (_pickerActive && n != 5)) return;          // in der Bouquetliste nur F5
        switch (n)
        {
            case 5: ToggleBouquetPicker(); break;     // F5: Bouquetliste
            case 1: if (AllMode) OpenChannelList(); else OpenChannelListAll(); break;   // Rot: Alle Kanäle <-> Bouquet-Liste
            case 2: _ = RefreshBouquetAsync(); break;                 // Grün: aktualisieren
            case 3:                                                   // Gelb: Sortierung
                if (ViewingAll)
                {
                    Notify(Loc.T("msg_all_sorted"));
                    break;
                }
                _sortByName = !_sortByName;
                _settingSlots[1] = _sortByName ? 1 : 0;
                Raise(nameof(SortText));
                _ = ReloadListAsync(ChannelPager.Selected?.Tag as Channel, 0, refreshEpg: false);
                break;
            case 4:                                                   // Blau: EPG des markierten Senders
                if (ChannelPager.Selected?.Tag is Channel c) OpenEpg(c, UiMode.ChannelList);
                break;
        }
    }

    /// <summary>Pfeil-Buttons im Titel der Kanalliste.</summary>
    public void ChangeBouquetBy(int delta)
    {
        if (Mode == UiMode.ChannelList && !_favMoveMode) _ = ChangeBouquetAsync(delta);
    }

    void ActivateChannelSelection()
    {
        if (ChannelPager.Selected?.Tag is Channel ch)
        {
            bool wasAll = AllMode;
            Mode = UiMode.Tv;
            if (wasAll) SelectBouquetOf(ch);       // Zappen läuft danach im Bouquet des gewählten Senders
            SetChannel(ch);
        }
    }

    /// <summary>Ist dies der Eintrag, der gerade läuft? (derselbe Sender kann in mehreren Bouquets stehen)</summary>
    bool IsCurrent(Channel c) =>
        Current != null
        && ChannelKey.Of(c.Ref) == ChannelKey.Of(Current.Ref)
        && (Current.BouquetRef.Length == 0 || ViewingAll || Current.BouquetRef == c.BouquetRef);

    bool _allMode;

    /// <summary>Eigene Kanalliste "Alle Kanäle": alle Sender alphabetisch, ohne Bouquet-Umschaltung.</summary>
    bool AllMode
    {
        get => _allMode;
        set
        {
            if (_allMode == value) return;
            _allMode = value;
            Raise(nameof(BouquetNavVisible));
            Raise(nameof(BouquetName));
            Raise(nameof(SortText));
            Raise(nameof(F1Text));
        }
    }

    bool ViewingAll => _allMode;
    public bool BouquetNavVisible => !_allMode && !_pickerActive;                       // ◀ ▶ nur in der Bouquet-Liste
    public string F1Text => _allMode ? Loc.T("f1_bouquets") : Loc.T("f1_all");

    string ListTitle(Channel c) => c.Name;

    /// <summary>Wechselt zum Bouquet des Senders (nur wenn er im aktuellen Bouquet nicht vorkommt).</summary>
    void SelectBouquetOf(Channel? c)
    {
        if (c == null || _bouquets.Count == 0) return;

        int i = _bouquets.FindIndex(b => b.Ref == c.BouquetRef);
        if (i < 0)   // Sender ohne Bouquet-Zuordnung (z. B. per Fernbedienung gewählt)
        {
            var norm = ChannelKey.Of(c.Ref);
            if (_services.TryGetValue(_bouquets[_bouquet].Ref, out var cur) && cur.Any(x => ChannelKey.Of(x.Ref) == norm))
                return;
            i = _bouquets.FindIndex(b => b.Ref != AllRef && _services.TryGetValue(b.Ref, out var l) && l.Any(x => ChannelKey.Of(x.Ref) == norm));
        }
        if (i < 0 || i == _bouquet) return;

        _bouquet = i;
        _settings.LastBouquet = _bouquets[i].Ref;
        _settings.Save();
        Raise(nameof(BouquetName)); Raise(nameof(SortText));
    }
}
