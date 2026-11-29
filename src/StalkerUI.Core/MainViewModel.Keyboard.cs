using Avalonia.Input;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    public bool OnKey(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (EpgModalVisible) return true;
#if DEBUG
        if (key == Key.F9 && _services.TryGetValue(AllRef, out var allCh) && allCh.Count > 0)
        {
            var sample = allCh.FirstOrDefault(c => c.Events.Count > 0);
            if (sample != null) sample.Events.RemoveAll(e => e.Start >= DateTime.Now);
            _lastAutoEpgCheck = DateTime.MinValue;
            _lastFullEpgRefresh = DateTime.MinValue;
            Notify("Test: Später-EPG abgelaufen → lade im Hintergrund …");
            StartBackgroundEpgPreload(forceRefresh: true);
            return true;
        }
#endif
        bool ctrl = modifiers.HasFlag(KeyModifiers.Control);
        switch (Mode)
        {
            case UiMode.Tv: return KeyTv(key);
            case UiMode.ChannelList: ResetChannelListTimer(); return KeyList(key, ctrl);
            case UiMode.Epg: return KeyEpg(key);
            case UiMode.Menu: return KeyMenu(key);
            default: return true;
        }
    }

    bool KeyTv(Key k)
    {
        if (k is >= Key.D0 and <= Key.D9) { OnTvDigit(k - Key.D0); return true; }
        if (k is >= Key.NumPad0 and <= Key.NumPad9) { OnTvDigit(k - Key.NumPad0); return true; }
        if (NumberPadVisible)
        {
            if (k == Key.Enter) { NumberPadOk(); return true; }
            if (k == Key.Back) { BackspaceDigit(); return true; }
            if (k == Key.Escape) { NumberPadCancel(); return true; }
        }
        switch (k)
        {
            case Key.Up: case Key.PageUp: _ = ZapAsync(+1); return true;
            case Key.Down: case Key.PageDown: _ = ZapAsync(-1); return true;
            case Key.Left: case Key.VolumeDown: ChangeVolume(-5); return true;
            case Key.Right: case Key.VolumeUp: ChangeVolume(+5); return true;
            case Key.Space: case Key.VolumeMute: IsMuted = !IsMuted; return true;
            case Key.Enter: OpenChannelListSmart(); return true;
            case Key.I: case Key.Tab: ShowInfoBar(); return true;
            case Key.E: case Key.G: OpenCurrentEpg(); return true;
            case Key.Back: case Key.OemMinus: case Key.Subtract: ToggleLastChannel(); return true;
            case Key.M: case Key.Apps: case Key.F1: OpenMainMenu(); return true;
            case Key.Escape: if (InfoBarVisible) { CloseInfoBar(); return true; } return false;
            default: return true;
        }
    }

    bool KeyList(Key k, bool ctrl)
    {
        if (!ctrl)
        {
            if (k == Key.Back && _channelFilter.Length > 0) { ChannelFilter = _channelFilter[..^1]; return true; }
            if (k == Key.M && _channelFilter.Length == 0) { OpenMainMenu(); return true; }
            if (k >= Key.A && k <= Key.Z) { ChannelFilter += (char)('a' + (k - Key.A)); return true; }
            if (_channelFilter.Length > 0 && ((k >= Key.D0 && k <= Key.D9) || (k >= Key.NumPad0 && k <= Key.NumPad9) || k == Key.Space))
            {
                ChannelFilter += k == Key.Space ? ' ' : k <= Key.D9 ? (char)('0' + (k - Key.D0)) : (char)('0' + (k - Key.NumPad0));
                return true;
            }
            if (k == Key.Escape && _channelFilter.Length > 0) { ChannelFilter = ""; return true; }
        }
        if (k is >= Key.D0 and <= Key.D9) { NumberPadDigit(k - Key.D0); return true; }
        if (k is >= Key.NumPad0 and <= Key.NumPad9) { NumberPadDigit(k - Key.NumPad0); return true; }
        bool inFav = _bouquets.Count > 0 && _bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref == FavRef;
        if (_favMoveMode)
        {
            int pg = Math.Max(1, ChannelPager.Visible.Count);
            switch (k)
            {
                case Key.Up: if (_favGrabbed) MoveFavoriteStep(-1); else ChannelPager.Move(-1); return true;
                case Key.Down: if (_favGrabbed) MoveFavoriteStep(+1); else ChannelPager.Move(+1); return true;
                case Key.PageUp: if (_favGrabbed) MoveFavoriteStep(-pg); else ChannelPager.MovePage(-1); return true;
                case Key.PageDown: if (_favGrabbed) MoveFavoriteStep(+pg); else ChannelPager.MovePage(+1); return true;
                case Key.Enter: ToggleFavGrab(); return true;
                default: return true;
            }
        }
        switch (k)
        {
            case Key.Escape: Mode = UiMode.Tv; return true;
            case Key.Up: if (ctrl && inFav) MoveFavorite(-1); else ChannelPager.Move(-1); return true;
            case Key.Down: if (ctrl && inFav) MoveFavorite(+1); else ChannelPager.Move(+1); return true;
            case Key.PageUp: ChannelPager.MovePage(-1); return true;
            case Key.PageDown: ChannelPager.MovePage(+1); return true;
            case Key.Left: ChangeBouquetBy(-1); return true;
            case Key.Right: ChangeBouquetBy(+1); return true;
            case Key.Enter: if (ChannelPager.Selected is { } row) ClickRow(row); return true;
            case Key.F: case Key.F2: if (ChannelPager.Selected is { } frow) ToggleFavorite(frow); return true;
            case Key.E: case Key.G: if (ChannelPager.Selected is { } erow) RightClickRow(erow); return true;
            case Key.M: case Key.Apps: case Key.F1: OpenMainMenu(); return true;
            default: return true;
        }
    }

    bool KeyEpg(Key k)
    {
        switch (k)
        {
            case Key.Escape: case Key.E: case Key.G: Mode = UiMode.Tv; return true;
            case Key.Up: EpgPager.Move(-1); return true;
            case Key.Down: EpgPager.Move(+1); return true;
            case Key.PageUp: EpgPager.MovePage(-1); return true;
            case Key.PageDown: EpgPager.MovePage(+1); return true;
            case Key.Left: ChangeEpgChannelBy(-1); return true;
            case Key.Right: ChangeEpgChannelBy(+1); return true;
            case Key.Enter: if (EpgPager.Selected is { } row) ClickRow(row); return true;
            default: return true;
        }
    }

    bool KeyMenu(Key k)
    {
        switch (k)
        {
            case Key.Escape: MenuBack(); return true;
            case Key.M: case Key.Apps: case Key.F1: CloseMenu(); return true;
            case Key.Up: MenuPager.Move(-1); return true;
            case Key.Down: MenuPager.Move(+1); return true;
            case Key.Left: if (MenuPager.Selected is { Tag: int } lrow) ClickRow(lrow); return true;
            case Key.Right: case Key.Enter: if (MenuPager.Selected is { } row) ClickRow(row); return true;
            default: return true;
        }
    }
}