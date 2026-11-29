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
        new("de", "DEU", "de", "de-DE", "Deutsch", "Lade Sprachressourcen …"),
        new("gb", "ENG", "en", "en-US", "English", "Loading language resources …"),
        new("fr", "FRA", "fr", "fr-FR", "Français", "Chargement des ressources linguistiques …"),
        new("es", "SPA", "es", "es-ES", "Español", "Cargando recursos de idioma …"),
        new("it", "ITA", "it", "it-IT", "Italiano", "Caricamento delle risorse linguistiche …"),
        new("pt", "POR", "pt", "pt-PT", "Português", "A carregar recursos de idioma …"),
        new("nl", "NLD", "nl", "nl-NL", "Nederlands", "Taalbronnen laden …"),
        new("pl", "POL", "pl", "pl-PL", "Polski", "Ładowanie zasobów językowych …"),
        new("tr", "TUR", "tr", "tr-TR", "Türkçe", "Dil kaynakları yükleniyor …"),
        new("ru", "RUS", "ru", "ru-RU", "Русский", "Загрузка языковых ресурсов …"),
        new("ua", "UKR", "uk", "uk-UA", "Українська", "Завантаження мовних ресурсів …"),
        new("gr", "ELL", "el", "el-GR", "Ελληνικά", "Φόρτωση πόρων γλώσσας …"),
        new("sa", "ARA", "ar", "ar-SA", "العربية", "جارٍ تحميل موارد اللغة …"),
        new("ro", "RON", "ro", "ro-RO", "Română", "Se încarcă resursele lingvistice …"),
        new("hu", "HUN", "hu", "hu-HU", "Magyar", "Nyelvi erőforrások betöltése …"),
        new("cz", "CES", "cs", "cs-CZ", "Čeština", "Načítání jazykových prostředků …"),
        new("sk", "SLK", "sk", "sk-SK", "Slovenčina", "Načítavanie jazykových zdrojov …"),
        new("bg", "BUL", "bg", "bg-BG", "Български", "Зареждане на езикови ресурси …"),
        new("hr", "HRV", "hr", "hr-HR", "Hrvatski", "Učitavanje jezičnih resursa …"),
        new("rs", "SRP", "sr", "sr-Latn-RS", "Srpski", "Učitavanje jezičkih resursa …"),
        new("si", "SLV", "sl", "sl-SI", "Slovenščina", "Nalaganje jezikovnih virov …"),
        new("al", "SQI", "sq", "sq-AL", "Shqip", "Po ngarkohen burimet gjuhësore …"),
        new("se", "SWE", "sv", "sv-SE", "Svenska", "Läser in språkresurser …"),
        new("no", "NOR", "no", "nb-NO", "Norsk", "Laster inn språkressurser …"),
        new("dk", "DAN", "da", "da-DK", "Dansk", "Indlæser sprogressourcer …"),
        new("fi", "FIN", "fi", "fi-FI", "Suomi", "Ladataan kieliresursseja …"),
        new("ir", "FAS", "fa", "fa-IR", "فارسی", "در حال بارگذاری منابع زبان …"),
        new("il", "HEB", "he", "he-IL", "עברית", "טוען משאבי שפה …"),
        new("in", "HIN", "hi", "hi-IN", "हिन्दी", "भाषा संसाधन लोड हो रहे हैं …"),
        new("cn", "ZHO", "zh", "zh-CN", "中文", "正在加载语言资源 …"),
        new("jp", "JPN", "ja", "ja-JP", "日本語", "言語リソースを読み込んでいます …"),
        new("kr", "KOR", "ko", "ko-KR", "한국어", "언어 리소스를 로드하는 중 …"),
        new("th", "THA", "th", "th-TH", "ไทย", "กำลังโหลดทรัพยากรภาษา …"),
        new("vn", "VIE", "vi", "vi-VN", "Tiếng Việt", "Đang tải tài nguyên ngôn ngữ …"),
        new("id", "IND", "id", "id-ID", "Bahasa Indonesia", "Memuat sumber daya bahasa …")
    };

    public static WorldLanguage? FindByIso2(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : All.FirstOrDefault(l => l.Iso2.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
}