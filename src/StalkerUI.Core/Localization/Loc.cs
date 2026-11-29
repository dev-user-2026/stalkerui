using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace StalkerUI;

/// <summary>
/// Verwaltung der Anzeigesprachen. Die Texte stehen in JSON-Dateien (eine pro Sprache, flaches Objekt
/// „Schlüssel“: „Text“); <see cref="T(string)"/> liefert den Text der aktuellen Sprache (fehlt er dort, den deutschen).
///
/// Quellen (spätere überschreiben frühere mit gleichem Sprachcode = Dateiname ohne .json):
///   1. in die App eingebettet: StalkerUI.Core/Languages/*.json (de, en)
///   2. Ordner „Languages“ neben der Programmdatei
///   3. Ordner „Languages“ im Einstellungsordner (…/StalkerUI/Languages)
/// Eine neue Sprache ist damit nur eine neue Datei, z. B. fr.json – ohne neu zu kompilieren.
/// Die Schlüssel „_name“ (Anzeigename) und „_culture“ (z. B. „fr-FR“, für Datum/Zahlen) gehören in jede Datei.
///
/// In XAML: <c>Text="{local:T hint_menu}"</c> (aktualisiert sich beim Sprachwechsel).
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public const string FallbackCode = "de";
    const string ResourcePrefix = "StalkerUI.Languages.";

    public sealed record Language(string Code, string Name, CultureInfo Culture, IReadOnlyDictionary<string, string> Strings);

    static readonly JsonSerializerOptions JsonOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Verfügbare Sprachen (Name in der Sprache selbst); die erste ist die Rückfallsprache.</summary>
    public static IReadOnlyList<Language> Available { get; private set; } = LoadAll();

    public static Loc Instance { get; } = new();

    public static Language Current { get; private set; } = Pick(null);

    /// <summary>Kultur der aktuellen Sprache (Datums- und Zahlenformate).</summary>
    public static CultureInfo Culture => Current.Culture;

    /// <summary>Wird nach einem Sprachwechsel ausgelöst.</summary>
    public static event Action? Changed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Indexer für Bindings aus XAML (<see cref="TExtension"/>).</summary>
    public string this[string key] => T(key);

    /// <summary>Stellt die Sprache ein. <c>null</c>/leer/unbekannt = Sprache des Betriebssystems, sonst Deutsch.</summary>
    public static void SetLanguage(string? code)
    {
        var lang = Pick(code);
        if (ReferenceEquals(lang, Current)) return;
        Current = lang;
        NotifyBindings();
        Changed?.Invoke();
    }

    /// <summary>Liest die Sprachdateien neu ein (z. B. nach dem Bearbeiten einer Datei) und wendet sie an.</summary>
    public static void Reload()
    {
        var code = Current.Code;
        Available = LoadAll();
        Current = Pick(code);
        NotifyBindings();
        Changed?.Invoke();
    }

    /// <summary>
    /// Alle <c>{local:T …}</c>-Bindings neu auswerten. Avalonias Indexer-Binding reagiert bei Objekten, die keine Liste
    /// sind, auf den Namen der Indexer-Eigenschaft („Item“), WPF-artig auf „Item[]“ – daher beide (und „alles“).
    /// </summary>
    static void NotifyBindings()
    {
        foreach (var name in new[] { "Item[]", "Item", string.Empty })
            Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs(name));
    }

    static Language Pick(string? code)
    {
        if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Available.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? Available[0];
    }

    /// <summary>Die Sprache nach der aktuellen (für den Wechsel per Menü).</summary>
    public static Language Next()
    {
        int i = 0;
        for (; i < Available.Count; i++) if (ReferenceEquals(Available[i], Current)) break;
        return Available[(i + 1) % Available.Count];
    }

    public static string T(string key) =>
        Current.Strings.TryGetValue(key, out var s) ? s
        : Available[0].Strings.TryGetValue(key, out var d) ? d
        : key;

    public static string T(string key, params object?[] args) => string.Format(Culture, T(key), args);

    // ───────────── Laden ─────────────

    static IReadOnlyList<Language> LoadAll()
    {
        var found = new Dictionary<string, Language>(StringComparer.OrdinalIgnoreCase);

        // 1. eingebettete Dateien
        var asm = typeof(Loc).Assembly;
        foreach (var res in asm.GetManifestResourceNames())
        {
            if (!res.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !res.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            var code = res[ResourcePrefix.Length..^".json".Length];
            try
            {
                using var stream = asm.GetManifestResourceStream(res)!;
                using var reader = new StreamReader(stream);
                Add(found, code, reader.ReadToEnd(), res);
            }
            catch (Exception ex) { AppLog.Write(ex); }
        }

        // 2./3. Dateien neben der Programmdatei und im Einstellungsordner (überschreiben eingebettete)
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "Languages"), AppPaths.LanguagesDirectory })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.GetFiles(dir, "*.json"))
                    Add(found, Path.GetFileNameWithoutExtension(file), File.ReadAllText(file), file);
            }
            catch (Exception ex) { AppLog.Write(ex); }
        }

        if (found.Count == 0)   // sollte nie passieren (eingebettet), aber die App darf nicht ohne Texte starten
            found[FallbackCode] = new Language(FallbackCode, "Deutsch", new CultureInfo("de-DE"), new Dictionary<string, string>());

        // Rückfallsprache zuerst, dann alphabetisch nach Anzeigename
        return found.Values
            .OrderBy(l => l.Code.Equals(FallbackCode, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    static void Add(Dictionary<string, Language> target, string code, string json, string source)
    {
        try
        {
            var all = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions)
                      ?? throw new JsonException("leer");
            var texts = all.Where(kv => !kv.Key.StartsWith('_')).ToDictionary(kv => kv.Key, kv => kv.Value);
            string name = all.TryGetValue("_name", out var n) && !string.IsNullOrWhiteSpace(n) ? n : code;
            var culture = CultureInfo.InvariantCulture;
            try { if (all.TryGetValue("_culture", out var c) && !string.IsNullOrWhiteSpace(c)) culture = new CultureInfo(c); }
            catch (CultureNotFoundException) { }

            // gleicher Code in späterer Quelle: Einträge ergänzen/überschreiben (teilweise Übersetzungen sind möglich)
            if (target.TryGetValue(code, out var old))
            {
                var merged = new Dictionary<string, string>(old.Strings);
                foreach (var kv in texts) merged[kv.Key] = kv.Value;
                texts = merged;
            }
            target[code] = new Language(code, name, culture, texts);
        }
        catch (Exception ex)
        {
            AppLog.Write(new InvalidOperationException($"Sprachdatei {source} ungültig: {ex.Message}", ex));
        }
    }
}
