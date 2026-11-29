namespace StalkerUI;

public sealed partial class MainViewModel
{
    void ShowInfoBar()
    {
        if (Mode != UiMode.Tv) return;
        InfoBarVisible = true;
        _infoTimer.Stop();
        _infoTimer.Interval = TimeSpan.FromSeconds(_infoDurations[_settingSlots[0]]);
        if (!_infoHeld) _infoTimer.Start();     // Maus über dem EPG der Infobar: bleibt stehen
    }

    /// <summary>Infobar (samt EPG) sofort schließen, z. B. per Rechtsklick darauf.</summary>
    public void CloseInfoBar()
    {
        _infoTimer.Stop();
        InfoBarVisible = false;
    }

    bool _infoHeld;

    /// <summary>Maus betritt den EPG der Infobar: Infobar bleibt sichtbar, der Timer ruht (bzw. wird zurückgesetzt).</summary>
    public void HoldInfoBar()
    {
        if (!InfoBarVisible) return;
        _infoHeld = true;
        _infoTimer.Stop();
    }

    /// <summary>Maus verlässt den EPG der Infobar: die Ausblend-Zeit der Infobar läuft jetzt los.</summary>
    public void ReleaseInfoBar()
    {
        // Nur neu starten, wenn die Infobar wirklich gehalten wurde. Der Aufruf kommt auch bei jedem „InfoLongVisible“-Änderungsereignis
        // (OnTick löst es jede Sekunde aus, auch ohne Wertänderung): ohne diese Prüfung würde die Ausblend-Zeit bei Sendern ohne EPG
        // jede Sekunde neu starten und die Infobar nie verschwinden.
        bool wasHeld = _infoHeld;
        _infoHeld = false;
        if (wasHeld && InfoBarVisible) ShowInfoBar();
    }

    void Notify(string text)
    {
        MessageText = text;
        MessageVisible = true;
        _msgTimer.Stop();
        _msgTimer.Start();
    }

    /// <summary>Wird aufgerufen, wenn das Video-Control nicht angelegt werden konnte.</summary>
    public void DisableVideo(string reason)
    {
        _videoError = reason;
        _video?.Dispose();
        _video = null;
        Raise(nameof(MediaPlayer));
        Raise(nameof(BackdropHint));
        Notify(Loc.T("msg_video_unavailable", reason));
    }

    void UpdateBrushes()
    {
        byte a = PanelAlphas[_settingSlots[2]];
        byte h = (byte)Math.Min(255, a + 0x18);
        _panelBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(a, 0x16, 0x20, 0x36));
        _headerBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(h, 0x0E, 0x16, 0x26));
        Raise(nameof(PanelBrush));
        Raise(nameof(HeaderBrush));
    }
}
