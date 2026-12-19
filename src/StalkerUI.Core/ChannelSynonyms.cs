using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StalkerUI;

public static class ChannelSynonyms
{
    static readonly Dictionary<string, string[]> BuiltInGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["daserste"] = new[] { "Das Erste", "ARD", "ARD Das Erste" },
        ["sat1"] = new[] { "SAT.1", "Sat 1", "Sat Eins" },
        ["prosieben"] = new[] { "ProSieben", "Pro 7", "Pro7" },
        ["rtl"] = new[] { "RTL", "RTL Television", "RTL Deutschland" },
        ["rtlzwei"] = new[] { "RTLZWEI", "RTL II", "RTL 2", "RTL2" },
        ["rtlup"] = new[] { "RTLup", "RTL Plus", "RTLplus" },
        ["kabeleins"] = new[] { "kabel eins", "Kabel 1", "Kabel1" },
        ["3sat"] = new[] { "3sat", "Dreisat" },
        ["one"] = new[] { "ONE", "ARD ONE" },
        ["welt"] = new[] { "WELT", "N24" },
        ["weltdoku"] = new[] { "WELT Doku", "N24 Doku" },
        ["srf1"] = new[] { "SRF 1", "SRF eins", "SRF eins HD", "SF 1" },
        ["srf2"] = new[] { "SRF 2", "SRF zwei", "SRF zwei HD", "SF 2" },
        ["servustv"] = new[] { "ServusTV", "Servus TV", "ServusTV Deutschland", "ServusTV Oesterreich" },
        ["puls4"] = new[] { "PULS 4", "Puls 4 Austria" },
        ["disneychannel"] = new[] { "Disney Channel", "Disney TV", "Walt Disney Channel" },
        ["serienplus"] = new[] { "Serien+", "Serien +", "S+", "Serien Plus", "Serien" },
        ["anixeplus"] = new[] { "ANIXE+", "Anixe Serie", "Anixe HD Serie", "Anixe Plus" },
        ["uhd1"] = new[] { "UHD1", "UHD1 by ASTRA / HD+", "UHD1 by Astra" },
        ["dfbtv"] = new[] { "DFB.TV", "DFB TV", "DFB.TV FREE" },
        ["syfy"] = new[] { "SYFY", "SciFi", "SiFi", "Sky Sci-Fi", "Sky SciFi" },
        ["history"] = new[] { "HISTORY", "History Channel", "The History Channel" },
        ["skyhistory"] = new[] { "Sky History", "Spiegel Geschichte" },
        ["curiositychannel"] = new[] { "Curiosity Channel", "Spiegel Wissen" },
        ["warnertvserie"] = new[] { "Warner TV Serie", "TNT Serie" },
        ["warnertvfilm"] = new[] { "Warner TV Film", "TNT Film" },
        ["warnertvcomedy"] = new[] { "Warner TV Comedy", "TNT Comedy" },
        ["skyshowcase"] = new[] { "Sky Showcase", "FOX", "FOX Channel" },
        ["skycinemahighlights"] = new[] { "Sky Cinema Highlights", "Sky Cinema Blockbuster", "Sky Cinema Hits", "Sky Cinema Best Of", "Sky Cinema Special" },
        ["skycinemafamily"] = new[] { "Sky Cinema Family", "Sky Cinema Feelgood", "Sky Cinema Harry Potter", "Sky Harry Potter" },
        ["skycinemaaction"] = new[] { "Sky Cinema Action", "Sky Cinema Thriller" },
        ["skycinemapremieren"] = new[] { "Sky Cinema Premieren", "Sky Cinema Premieren +24" },
        ["skysportformula1"] = new[] { "Sky Sport F1", "Sky Sport Formula 1" },
        ["skysportbundesliga"] = new[] { "Sky Sport Bundesliga", "Sky Sport Buli" },
        ["skysporttopevent"] = new[] { "Sky Sport Top Event", "Sky Sport HD 1" },
        ["skysportmix"] = new[] { "Sky Sport Mix", "Sky Sport HD 2" },
        ["eurosport"] = new[] { "Eurosport 1", "Eurosport" },
        ["eurosport2"] = new[] { "Eurosport 2", "Eurosport 2 International" },
        ["sport1"] = new[] { "SPORT1", "Sport 1", "Sport1+" },
        ["nationalgeographic"] = new[] { "National Geographic", "NatGeo", "Nat Geo" },
        ["nationalgeographicwild"] = new[] { "National Geographic Wild", "NatGeo Wild", "Nat Geo Wild" },
        ["nickelodeon"] = new[] { "Nickelodeon", "Nick", "Nick/CC" },
        ["comedycentral"] = new[] { "Comedy Central", "Nick/Comedy Central" },
        ["deluxedance"] = new[] { "Deluxe Dance", "Deluxe Dance by Kontor" },
        ["jukeboxtv"] = new[] { "Jukebox", "Jukebox TV" },
        ["radiobrementv"] = new[] { "Radio Bremen TV", "Radio Bremen" },
        ["br"] = new[] { "BR", "BR Fernsehen", "BR Fernsehen Sued", "BR Fernsehen Nord", "BR Sued", "BR Nord" },
        ["ndr"] = new[] { "NDR", "NDR Fernsehen", "NDR FS NDS", "NDR FS HH", "NDR FS MV", "NDR FS SH" },
        ["wdr"] = new[] { "WDR", "WDR Fernsehen", "WDR Koeln", "WDR Duesseldorf", "WDR Dortmund", "WDR Essen", "WDR Muenster", "WDR Bielefeld", "WDR Siegen", "WDR Aachen", "WDR Wuppertal", "WDR Bonn", "WDR Duisburg" },
        ["mdr"] = new[] { "MDR", "MDR Fernsehen", "MDR Sachsen", "MDR Sachsen-Anhalt", "MDR Thueringen" },
        ["swr"] = new[] { "SWR", "SWR Fernsehen", "SWR Fernsehen BW", "SWR Fernsehen RP", "SWR BW", "SWR RP" },
        ["rbb"] = new[] { "rbb", "rbb Fernsehen", "rbb Berlin", "rbb Brandenburg" },
        ["hr"] = new[] { "hr", "hr-fernsehen", "hr fernsehen" },
        ["sr"] = new[] { "SR", "SR Fernsehen" },
        ["leotv"] = new[] { "Leo TV", "Leo TV (22-06)" },
        ["hustler"] = new[] { "Hustler", "Hustler TV", "Hustler TV CZ", "Hustler CZ" },
        ["penthousegold"] = new[] { "Penthouse Gold", "Penthouse Gold CZ" },
        ["penthousereality"] = new[] { "Penthouse Reality", "Penthouse Reality TV", "Penthouse Reality TV CZ" },
        ["dorceltv"] = new[] { "Dorcel TV", "Dorcel XXX" },
        ["vividtv"] = new[] { "Vivid TV", "Vivid Red" }
    };
    static readonly object Sync = new();
    static Dictionary<string, string>? _lookup;
    static string FilePath => Path.Combine(AppPaths.DataDirectory, "channel-synonyms.json");
    static string BaseSimplify(string raw)
    {
        var noBrackets = Regex.Replace(raw ?? "", @"\|[^|]*\||\[[^\]]*\]|\([^)]*\)", " ");
        var cleaned = ChannelKey.CleanTitle(noBrackets);
        var noQual = Regex.Replace(cleaned, @"\b(?:VIP|HD|FHD|UHD|SD|4K|QHD|RAW|HEVC|H\.?26[45]|GER|GERMAN|DE|AT|CH|AUT|SUI|CZ|SK|FREE|BAR|EVENT|FEED|LQ|HQ|50FPS|60FPS|1080P?|720P?|2160P?)\b", " ", RegexOptions.IgnoreCase)
            .ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        return new string(noQual.Where(char.IsLetterOrDigit).ToArray());
    }

    static Dictionary<string, string> EnsureLoaded()
    {
        if (_lookup != null) return _lookup;
        lock (Sync)
        {
            if (_lookup != null) return _lookup;
            var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (canon, list) in BuiltInGroups) groups[canon] = list.ToList();

            bool dirty = !File.Exists(FilePath);
            try
            {
                if (File.Exists(FilePath))
                {
                    var user = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (user != null)
                    {
                        foreach (var (canon, list) in user)
                        {
                            if (!groups.TryGetValue(canon, out var target)) groups[canon] = list?.ToList() ?? new List<string>();
                            else if (list != null)
                                foreach (var item in list)
                                    if (!target.Any(x => x.Equals(item, StringComparison.OrdinalIgnoreCase))) target.Add(item);
                        }
                        if (groups.Count > user.Count) dirty = true;
                    }
                }
            }
            catch { }

            if (dirty)
            {
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDirectory);
                    var json = JsonSerializer.Serialize(groups, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                    File.WriteAllText(FilePath, json, new UTF8Encoding(false));
                }
                catch { }
            }

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (canon, variants) in groups)
            {
                var cKey = BaseSimplify(canon);
                if (cKey.Length > 0) map[cKey] = cKey;
                foreach (var v in variants)
                {
                    var vKey = BaseSimplify(v);
                    if (vKey.Length > 0) map[vKey] = cKey.Length > 0 ? cKey : vKey;
                }
            }
            return _lookup = map;
        }
    }

    public static string Canonicalize(string rawName)
    {
        var key = BaseSimplify(rawName);
        return key.Length == 0 ? "" : (EnsureLoaded().TryGetValue(key, out var canon) ? canon : key);
    }
}