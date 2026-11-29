namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── Zifferneingabe (Overlay mit klickbaren Ziffern, OK und Abbrechen) ─────────────

    bool _numberPadVisible;

    public bool NumberPadVisible
    {
        get => _numberPadVisible;
        private set => Set(ref _numberPadVisible, value);
    }

    void AddDigit(int d)
    {
        NumberPadVisible = true;
        NumberBuffer = (NumberBuffer.Length >= 4 ? "" : NumberBuffer) + d;
    }

    /// <summary>Öffnet das Ziffern-Overlay per Maus (Hinweisleiste "0–9").</summary>
    public void OpenNumberPad()
    {
        if (Mode != UiMode.Tv || _api == null) return;
        InfoBarVisible = false;
        _numTimer.Stop();
        NumberBuffer = "";
        NumberPadVisible = true;
    }

    public void OnTvDigit(int d)
    {
        if (d == 0 && NumberBuffer.Length == 0)
        {
            ToggleLastChannel();
            return;
        }
        InfoBarVisible = false;
        AddDigit(d);
        _numTimer.Stop();
        _numTimer.Start();
    }

    public void BackspaceDigit()
    {
        if (NumberBuffer.Length <= 1) { NumberPadCancel(); return; }
        NumberBuffer = NumberBuffer[..^1];
        _numTimer.Stop();
        _numTimer.Start();
    }

    public void NumberPadDigit(int d)
    {
        _numTimer.Stop();              // mit der Maus bedient: nicht automatisch übernehmen
        AddDigit(d);
    }

    public void NumberPadOk()
    {
        _numTimer.Stop();
        CommitNumber();
    }

    public void NumberPadCancel()
    {
        _numTimer.Stop();
        NumberBuffer = "";
        NumberPadVisible = false;
    }

    void CommitNumber()
    {
        var text = NumberBuffer;
        NumberBuffer = "";
        NumberPadVisible = false;
        if (!int.TryParse(text, out var n)) return;

        // Nummern sind bouquet-übergreifend eindeutig -> passendes Bouquet suchen
        for (int i = 0; i < _bouquets.Count; i++)
        {
            if (!_services.TryGetValue(_bouquets[i].Ref, out var list)) continue;
            var c = list.FirstOrDefault(x => x.Number == n);
            if (c == null) continue;

            if (i != _bouquet)
            {
                _bouquet = i;
                _settings.LastBouquet = _bouquets[i].Ref;
                _settings.Save();
                Raise(nameof(BouquetName)); Raise(nameof(SortText));
            }
            SetChannel(c);
            return;
        }
        Notify(Loc.T("msg_no_channel", n));
    }
}
