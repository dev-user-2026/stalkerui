using System.Text.RegularExpressions;

namespace StalkerUI;

/// <summary><see cref="Placeholder"/>: erfundener Ganztageseintrag („Name (24/7)“) für Dauerprogramm-Sender ohne EPG, kein echtes Programm.</summary>
public sealed record EpgEvent(DateTime Start, TimeSpan Duration, string Title, string Description, bool Placeholder = false)
{
    public DateTime End => Start + Duration;
    public double ProgressAt(DateTime t) => Math.Clamp((t - Start) / Duration, 0, 1) * 100;
}

/// <summary>Bouquet = Genre (Gruppe) der Playlist. <see cref="Ref"/> ist der Gruppenname (group-title).</summary>
public sealed record Bouquet(string Ref, string Name);

/// <summary>EPG-Daten eines Portal-Kanals; Einträge mit gleicher Portal-ID teilen sich dasselbe Objekt (derselbe Sender in mehreren Bouquets).</summary>
public sealed class EpgData
{
    public List<EpgEvent> Events { get; } = new();
    public bool Loaded { get; set; }
    /// <summary>Die Sendungen stammen (ganz) aus einer öffentlichen XMLTV-Quelle statt vom Portal.</summary>
    public bool FromXmltv { get; set; }
    public DateTime LoadedAt { get; set; }
}

