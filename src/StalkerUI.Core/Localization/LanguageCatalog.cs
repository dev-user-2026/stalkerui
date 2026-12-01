using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace StalkerUI;

public sealed record WorldLanguage(string FlagCode, string Iso3, string Iso2, string Culture, string NativeName, string LoadingText)
{
    public Bitmap? FlagBitmap
    {
        get
        {
            try { using var s = AssetLoader.Open(new Uri($"avares://StalkerUI.Core/Assets/Flags/{FlagCode}.png")); return new Bitmap(s); }
            catch { return null; }
        }
    }
}

public static class LanguageCatalog
{
    public static readonly IReadOnlyList<WorldLanguage> All = new WorldLanguage[]
    {
        new("de", "DEU", "de", "de-DE", "Deutsch", "Lade Sprachressourcen �"),
        new("gb", "ENG", "en", "en-US", "English", "Loading language resources �"),
        new("fr", "FRA", "fr", "fr-FR", "Fran�ais", "Chargement des ressources linguistiques �"),
        new("es", "SPA", "es", "es-ES", "Espa�ol", "Cargando recursos de idioma �"),
        new("it", "ITA", "it", "it-IT", "Italiano", "Caricamento delle risorse linguistiche �"),
        new("pt", "POR", "pt", "pt-PT", "Portugu�s", "A carregar recursos de idioma �"),
        new("nl", "NLD", "nl", "nl-NL", "Nederlands", "Taalbronnen laden �"),
        new("pl", "POL", "pl", "pl-PL", "Polski", "Ladowanie zasob�w jezykowych �"),
        new("tr", "TUR", "tr", "tr-TR", "T�rk�e", "Dil kaynaklari y�kleniyor �"),
        new("ru", "RUS", "ru", "ru-RU", "???????", "???????? ???????? ???????? �"),
        new("ua", "UKR", "uk", "uk-UA", "??????????", "???????????? ?????? ???????? �"),
        new("gr", "ELL", "el", "el-GR", "????????", "F??t?s? p???? ???ssa? �"),
        new("sa", "ARA", "ar", "ar-SA", "???????", "???? ????? ????? ????? �"),
        new("ro", "RON", "ro", "ro-RO", "Rom�na", "Se �ncarca resursele lingvistice �"),
        new("hu", "HUN", "hu", "hu-HU", "Magyar", "Nyelvi eroforr�sok bet�lt�se �"),
        new("cz", "CES", "cs", "cs-CZ", "Ce�tina", "Nac�t�n� jazykov�ch prostredku �"),
        new("sk", "SLK", "sk", "sk-SK", "Slovencina", "Nac�tavanie jazykov�ch zdrojov �"),
        new("bg", "BUL", "bg", "bg-BG", "?????????", "????????? ?? ??????? ??????? �"),
        new("hr", "HRV", "hr", "hr-HR", "Hrvatski", "Ucitavanje jezicnih resursa �"),
        new("rs", "SRP", "sr", "sr-Latn-RS", "Srpski", "Ucitavanje jezickih resursa �"),
        new("si", "SLV", "sl", "sl-SI", "Sloven�cina", "Nalaganje jezikovnih virov �"),
        new("al", "SQI", "sq", "sq-AL", "Shqip", "Po ngarkohen burimet gjuh�sore �"),
        new("se", "SWE", "sv", "sv-SE", "Svenska", "L�ser in spr�kresurser �"),
        new("no", "NOR", "no", "nb-NO", "Norsk", "Laster inn spr�kressurser �"),
        new("dk", "DAN", "da", "da-DK", "Dansk", "Indl�ser sprogressourcer �"),
        new("fi", "FIN", "fi", "fi-FI", "Suomi", "Ladataan kieliresursseja �"),
        new("ir", "FAS", "fa", "fa-IR", "?????", "?? ??? ???????? ????? ???? �"),
        new("il", "HEB", "he", "he-IL", "?????", "???? ????? ??? �"),
        new("in", "HIN", "hi", "hi-IN", "??????", "???? ?????? ??? ?? ??? ??? �"),
        new("cn", "ZHO", "zh", "zh-CN", "??", "???????? �"),
        new("jp", "JPN", "ja", "ja-JP", "???", "??????????????? �"),
        new("kr", "KOR", "ko", "ko-KR", "???", "?? ???? ???? ? �"),
        new("th", "THA", "th", "th-TH", "???", "????????????????????? �"),
        new("vn", "VIE", "vi", "vi-VN", "Ti?ng Vi?t", "�ang t?i t�i nguy�n ng�n ng? �"),
        new("id", "IND", "id", "id-ID", "Bahasa Indonesia", "Memuat sumber daya bahasa �")
    };

    public static WorldLanguage? FindByIso2(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : All.FirstOrDefault(l => l.Iso2.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
}