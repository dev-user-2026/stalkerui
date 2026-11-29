namespace StalkerUI;

public sealed partial class MainViewModel
{
    const string FavRef = "__favorites__";

    static string FavKey(Channel c) =>
        ChannelKey.CleanKey(string.IsNullOrEmpty(c.RawName) ? c.Name : c.RawName);

    bool IsFavorite(Channel c) =>
        _settings.Favorites.Contains(FavKey(c));

    List<Channel> BuildFavoriteChannels()
    {
        if (_settings.Favorites.Count == 0) return new List<Channel>();
        var all = _services.TryGetValue(AllRef, out var a) ? a
            : _services.Where(kv => kv.Key != FavRef && kv.Key != AllRef).SelectMany(kv => kv.Value).ToList();

        var result = new List<Channel>();
        foreach (var favKey in _settings.Favorites)
        {
            var matches = all.Where(c => FavKey(c) == favKey).ToList();
            if (matches.Count == 0) continue;
            var ordered = OrderVariants(matches);
            var primary = ordered.First();
            primary.Variants = ordered;
            result.Add(primary);
        }
        return result;
    }

    void SyncFavoritesBouquet()
    {
        var currentRef = (_bouquets.Count > 0 && _bouquet >= 0 && _bouquet < _bouquets.Count)
            ? _bouquets[_bouquet].Ref : null;

        var favChannels = BuildFavoriteChannels();
        int existingIdx = _bouquets.FindIndex(b => b.Ref == FavRef);

        if (favChannels.Count > 0)
        {
            _services[FavRef] = favChannels;
            if (existingIdx >= 0) _bouquets[existingIdx] = new Bouquet(FavRef, Loc.T("fav_bouquet"));
            if (existingIdx < 0)
            {
                _bouquets.Insert(0, new Bouquet(FavRef, Loc.T("fav_bouquet")));
                if (currentRef != null)
                    _bouquet = Math.Max(0, _bouquets.FindIndex(b => b.Ref == currentRef));
            }
            else if (existingIdx > 0)
            {
                var b = _bouquets[existingIdx];
                _bouquets.RemoveAt(existingIdx);
                _bouquets.Insert(0, b);
                if (currentRef != null)
                    _bouquet = Math.Max(0, _bouquets.FindIndex(x => x.Ref == currentRef));
            }
        }
        else
        {
            _services.Remove(FavRef);
            if (existingIdx >= 0)
            {
                _bouquets.RemoveAt(existingIdx);
                if (_bouquet >= _bouquets.Count) _bouquet = Math.Max(0, _bouquets.Count - 1);
            }
        }
        RaiseFavMoveProps();
    }

    bool _favMoveMode, _favGrabbed;
    public bool IsFavoritesBouquet => Mode == UiMode.ChannelList && !AllMode && !_pickerActive && _bouquets.Count > 0 && _bouquet >= 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref == FavRef;
    public bool FavMoveMode { get => _favMoveMode; private set { if (Set(ref _favMoveMode, value)) { if (!value) FavGrabbed = false; RaiseFavMoveProps(); } } }
    public bool FavGrabbed { get => _favGrabbed; private set { if (Set(ref _favGrabbed, value)) RaiseFavMoveProps(); } }
    public bool CanToggleFavMove => IsFavoritesBouquet && !_favGrabbed;
    public bool NormalListActionsEnabled => !_favMoveMode;
    void RaiseFavMoveProps() { foreach (var p in new[] { nameof(IsFavoritesBouquet), nameof(FavMoveMode), nameof(FavGrabbed), nameof(CanToggleFavMove), nameof(NormalListActionsEnabled), nameof(BouquetName) }) Raise(p); }

    public void ToggleFavMoveMode()
    {
        if (!IsFavoritesBouquet || _favGrabbed) return;
        FavMoveMode = !FavMoveMode;
        foreach (var r in ChannelPager.AllRows) r.IsGrabbed = false;
        ResetChannelListTimer();
    }

    public void ToggleFavGrab()
    {
        if (!_favMoveMode || ChannelPager.Selected is not { } row) return;
        if (!_favGrabbed) { FavGrabbed = true; row.IsGrabbed = true; }
        else { FavGrabbed = false; row.IsGrabbed = false; _settings.Save(); SyncFavoritesBouquet(); }
    }

    public void MoveFavoriteStep(int delta)
    {
        if (!IsFavoritesBouquet || delta == 0) return;
        int count = _settings.Favorites.Count;
        int idx = ChannelPager.Index;
        if (idx < 0 || idx >= count) return;
        int target = Math.Clamp(idx + delta, 0, count - 1);
        if (target == idx) return;
        var item = _settings.Favorites[idx];
        _settings.Favorites.RemoveAt(idx);
        _settings.Favorites.Insert(target, item);
        var rows = ChannelPager.AllRows.ToList();
        var r = rows[idx]; rows.RemoveAt(idx); rows.Insert(target, r);
        for (int i = 0; i < rows.Count; i++) rows[i].Left = (i + 1).ToString();
        ChannelPager.Load(rows, target, ChannelPager.Top);
    }

    public void MoveFavorite(int delta) { MoveFavoriteStep(delta); _settings.Save(); SyncFavoritesBouquet(); }

    public void ToggleFavorite(Row row)
    {
        if (row.Tag is not Channel c) return;
        var key = FavKey(c);

        if (_settings.Favorites.Contains(key))
        {
            _settings.Favorites.RemoveAll(x => x == key);
            row.IsFavorite = false;
        }
        else
        {
            _settings.Favorites.Add(key);
            row.IsFavorite = true;
        }
        _settings.Save();

        // Alle sichtbaren Zeilen desselben Senders synchron halten
        foreach (var r in ChannelPager.AllRows)
            if (r.Tag is Channel rc && FavKey(rc) == key)
                r.IsFavorite = row.IsFavorite;

        bool wasInFavBouquet = _bouquets.Count > 0 && _bouquet < _bouquets.Count && _bouquets[_bouquet].Ref == FavRef;
        SyncFavoritesBouquet();

        if (Mode == UiMode.ChannelList && wasInFavBouquet)
            _ = ReloadListAsync(Current, ChannelPager.Index, refreshEpg: false);
    }
}