public sealed class Channel
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string RawName { get; init; } = "";
    public string CleanName => ChannelKey.CleanTitle(Name);
    public List<Channel> Variants { get; set; } = new();
    /// <summary>Schlüssel aus der Playlist-URL (letzter Pfadteil, z. B. „hdmax_135924“).</summary>
    public string Ref { get; init; } = "";
    public string BouquetRef { get; init; } = "";   // Bouquet (Playlist-Gruppe), aus dem dieser Eintrag stammt
    /// <summary>URL aus der Playlist (z. B. http://127.0.0.1/hdmax_135924); dient als Vorlage für das cmd des Portals.</summary>
    public string Url { get; init; } = "";
    /// <summary>tvg-id aus der Playlist (Zuordnung zu XMLTV-Kanälen); leer, wenn die Playlist keine enthält.</summary>
    public string TvgId { get; init; } = "";
    /// <summary>ID des zugeordneten Portal-Kanals (für das EPG); leer = keinem Portal-Kanal zugeordnet.</summary>
    public string PortalId { get; set; } = "";
    /// <summary>cmd des zugeordneten Portal-Kanals (für create_link); leer = nicht zugeordnet.</summary>
    public string Cmd { get; set; } = "";

    string? _epgKey;
    /// <summary>Schlüssel für öffentliche EPG-Quellen: tvg-id, sonst „n:“ + Name ohne Länderpräfix und Qualitätszusatz (HD/FHD/4K …).</summary>
    public string EpgKey => _epgKey ??= (TvgId.Length > 0 && !TvgId.StartsWith("mdr", StringComparison.OrdinalIgnoreCase) && !TvgId.StartsWith("ndr", StringComparison.OrdinalIgnoreCase) && !TvgId.StartsWith("wdr", StringComparison.OrdinalIgnoreCase) && !TvgId.StartsWith("swr", StringComparison.OrdinalIgnoreCase) && !TvgId.StartsWith("rbb", StringComparison.OrdinalIgnoreCase) && !TvgId.StartsWith("br", StringComparison.OrdinalIgnoreCase)) ? TvgId.ToLowerInvariant() : "n:" + ChannelKey.EpgName(Name);

    public EpgData Epg { get; set; } = new();
    public List<EpgEvent> Events => Epg.Events;
    public bool EpgLoaded { get => Epg.Loaded; set => Epg.Loaded = value; }
    public DateTime EpgLoadedAt { get => Epg.LoadedAt; set => Epg.LoadedAt = value; }

    public EpgEvent? Now(DateTime t) => Events.FirstOrDefault(e => e.Start <= t && t < e.End);

    public EpgEvent? Next(DateTime t)
    {
        var after = Now(t)?.End ?? t;
        return Events.FirstOrDefault(e => e.Start >= after);
    }

    static readonly Regex QualityHigh = new(@"\b(4K|UHD|QHD|2160P?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex QualityFhd = new(@"\b(FHD|1080P?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex QualityHd = new(@"\b(HD|HEVC|720P?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Qualitätskennzeichen aus dem Namen („4K“, „FHD“, „HD“); leer, wenn keines erkennbar ist.</summary>
    public string Quality => QualityHigh.IsMatch(Name) ? "4K" : QualityFhd.IsMatch(Name) ? "FHD" : QualityHd.IsMatch(Name) ? "HD" : "";
}

/// <summary>Schlüssel zum Wiedererkennen von Sendern.</summary>
public static class ChannelKey
{
    /// <summary>Vergleichbare Form eines Playlist-Schlüssels (Groß/Klein, Leerraum).</summary>
    public static string Of(string s) => s.Trim().ToLowerInvariant();

    static readonly Regex CountryPrefix = new(@"^\s*(?:\|[^|]+\|\s*|[A-Za-z]{2,4}\s*[:|]\s+)+", RegexOptions.CultureInvariant);
    static readonly Regex Separator = new(@"-{3,}|={3,}|\*{3,}|#{3,}", RegexOptions.CultureInvariant);

    static readonly Regex LeadingTags = new(
        @"^\s*(?:\|[^|]+\|\s*|\[[^\]]+\]\s*|(?:DE|AT|CH|AUT|SUI|UK|US|TR|NL|FR|IT|ES|PL|RU|EX-YU|YU|AL|GR|AR|INT|VIP|AMZ|AMAZON|MAGENTA|ADULT|ADULTS|XXX|WOW|RTL\+|JOYN|WAIPU|ZATTOO|PRIME|4K|FHD|HD|UHD|RAW)\b[\s:|-]*)+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex TrailingTags = new(
        @"(?:\s*(?:\[[^\]]+\]|\([^)]+\)|\b(?:VIP|HD|FHD|UHD|SD|4K|QHD|RAW|HEVC|H\.?26[45]|GER|GERMAN|DE|AT|CH|AUT|SUI|BAR|EVENT|FEED|LQ|HQ|50FPS|60FPS|1080P?|720P?|2160P?|BACKUP|ALT)\b))+\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string CleanKey(string name)
    {
        var t = Regex.Replace(CleanTitle(name), @"\b(?:HD|FHD|UHD|4K|SD)\b", " ", RegexOptions.IgnoreCase).ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var k = new string(t.Where(char.IsLetterOrDigit).ToArray());
        var syn = ChannelSynonyms.Canonicalize(name); if (syn.Length > 0) return syn;
        return k.Length > 0 ? k : Name(name);
    }
    /// <summary>Bereinigter Kanalname ohne Präfixe (DE VIP, DE AMZ, MAGENTA, ADULT, |...|) und ohne Qualitäts-Suffixe (HD, FHD, 4K, RAW...).</summary>
    public static string CleanTitle(string name)
    {
        var s = LeadingTags.Replace(name ?? "", "").Trim();
        s = TrailingTags.Replace(s, "").Trim();
        s = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', ':', '|');
        return s.Length > 0 ? s : Display(name ?? "");
    }
    /// <summary>Anzeigename ohne Länderpräfix („DE: DAS ERSTE HD“ → „DAS ERSTE HD“).</summary>
    public static string Display(string name)
    {
        var d = CountryPrefix.Replace(name, "").Trim();
        return d.Length > 0 ? d : name.Trim();
    }

    /// <summary>Nur Buchstaben und Ziffern, klein, ohne Länderpräfix – zum Vergleichen von Namen.</summary>
    public static string Name(string name) =>
        new string(Display(name).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    static readonly Regex Brackets = new(@"\|[^|]*\||\[[^\]]*\]|\([^)]*\)", RegexOptions.CultureInvariant);
    static readonly Regex NoiseToken = new(@"\b(VIP|HD|FHD|UHD|SD|4K|QHD|RAW|HEVC|H\.?26[45]|GER|GERMAN|DE|AT|CH|AUT|SUI|BAR|EVENT|FEED|LQ|HQ|50FPS|60FPS|1080P?|720P?|2160P?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Schreibweisen, die sich zwischen Playlist und EPG-Quellen unterscheiden (auf dem bereits normalisierten Namen)
    static readonly (string From, string To)[] EpgAliases =
    {
        ("pro7", "prosieben"), ("rtl2", "rtlzwei"), ("kabel1", "kabeleins"), ("arddaserste", "daserste"), ("ardone", "one"),
        ("skysportf1", "skysportformula1"), ("skysportbuli", "skysportbundesliga"), ("eurosport1", "eurosport"), ("sport1plus", "sport1"),
        ("mdrfernsehensachsenanhalt", "mdr"), ("mdrfernsehensachsen", "mdr"), ("mdrfernsehenthuringen", "mdr"), ("mdrfernsehenthüringen", "mdr"),
        ("mdrfssanhalt", "mdr"), ("mdrfssachsen", "mdr"), ("mdrfsthuringen", "mdr"), ("mdrfsthüringen", "mdr"),
        ("mdrsachsenanhalt", "mdr"), ("mdrsanhalt", "mdr"), ("mdrsachsen", "mdr"), ("mdrthuringen", "mdr"), ("mdrthüringen", "mdr"), ("mdrfernsehen", "mdr"),
        ("ndrfernsehen", "ndr"), ("ndrfshh", "ndr"), ("ndrfsnds", "ndr"), ("ndrfssh", "ndr"), ("ndrfsmv", "ndr"), ("ndrhh", "ndr"), ("ndrnds", "ndr"), ("ndrsh", "ndr"), ("ndrmv", "ndr"),
        ("wdrfernsehen", "wdr"), ("wdrkoeln", "wdr"), ("wdrköln", "wdr"), ("wdrduesseldorf", "wdr"), ("wdrdüsseldorf", "wdr"), ("wdrdortmund", "wdr"), ("wdrbielefeld", "wdr"), ("wdrmuenster", "wdr"), ("wdrmünster", "wdr"), ("wdrsiegen", "wdr"), ("wdrwuppertal", "wdr"), ("wdraachen", "wdr"), ("wdressen", "wdr"), ("wdrbonn", "wdr"), ("wdrduisburg", "wdr"),
        ("swrfernsehenbw", "swr"), ("swrfernsehenrp", "swr"), ("swrfernsehen", "swr"), ("swrbw", "swr"), ("swrrp", "swr"),
        ("rbbberlin", "rbb"), ("rbbbrandenburg", "rbb"), ("rbbfernsehen", "rbb"),
        ("brfernsehennord", "br"), ("brfernsehensued", "br"), ("brfernsehensud", "br"), ("brsud", "br"), ("munchentv", "muenchentv"), ("allgautv", "allgaeutv"), ("brfernsehensüd", "br"), ("brfernsehen", "br"), ("brnord", "br"), ("brsued", "br"), ("brsüd", "br"),
        ("hrfernsehen", "hr"),
    };

    /// <summary>
    /// Name zum Vergleichen mit XMLTV-Kanälen: ohne Länderpräfix, Klammerzusätze („[..]“, „|..|“, „(..)“), Qualitäts-/Herkunftszusätze
    /// (HD, FHD, 4K, VIP, BAR, EVENT, FEED, GER …) und Sonderzeichen, klein, mit einigen Alias-Schreibweisen („Pro7“ = „ProSieben“).
    /// </summary>
    public static string EpgName(string name)
    {
        var d = NoiseToken.Replace(Brackets.Replace(Display(name), " "), " ").ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var s = new string(d.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var syn = ChannelSynonyms.Canonicalize(name); if (syn.Length > 0) return syn;
        return s;
    }

    /// <summary>Trenner in der Playlist („DE: ----- DEUTSCHLAND -----“) sind keine Sender.</summary>
    public static bool IsMarker(string name) => Separator.IsMatch(name);
}

/// <summary>Universelle Listenzeile für Kanalliste, Menü und EPG.</summary>
public sealed class Row : ViewModelBase
{
    string _left = "", _title = "", _right = "";
    double _progress;
    bool _showProgress, _selected, _hovered, _showStar, _isFavorite, _isPlaying, _isGrabbed;

    public string Left { get => _left; set => Set(ref _left, value); }
    public string Title { get => _title; set => Set(ref _title, value); }
    public string Right { get => _right; set => Set(ref _right, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    public bool ShowProgress { get => _showProgress; set => Set(ref _showProgress, value); }
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    /// <summary>Hover-Markierung (bleibt stehen, solange der Hover-Sender gilt – auch wenn die Maus im EPG-Fenster ist).</summary>
    public bool IsHovered { get => _hovered; set => Set(ref _hovered, value); }
    public bool ShowStar { get => _showStar; set => Set(ref _showStar, value); }
    public bool IsPlaying { get => _isPlaying; set => Set(ref _isPlaying, value); }
    public bool IsGrabbed { get => _isGrabbed; set => Set(ref _isGrabbed, value); }
    public bool IsFavorite { get => _isFavorite; set { if (Set(ref _isFavorite, value)) Raise(nameof(StarBrush)); } }
    public Avalonia.Media.IBrush StarBrush => _isFavorite ? Avalonia.Media.Brushes.Gold : new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FF9AA8C7"));

    public Action? Action { get; set; }
    public Action? LeftAction { get; set; }
    public object? Tag { get; set; }
}
