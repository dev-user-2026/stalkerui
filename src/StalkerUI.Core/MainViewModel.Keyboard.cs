using Avalonia.Input;
namespace StalkerUI;
public sealed partial class MainViewModel
{
    public bool OnKey(Key key, KeyModifiers modifiers = KeyModifiers.None, PhysicalKey physicalKey = PhysicalKey.None)
    {
        if (EpgModalVisible) return true;
        key = RemoteKeyMapper.Resolve(key, physicalKey);
        switch (Mode)
        {
            case UiMode.Tv: KeyTv(key); return true;
            case UiMode.ChannelList: ResetChannelListTimer(); KeyList(key, modifiers.HasFlag(KeyModifiers.Control)); return true;
            case UiMode.Menu: KeyMenu(key); return true;
            case UiMode.Epg: KeyEpg(key); return true;
            default: return true;
        }
    }
    static bool TryDigit(Key k, out int d) { if (k >= Key.D0 && k <= Key.D9) { d = k - Key.D0; return true; } if (k >= Key.NumPad0 && k <= Key.NumPad9) { d = k - Key.NumPad0; return true; } d = 0; return false; }
    void KeyTv(Key k)
    {
        if (_api == null && _bouquets.Count == 0 && k is not (Key.M or Key.Tab or Key.Escape)) { Notify(Loc.T("msg_not_connected_menu")); return; }
        if (TryDigit(k, out var d)) { if (d == 0 && NumberBuffer.Length == 0 && !NumberPadVisible) { ToggleLastChannel(); return; } AddDigit(d); _numTimer.Stop(); _numTimer.Start(); return; }
        switch (k)
        {
            case Key.Up: _ = ZapAsync(+1); break;
            case Key.Down: _ = ZapAsync(-1); break;
            case Key.Right: case Key.Add: case Key.OemPlus: ChangeVolume(+2); break;
            case Key.Left: case Key.Subtract: case Key.OemMinus: ChangeVolume(-2); break;
            case Key.Space: _ = MuteAsync(); break;
            case Key.Enter: if (NumberPadVisible) { _numTimer.Stop(); CommitNumber(); } else OpenChannelListSmart(); break;
            case Key.M: case Key.Tab: OpenMainMenu(); break;
            case Key.E: if (Current != null) OpenEpg(Current, UiMode.Tv); break;
            case Key.I: ToggleInfoBar(); break;
            case Key.Back: if (NumberPadVisible) BackspaceDigit(); else ToggleLastChannel(); break;
            case Key.Escape: if (NumberPadVisible) NumberPadCancel(); else if (InfoBarVisible) CloseInfoBar(); else ExitRequested?.Invoke(); break;
        }
    }
    void KeyList(Key k, bool ctrl)
    {
        ClearHover();
        if (_pickerActive) { KeyPicker(k); return; }
        if (!ctrl && !_favMoveMode)
        {
            if (k == Key.Back && _channelFilter.Length > 0) { ChannelFilter = _channelFilter[..^1]; return; }
            if (k == Key.M && _channelFilter.Length == 0) { Mode = UiMode.Tv; return; }
            if (k >= Key.A && k <= Key.Z) { ChannelFilter += (char)('a' + (k - Key.A)); return; }
            if (_channelFilter.Length > 0 && ((k >= Key.D0 && k <= Key.D9) || (k >= Key.NumPad0 && k <= Key.NumPad9) || k == Key.Space)) { ChannelFilter += k == Key.Space ? ' ' : k <= Key.D9 ? (char)('0' + (k - Key.D0)) : (char)('0' + (k - Key.NumPad0)); return; }
            if (k == Key.Escape && _channelFilter.Length > 0) { ChannelFilter = ""; return; }
        }
        if (_favMoveMode)
        {
            int pg = Math.Max(1, ChannelPager.Visible.Count);
            switch (k)
            {
                case Key.Up: if (_favGrabbed) MoveFavoriteStep(-1); else ChannelPager.Move(-1); return;
                case Key.Down: if (_favGrabbed) MoveFavoriteStep(+1); else ChannelPager.Move(+1); return;
                case Key.PageUp: if (_favGrabbed) MoveFavoriteStep(-pg); else ChannelPager.MovePage(-1); return;
                case Key.PageDown: if (_favGrabbed) MoveFavoriteStep(+pg); else ChannelPager.MovePage(+1); return;
                case Key.Enter: ToggleFavGrab(); return;
                case Key.Escape: case Key.Back: if (_favGrabbed) ToggleFavGrab(); else ToggleFavMoveMode(); return;
                default: return;
            }
        }
        switch (k)
        {
            case Key.Up: if (ctrl && IsFavoritesBouquet) MoveFavorite(-1); else ChannelPager.Move(-1); break;
            case Key.Down: if (ctrl && IsFavoritesBouquet) MoveFavorite(+1); else ChannelPager.Move(1); break;
            case Key.PageUp: ChannelPager.MovePage(-1); break;
            case Key.PageDown: ChannelPager.MovePage(1); break;
            case Key.Left: _ = ChangeBouquetAsync(-1); break;
            case Key.Right: _ = ChangeBouquetAsync(1); break;
            case Key.F: if (ChannelPager.Selected is { } frow) ToggleFavorite(frow); break;
            case Key.F1: ColorKey(1); break;
            case Key.F2: ColorKey(2); break;
            case Key.F3: ColorKey(3); break;
            case Key.F4: case Key.E: ColorKey(4); break;
            case Key.Enter: ActivateChannelSelection(); break;
            case Key.Escape: case Key.Back: case Key.M: Mode = UiMode.Tv; break;
        }
    }
    void KeyMenu(Key k)
    {
        switch (k)
        {
            case Key.Up: MenuPager.Move(-1); break;
            case Key.Down: MenuPager.Move(1); break;
            case Key.PageUp: MenuPager.MovePage(-1); break;
            case Key.PageDown: MenuPager.MovePage(1); break;
            case Key.Right: case Key.Enter: if (MenuPager.Selected is { } row) ClickRow(row); break;
            case Key.Left: if (MenuPager.Selected is { LeftAction: { } la }) la(); else MenuBack(); break;
            case Key.Escape: case Key.Back: MenuBack(); break;
            case Key.M: CloseMenu(); break;
        }
    }
    void KeyEpg(Key k)
    {
        ClearHover();
        switch (k)
        {
            case Key.Up: EpgPager.Move(-1); break;
            case Key.Down: EpgPager.Move(1); break;
            case Key.PageUp: EpgPager.MovePage(-1); break;
            case Key.PageDown: EpgPager.MovePage(1); break;
            case Key.Left: ChangeEpgChannelBy(-1); break;
            case Key.Right: ChangeEpgChannelBy(+1); break;
            case Key.Escape: case Key.Back: case Key.E: Mode = _epgReturn; break;
        }
    }
}