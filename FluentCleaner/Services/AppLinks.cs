namespace FluentCleaner.Services;

// All my external URLs in one place
public static class AppLinks
{
    public const string GitHub        = "https://github.com/smold22/FluentCleaner";
    public const string LatestRelease = "https://github.com/smold22/FluentCleaner/releases/latest";
    public const string Issues        = "https://github.com/smold22/FluentCleaner/issues";
    public const string Donate        = "https://www.paypal.com/donate/?hosted_button_id=99X8UQJQP96WN";
    public const string KoFi          = "https://ko-fi.com/builtbybel";
    public const string Faq           = "https://github.com/smold22/FluentCleaner#readme";
    public const string IconCredit    = "https://github.com/naderi";
    public const string Site          = "https://github.com/smold22/FluentCleaner";

    // Updates are published in our own GitHub releases, not on the upstream site.
    public static string CreateUpdateUrl(string edition, string version) => LatestRelease;

    public static string CreatePayPalDonationUrl(int amount, string currency)
    {
        var item = Uri.EscapeDataString("Support development of FluentCleaner");
        var business = Uri.EscapeDataString("belim@builtbybel.com");
        return $"https://www.paypal.com/cgi-bin/webscr?cmd=_donations&business={business}" +
               $"&amount={amount}&currency_code={Uri.EscapeDataString(currency)}&item_name={item}";
    }

    public static async Task OpenAsync(string url)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
    }
}
