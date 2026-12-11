using System.Text;
using System.Text.Json;
using Avalonia.Input;

namespace StalkerUI;

public sealed record RemoteActionDef(string Id, string LabelKey, string FallbackLabel, Key TargetKey);

public sealed class RemoteBindingEntry
{
    public string KeyName { get; set; } = "";
    public string PhysicalKeyName { get; set; } = "";
}

public static class RemoteKeyMapper
{
    public static readonly IReadOnlyList<RemoteActionDef> Actions = new RemoteActionDef[]
    {
        new("red",       "rem_red",       "Rot (F1)",         Key.F1),
        new("green",     "rem_green",     "Grün (F2)",        Key.F2),
        new("yellow",    "rem_yellow",    "Gelb (F3)",        Key.F3),
        new("blue",      "rem_blue",      "Blau (F4)",        Key.F4),
        new("menu",      "rem_menu",      "Menü (M)",         Key.M),
        new("epg",       "rem_epg",       "EPG / Guide (E)",  Key.E),
        new("info",      "rem_info",      "Info (I)",         Key.I),
        new("fav",       "rem_fav",       "Favorit (F)",      Key.F),
        new("ch_up",     "rem_ch_up",     "Kanal +",          Key.Up),
        new("ch_down",   "rem_ch_down",   "Kanal −",          Key.Down),
        new("vol_up",    "rem_vol_up",    "Lautstärke +",     Key.Right),
        new("vol_down",  "rem_vol_down",  "Lautstärke −",     Key.Left),
        new("mute",      "rem_mute",      "Stumm",            Key.Space),
        new("ok",        "rem_ok",        "OK / Auswahl",     Key.Enter),
        new("back",      "rem_back",      "Zurück",           Key.Escape)
    };

    static Dictionary<string, RemoteBindingEntry>? _custom;

    static string FilePath => Path.Combine(AppPaths.DataDirectory, "remotekeys.json");

    public static Dictionary<string, RemoteBindingEntry> Load()
    {
        if (_custom != null) return _custom;
        try
        {
            if (File.Exists(FilePath))
                _custom = JsonSerializer.Deserialize<Dictionary<string, RemoteBindingEntry>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new();
        }
        catch { }
        return _custom ??= new();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Load(), new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch { }
    }

    public static void SetBinding(string actionId, Key key, PhysicalKey physicalKey)
    {
        var map = Load();
        map[actionId] = new RemoteBindingEntry { KeyName = key.ToString(), PhysicalKeyName = physicalKey.ToString() };
        Save();
    }

    public static void ClearBinding(string actionId)
    {
        if (Load().Remove(actionId)) Save();
    }

    public static void ResetAll()
    {
        _custom = new();
        Save();
    }

    public static string DescribeBinding(string actionId)
    {
        if (!Load().TryGetValue(actionId, out var b)) return "–";
        var k = b.KeyName != "None" ? b.KeyName : "";
        var p = b.PhysicalKeyName != "None" && b.PhysicalKeyName != b.KeyName ? b.PhysicalKeyName : "";
        return k.Length > 0 && p.Length > 0 ? $"{k} ({p})" : (k.Length > 0 ? k : (p.Length > 0 ? p : "–"));
    }

    public static Key Resolve(Key key, PhysicalKey physicalKey = PhysicalKey.None)
    {
        var map = Load();
        foreach (var act in Actions)
        {
            if (!map.TryGetValue(act.Id, out var b)) continue;
            if (physicalKey != PhysicalKey.None && b.PhysicalKeyName == physicalKey.ToString()) return act.TargetKey;
            if (key != Key.None && b.KeyName == key.ToString()) return act.TargetKey;
        }

        return key switch
        {
            Key.Select or Key.Execute => Key.Enter,
            Key.BrowserBack => Key.Escape,
            Key.VolumeUp => Key.Right,
            Key.VolumeDown => Key.Left,
            Key.VolumeMute => Key.Space,
            Key.Apps or Key.LaunchApplication1 => Key.M,
            Key.BrowserFavorites => Key.F,
            Key.MediaPlayPause => Key.Enter,
            Key.MediaStop => Key.Escape,
            _ => ResolveByName(key, physicalKey)
        };
    }

    static Key ResolveByName(Key key, PhysicalKey physicalKey)
    {
        var name = (key != Key.None ? key.ToString() : physicalKey.ToString()).ToUpperInvariant();
        if (name == "GAMEPADA") return Key.Enter;
        if (name == "GAMEPADB") return Key.Escape;
        if (name == "CHANNELUP") return Key.Up;
        if (name == "CHANNELDOWN") return Key.Down;
        if (name.Contains("GUIDE") || name == "EPG") return Key.E;
        if (name == "INFO" || name.Contains("PROGRAMINFO")) return Key.I;
        if (name.Contains("CONTEXTMENU") || name == "MENU") return Key.M;
        if (name == "RED" || name == "PROGRED") return Key.F1;
        if (name == "GREEN" || name == "PROGGREEN") return Key.F2;
        if (name == "YELLOW" || name == "PROGYELLOW") return Key.F3;
        if (name == "BLUE" || name == "PROGBLUE") return Key.F4;
        return key;
    }
}