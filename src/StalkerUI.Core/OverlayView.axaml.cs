using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace StalkerUI;

/// <summary>
/// Die Neutrino-OberflÃ¤che (Infobar, Kanalliste, EPG, MenÃ¼ â€¦) als Control mit transparentem Hintergrund.
/// Desktop: liegt in einem rahmenlosen, transparenten Fenster Ã¼ber dem Videobild (OverlayWindow).
/// Android: liegt in einer Viewbox (feste DesigngrÃ¶ÃŸe 1280Ã—720) direkt Ã¼ber dem Videobild.
/// </summary>
public partial class OverlayView : UserControl
{
    readonly MainViewModel _vm;
    string _lastDetailText = "", _lastEpgDetailText = "", _lastInfoText = "";
    readonly DispatcherTimer _clickTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    readonly DispatcherTimer _rightTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    DateTime _lastRightPress = DateTime.MinValue;

    // Mauszeiger im Vollbild nach kurzer Ruhe ausblenden
    readonly DispatcherTimer _cursorTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    readonly Cursor _hiddenCursor = new(StandardCursorType.None);
    bool _fullscreen, _cursorHidden;
    Point _lastPointer;

    /// <summary>Doppelklick ins Videobild.</summary>
    public event Action? ToggleFullscreenRequested;


    public OverlayView(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        // Langer EPG: bei neuem Text wieder nach oben scrollen (nicht bei unverÃ¤ndertem Text)
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.ListRowsChanged += ScheduleRehover;

        // Einzelklick ins Videobild (Kanalliste Ã¶ffnen) wird kurz verzÃ¶gert,
        // damit ein Doppelklick (Vollbild) nicht zuerst die Liste Ã¶ffnet.
        _clickTimer.Tick += (_, _) =>
        {
            _clickTimer.Stop();
            _vm.ClickBackground();
        };

        // Rechtsklick: Infobar (verzÃ¶gert); rechter Doppelklick: EPG
        _rightTimer.Tick += (_, _) =>
        {
            _rightTimer.Stop();
            if (_vm.Mode != UiMode.Tv) return;
            if (_vm.InfoBarVisible) _vm.OpenCurrentEpg();   // Infobar sichtbar: EPG des Senders
            else _vm.ToggleInfoBar();                       // sonst Infobar zeigen
        };

        _cursorTimer.Tick += (_, _) =>
        {
            _cursorTimer.Stop();
            if (_fullscreen) { if (OverlayActive) { ShowCursor(); _cursorTimer.Start(); return; } if (!_cursorHidden) { Cursor = _hiddenCursor; _cursorHidden = true; } }
        };
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        PointerExited += (_, _) => { _pointerInside = false; _vm.HoverRow(null); };
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnMiddlePressed, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Touch-GerÃ¤te kennen kein Hover: NavigationsschaltflÃ¤chen der ListenkÃ¶pfe immer anzeigen.</summary>
    public void SetTouchMode(bool on) => Classes.Set("touch", on);

    /// <summary>Wird beim Wechsel des Vollbildmodus aufgerufen (steuert nur das Ausblenden des Mauszeigers).</summary>
    public void SetFullscreen(bool on)
    {
        _fullscreen = on;
        _vm.IsFullscreen = on;
        if (ChannelListGrid != null) ChannelListGrid.ColumnDefinitions = new ColumnDefinitions(on ? "1.12*,12,0.88*" : "*,12,480");
        ShowCursor();
        _cursorTimer.Stop();
        if (on) _cursorTimer.Start();
    }

    bool OverlayActive => _vm.Mode != UiMode.Tv || _vm.InfoBarVisible || _vm.NumberPadVisible || _vm.VolumeVisible || _vm.MessageVisible || _vm.HintVisible;
    bool _pointerInside, _rehoverQueued;
    void ApplyHover(Visual? source)
    {
        Row? hoveredRow = null;
        if (source != null)
            foreach (var v in source.GetSelfAndVisualAncestors())
                if (v is Border rowBorder && rowBorder.Classes.Contains("row") && rowBorder.DataContext is Row r) { hoveredRow = r; break; }
        if (hoveredRow == null && source != null && source.GetSelfAndVisualAncestors().Any(a => a is Control dc && dc.Classes.Contains("detailarea"))) _vm.HoverDetailArea();
        else _vm.HoverRow(hoveredRow);
    }
    void ScheduleRehover()
    {
        if (_rehoverQueued) return;
        _rehoverQueued = true;
        Dispatcher.UIThread.Post(() => { _rehoverQueued = false; if (!_pointerInside || _vm.Mode != UiMode.ChannelList) return; if (this.InputHitTest(_lastPointer) is Visual hit) ApplyHover(hit); }, DispatcherPriority.Background);
    }
    void ShowCursor()
    {
        if (!_cursorHidden) return;
        Cursor = Cursor.Default;
        _cursorHidden = false;
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p == _lastPointer) return;   // Ereignisse ohne echte Bewegung ignorieren
        _lastPointer = p;

        _vm.NotifyMouseActivity();
        _pointerInside = true;
        ApplyHover(e.Source as Visual);

        // Maus bewegt sich Ã¼ber dem Langen EPG der Info: Infobar stehen lassen
        if (IsOverInfoEpg(e.Source)) _vm.KeepInfoBar();

        ShowCursor();
        if (_fullscreen)
        {
            _cursorTimer.Stop();
            _cursorTimer.Start();
        }
    }

