using System.Text.Json;
using System.Text.Json.Serialization;

namespace StalkerUI;

public sealed class ConnectionSettings
{
    public string PortalUrl { get; set; } = "";        // z. B. http://marvelhd.eu:8080 (steht in der ersten Zeile von provider.txt)
    public string Mac { get; set; } = "";
    public int LastVolume { get; set; } = -1;              // bevorzugte MAC-Adresse; leer = automatisch (nächste gültige)
    public string ActiveMac { get; set; } = "";        // zuletzt erfolgreich angemeldete MAC
    public string LastBouquet { get; set; } = "";
    public string LastChannel { get; set; } = "";      // zuletzt benutzter Sender (Startsender)
    public string SatIp { get; set; } = "";
    public string SatUser { get; set; } = "root";
    public string SatPass { get; set; } = "";
    public List<string> Favorites { get; set; } = new();
    public Dictionary<string, string> PreferredVariant { get; set; } = new();
    public Dictionary<string, string> BouquetLast { get; set; } = new();   // Bouquet → zuletzt gewählter Sender darin
    public string VideoBackend { get; set; } = "";       // "" = LibVLC, "mpv" = libmpv (Prototyp, nur Desktop)
    public string AudioOutput { get; set; } = "";        // nur Android: LibVLC-Audioausgabe ("", "opensles", "audiotrack"); leer = Standard
    public string Language { get; set; } = "";         // Anzeigesprache (Code, z. B. "de"); leer = Sprache des Betriebssystems
    public bool ShowClock { get; set; } = true;        // Uhr oben rechts anzeigen
    public bool ShowRemaining { get; set; } = true;    // Restlaufzeit als 3. Zeile beim Hover über dem TV-Bild
    public int Transparency { get; set; } = 1;         // Index der UI-Transparenz
    public int ChannelListTimeout { get; set; } = 1;   // Index: 10 s, 15 s, 20 s, 30 s, Aus
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 760;
    public bool WindowMaximized { get; set; }
    public bool WindowFullScreen { get; set; }
    public string LastPortalDir { get; set; } = "";
    public string LastPlaylistDir { get; set; } = "";

    [JsonIgnore] public bool IsConfigured => !string.IsNullOrWhiteSpace(PortalUrl);

    /// <summary>Host (und Port) des Portals zur Anzeige und für den Namen der Senderlisten-Kopie.</summary>
    [JsonIgnore]
    public (string Host, int Port) PortalHost
    {
        get
        {
            var url = PortalUrl.Contains("://") ? PortalUrl : "http://" + PortalUrl;
            return Uri.TryCreate(url, UriKind.Absolute, out var u) ? (u.Host, u.Port) : (PortalUrl, 0);
        }
    }

    public static string FilePath => AppPaths.SettingsFile;

    public ConnectionSettings Clone() => (ConnectionSettings)MemberwiseClone();

    public static ConnectionSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* defekte Datei ignorieren */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { /* Speichern ist optional */ }
    }
}
