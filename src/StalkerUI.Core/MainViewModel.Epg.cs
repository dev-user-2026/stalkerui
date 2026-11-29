using System.Globalization;

namespace StalkerUI;

public sealed partial class MainViewModel
{
    // ───────────── EPG ─────────────

    void OpenEpg(Channel c, UiMode returnTo)
    {
        _epgChannel = c;
        _epgReturn = returnTo;
        InfoBarVisible = false;
        BuildEpgRows(c);
        Raise(nameof(EpgChannelName));
        Mode = UiMode.Epg;
        _ = LoadEpgAsync(c);
    }

    void BuildEpgRows(Channel c)
    {
        var now = DateTime.Now;
        var rows = c.Events.Where(e => e.End > now.AddHours(-1)).Select(e => new Row
        {
            Left = e.Start.ToString("ddd HH:mm", Loc.Culture),
            Title = e.Title,
            Right = $"{(int)e.Duration.TotalMinutes} min",
            Progress = e.ProgressAt(now),
            ShowProgress = e.Start <= now && now < e.End,
            Tag = e,
        }).ToList();

        if (rows.Count == 0)
            rows.Add(new Row { Title = c.EpgLoadedAt == default ? Loc.T("epg_loading") : Loc.T("epg_none") });

        int idx = rows.FindIndex(r => r.ShowProgress);
        EpgPager.Load(rows, Math.Max(0, idx));
    }
}