    // Infobar bleibt, solange die Maus Ã¼ber ihrem EPG steht; beim Verlassen startet die Ausblend-Zeit,
    // beim erneuten Betreten wird sie angehalten/zurÃ¼ckgesetzt.
    void OnInfoEpgEntered(object? sender, PointerEventArgs e) => _vm.HoldInfoBar();
    void OnInfoEpgExited(object? sender, PointerEventArgs e) => _vm.ReleaseInfoBar();

    static bool IsOverInfoBar(object? source) =>
        source is Visual v
        && v.GetSelfAndVisualAncestors().Any(a => a is Control c && (c.Classes.Contains("infobar") || c.Classes.Contains("infoepg")));

    static bool IsOverInfoEpg(object? source) =>
        source is Visual v
        && v.GetSelfAndVisualAncestors().Any(a => a is Control c && c.Classes.Contains("infoepg"));

    void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ChannelListVisible) && _vm.ChannelListVisible) ScheduleRehover();
        if (_cursorHidden && OverlayActive) { ShowCursor(); if (_fullscreen) { _cursorTimer.Stop(); _cursorTimer.Start(); } }
        if (e.PropertyName == nameof(MainViewModel.InfoLongVisible) && !_vm.InfoLongVisible)
            _vm.ReleaseInfoBar();           // EPG-Panel verschwindet (z. B. keine Sendung): Timer darf nicht festhÃ¤ngen

        if (e.PropertyName == nameof(MainViewModel.DetailText) && _vm.DetailText != _lastDetailText)
        {
            _lastDetailText = _vm.DetailText;
            DetailScroll?.ScrollToHome();
        }
        else if (e.PropertyName == nameof(MainViewModel.EpgDetailText) && _vm.EpgDetailText != _lastEpgDetailText)
        {
            _lastEpgDetailText = _vm.EpgDetailText;
            EpgScroll?.ScrollToHome();
        }
        else if (e.PropertyName == nameof(MainViewModel.InfoLongText) && _vm.InfoLongText != _lastInfoText)
        {
            _lastInfoText = _vm.InfoLongText;
            InfoScroll?.ScrollToHome();
        }
    }

    void OnMenuBack(object? sender, RoutedEventArgs e) { e.Handled = true; _vm.MenuBack(); }
    void OnPrevBouquet(object? sender, RoutedEventArgs e) => _vm.ChangeBouquetBy(-1);
    void OnNextBouquet(object? sender, RoutedEventArgs e) => _vm.ChangeBouquetBy(+1);
    /// <summary>Klickbare Tastenanzeigen unten (Tag = Name der Taste): wirken wie ein Tastendruck.</summary>
    void OnEventNavButton(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        e.Handled = true;
        int page = Math.Max(1, _vm.EventPager.Visible.Count);
        int steps = tag switch
        {
            "EventUp" => -1,
            "EventDown" => 1,
            "EventPageUp" => -page,
            "EventPageDown" => page,
            _ => 0
        };
        if (steps != 0) _vm.ScrollList(steps, overEvents: true);
    }
    void OnKeyButton(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;

        if (tag == "pad") { _vm.OpenNumberPad(); return; }
        if (tag == "F11") { ToggleFullscreenRequested?.Invoke(); return; }
        if (Enum.TryParse<Key>(tag, out var key)) _vm.OnKey(key);
    }

    /// <summary>Ziffern, OK und Abbrechen im Zifferneingabe-Overlay.</summary>
    void OnPadButton(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;

        if (tag == "ok") _vm.NumberPadOk();
        else if (tag == "cancel") _vm.NumberPadCancel();
        else if (int.TryParse(tag, out var digit)) _vm.NumberPadDigit(digit);
    }

    /// <summary>Farbtasten-Buttons in der FuÃŸzeile der Kanalliste (Tag = 1â€¦4).</summary>
    void OnToggleFavMoveMode(object? sender, RoutedEventArgs e) { e.Handled = true; _vm.ToggleFavMoveMode(); }
    void OnToggleFavorite(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Control { DataContext: Row row })
            _vm.ToggleFavorite(row);
    }
    void OnColorKey(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var n))
            _vm.ColorKey(n);
    }

    void OnPrevEpgChannel(object? sender, RoutedEventArgs e) => _vm.ChangeEpgChannelBy(-1);
    void OnNextEpgChannel(object? sender, RoutedEventArgs e) => _vm.ChangeEpgChannelBy(+1);

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        _vm.NotifyMouseActivity();

        // Mausrad auÃŸerhalb aller Fenster (freie BildflÃ¤che): LautstÃ¤rke
        bool insidePanel = e.Source is Visual pv
            && pv.GetSelfAndVisualAncestors().Any(a => a is Control pc && pc.Classes.Contains("panel"));
        if (!insidePanel)
        {
            _vm.WheelVolume(e.Delta.Y);
            e.Handled = true;
            return;
        }

        // Mausrad Ã¼ber dem Langen EPG scrollt dessen Text (macht das ScrollViewer selbst)
        if (e.Source is Visual longSource
            && longSource.GetSelfAndVisualAncestors().Any(a => a is Control lc && lc.Classes.Contains("longepg")))
        {
            if (IsOverInfoEpg(e.Source)) _vm.KeepInfoBar();   // Scrollen hÃ¤lt die Infobar offen
            return;
        }

        // Mausrad im EPG-Fenster rechts der Kanalliste (Sendungen, auch leerer Bereich/Titel; nur der Text des Langen EPG
        // scrollt selbst) wÃ¤hlt die Sendung, sonst den Sender
        bool overEvents = e.Source is Visual v
            && v.GetSelfAndVisualAncestors().Any(a => a is Control c && (c.Classes.Contains("eventspane") || c.Classes.Contains("detailarea")));
        _vm.Wheel(e.Delta.Y, overEvents);
        e.Handled = true;
    }

    /// <summary>Mittlere Maustaste bzw. Scrollrad-Klick: MenÃ¼ (nur im TV-Bild, siehe ViewModel.ToggleMenu).</summary>
    void OnMiddlePressed(object? sender, PointerPressedEventArgs e)
    { if (_vm.ModalDialogOpen) { e.Handled = true; return; }
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.MiddleButtonPressed) return;
        if (_vm.Mode != UiMode.Tv) { e.Handled = true; return; }

        _clickTimer.Stop();
        _vm.ToggleMenu();
        e.Handled = true;
    }

    /// <summary>Rechtsklick im TV-Bild: Info (bei sichtbarer Infobar: EPG), kurz verzÃ¶gert; rechter Doppelklick: letzter Sender.</summary>
    public void RightClick()
    {
        var now = DateTime.UtcNow;
        bool isDouble = now - _lastRightPress < _rightTimer.Interval;
        _lastRightPress = isDouble ? DateTime.MinValue : now;

        if (_vm.Mode != UiMode.Tv) return;

        _rightTimer.Stop();
        if (isDouble)
            _vm.ToggleLastChannel();      // rechter Doppelklick: zwischen den beiden letzten Sendern umschalten
        else
            _rightTimer.Start();          // Einzelklick erst nach Ablauf der Doppelklick-Zeit auswerten
    }

    /// <summary>
    /// Linksklick auf freie FlÃ¤che (vom Overlay und vom Hauptfenster aufgerufen):
    /// Doppelklick = Vollbild, Einzelklick im TV-Bild = Kanalliste (kurz verzÃ¶gert).
    /// </summary>
    public void BackgroundLeftClick(int clickCount)
    {
        if (clickCount >= 2)
        {
            _clickTimer.Stop();
            ToggleFullscreenRequested?.Invoke();
            return;
        }
        if (_vm.Mode == UiMode.Tv)
        {
            _clickTimer.Stop();
            _clickTimer.Start();
        }
    }

    /// <summary>Linksklick auf eine Listenzeile (Border mit Klasse "row" und Row als DataContext).</summary>
    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    { if (_vm.ModalDialogOpen) { e.Handled = true; return; }
        if (_vm.ModalDialogOpen) return;
        _vm.NotifyMouseActivity();
        var props = e.GetCurrentPoint(this).Properties;

        // Rechtsklick im TV-Bild: Infobar, rechter Doppelklick: EPG
        if (props.IsRightButtonPressed)
        {
            // Rechtsklick auf einen Sender der Kanalliste: dessen EPG-Liste
            if (e.Source is Visual rs)
                foreach (var v in rs.GetSelfAndVisualAncestors())
                    if (v is Border rb && rb.Classes.Contains("row") && rb.DataContext is Row rrow && _vm.RightClickRow(rrow))
                    {
                        e.Handled = true;
                        return;
                    }

            // Rechtsklick auf die Infobar oder ihren Langen EPG: Infobar schlieÃŸen
            if (_vm.Mode == UiMode.Tv && _vm.InfoBarVisible && IsOverInfoBar(e.Source))
            {
                _vm.CloseInfoBar();
                e.Handled = true;
                return;
            }

            RightClick();
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed) return;
        if (e.Source is not Visual source) return;

        // Klick auf den Kopf der Kanalliste (nicht auf seine Buttons): Bouquetliste ein-/ausblenden
        if (_vm.Mode == UiMode.ChannelList && !_vm.FavMoveMode && source.GetSelfAndVisualAncestors().Any(a => a is Control hc && hc.Classes.Contains("listheader")))
        {
            if (e.ClickCount < 2) _vm.ToggleBouquetPicker();
            e.Handled = true;
            return;
        }

        bool insidePanel = false;
        foreach (var visual in source.GetSelfAndVisualAncestors())
        {
            // Uhr oben rechts: Klick schaltet die Anzeige ein/aus
            if (visual is Border clock && clock.Classes.Contains("clock"))
            {
                if (e.ClickCount < 2) _vm.ToggleClock();
                e.Handled = true;
                return;
            }

            if (visual is Button) return;   // Pfeil-Buttons im Titel

            if (visual is Border p && p.Classes.Contains("panel")) insidePanel = true;

            if (visual is Border b && b.Classes.Contains("row") && b.DataContext is Row row)
            {
                if (e.ClickCount < 2) _vm.ClickRow(row);
                e.Handled = true;
                return;
            }
        }

        // Klick auf ein Fenster, aber nicht auf eine Zeile: nichts tun
        if (insidePanel)
        {
            e.Handled = true;
            return;
        }

        // Klick neben das Ziffern-Overlay: abbrechen
        if (_vm.NumberPadVisible)
        {
            _vm.NumberPadCancel();
            e.Handled = true;
            return;
        }

        // Klick neben die offene Liste / das MenÃ¼: schlieÃŸen
        if (_vm.Mode != UiMode.Tv)
        {
            _vm.CloseCurrentView();
            e.Handled = true;
            return;
        }

        // freie FlÃ¤che: Doppelklick = Vollbild, Einzelklick im TV-Bild = Kanalliste (verzÃ¶gert)
        BackgroundLeftClick(e.ClickCount);
        e.Handled = true;
    }
}
