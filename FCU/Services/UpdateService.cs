using System.Net.Http;
using System.Text.Json;

namespace BCU.WinUI.Services;

public sealed record ReleaseInfo(
    string Tag,
    string Name,
    DateTimeOffset Published,
    string HtmlUrl,
    string? ArchiveUrl,
    string Body);

/// <summary>
/// Проверка последнего выпуска этого репозитория через GitHub Releases API.
/// FCU портативный: обновление — скачивание архива с портативной сборкой.
/// </summary>
public static class UpdateService
{
    public const string ReleasesPage = "https://github.com/smold22/FluentCleaner/releases";

    private const string ApiUrl =
        "https://api.github.com/repos/smold22/FluentCleaner/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FCU-UpdateChecker/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<ReleaseInfo> CheckAsync(CancellationToken token = default)
    {
        using var response = await Client.GetAsync(ApiUrl, token);
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var root = document.RootElement;

        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var name = root.TryGetProperty("name", out var title)
            ? title.GetString() ?? tag
            : tag;
        var published = root.TryGetProperty("published_at", out var dateElement) &&
                        DateTimeOffset.TryParse(dateElement.GetString(), out var publishedDate)
            ? publishedDate
            : DateTimeOffset.Now;
        var htmlUrl = root.GetProperty("html_url").GetString() ?? ReleasesPage;

        string? archiveUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var fileName = asset.GetProperty("name").GetString() ?? "";
                if (!fileName.StartsWith("FCU-", StringComparison.OrdinalIgnoreCase) ||
                    !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                archiveUrl = asset.GetProperty("browser_download_url").GetString();
                break;
            }
        }

        var body = root.TryGetProperty("body", out var notes) ? notes.GetString() ?? "" : "";
        return new ReleaseInfo(tag, name, published, htmlUrl, archiveUrl, body);
    }
}
