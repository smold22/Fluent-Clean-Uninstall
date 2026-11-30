namespace BCU.WinUI.Integration.Winapp2.Services;

// QuickSets for the Cookie manager. A kept domain also protects all of its subdomains,
// so the base domains below are enough to preserve Google/Yandex logins during cleanup.
internal static class CookiePresets
{
    public static readonly string[] GoogleDomains =
    [
        "google.com",
        "google.ru",
        "google.com.ua",
        "google.kz",
        "google.by",
        "google.com.tr",
        "google.co.uk",
        "google.de",
        "google.fr",
        "google.it",
        "google.es",
        "google.pl",
        "gstatic.com",
        "googleapis.com",
        "googleusercontent.com",
        "googlevideo.com",
        "youtube.com",
        "ytimg.com",
        "gmail.com",
        "googlemail.com"
    ];

    public static readonly string[] YandexDomains =
    [
        "yandex.ru",
        "yandex.com",
        "yandex.com.tr",
        "yandex.kz",
        "yandex.by",
        "yandex.ua",
        "yandex.uz",
        "yandex.kg",
        "yandex.am",
        "yandex.ge",
        "yandex.eu",
        "yandex.net",
        "yandexcloud.net",
        "yandexcdn.com",
        "ya.ru",
        "kinopoisk.ru",
        "yandexvideo.com"
    ];
}
