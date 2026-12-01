namespace StalkerUI;

/// <summary>
/// Öffentlich zugängliche XMLTV-Quellen (Programmdaten, auch .xml.gz). Eigene Quellen kommen in die Datei <c>epg-sources.txt</c> im Datenordner
/// (eine Adresse pro Zeile; „#“ = Kommentar; Zeile mit vorangestelltem „fallback “ = nur abrufen, wenn sonst Sender ohne Programm bleiben).
/// Zusätzlich wird <c>x-tvg-url</c> aus der Kopfzeile der Playlist verwendet. Nicht erreichbare oder nicht vorhandene Adressen werden übersprungen.
/// </summary>
public static class XmltvSources
{
    // Reihenfolge = Priorität (erste Quelle, die einen Sender abdeckt, gewinnt). Die Playlist enthält DE, AT, CH und Adult.
    // epgshare01: tägliche Länder-Guides; epg.pw, open-epg.com: freie Länder-/Sport-Guides; globetvapp: Länder-Ordner auf GitHub.
    // Welche Adressen aktuell existieren, ist ungeprüft – fehlende werden übersprungen (siehe error.log).
    public static readonly string[] BuiltIn =
    {
        "https://epgshare01.online/epgshare01/epg_ripper_DE1.xml.gz",
        "https://epgshare01.online/epgshare01/epg_ripper_AT1.xml.gz",
        "https://epgshare01.online/epgshare01/epg_ripper_CH1.xml.gz",
        "https://epg.pw/xmltv/epg_DE.xml.gz",
        "https://epg.pw/xmltv/epg_AT.xml.gz",
        "https://epg.pw/xmltv/epg_CH.xml.gz",
        "https://open-epg.com/files/germany1.xml.gz",
        "https://open-epg.com/files/germany2.xml.gz",
        "https://open-epg.com/files/germany3.xml.gz",
        "https://open-epg.com/files/germany4.xml.gz",
        "https://open-epg.com/files/sport1.xml.gz",
        "https://open-epg.com/files/sport2.xml.gz",
        "https://open-epg.com/files/austria1.xml.gz",
        "https://open-epg.com/files/switzerland1.xml.gz",
    };

    // Sammeldatei mit allen Quellen von epgshare01 (groß): nur als Fallback
    public const string AllSources = "https://epgshare01.online/epgshare01/epg_ripper_ALL_SOURCES1.xml.gz";

    public static string UserFile => Path.Combine(AppPaths.DataDirectory, "epg-sources.txt");

    public static List<XmltvSource> Load()
    {
        var list = new List<XmltvSource>();
        void Add(string url, bool fallback)
        {
            url = url.Trim();
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
            if (!list.Any(s => s.Url.Equals(url, StringComparison.OrdinalIgnoreCase))) list.Add(new XmltvSource(url, fallback));
        }

        foreach (var u in BuiltIn) Add(u, false);
        if (PortalStore.GetActivePortal(ConnectionSettings.Load()) is { EpgUrl.Length: > 0 } ap) Add(ap.EpgUrl, false);
        foreach (var u in Playlist.EpgUrls()) Add(u, false);

        try
        {
            if (File.Exists(UserFile))
                foreach (var raw in File.ReadAllLines(UserFile))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;
                    if (line.StartsWith("fallback ", StringComparison.OrdinalIgnoreCase)) Add(line[9..], true);
                    else Add(line, false);
                }
            else
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                File.WriteAllText(UserFile,
                    "# Eigene XMLTV-Quellen (eine Adresse pro Zeile, .xml oder .xml.gz). Die eingebauten öffentlichen Quellen werden immer verwendet.\r\n" +
                    "# Zeile mit vorangestelltem \"fallback \" = nur abrufen, wenn sonst Sender ohne Programm bleiben.\r\n");
            }
        }
        catch (Exception ex) { AppLog.Write(ex); }

        Add(AllSources, true);
        return list;
    }
}
