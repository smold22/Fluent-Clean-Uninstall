using System.Net.Http;
using System.Text.Json;

namespace BCU.WinUI.Services;

public sealed record ReleaseInfo(
    string Tag,
    string Name,
    DateTimeOffset Published,
    string HtmlUrl,
    string? SetupUrl,
    string? ArchiveUrl,
    string Body);

/// <summary>
/// Проверка последнего выпуска этого репозитория через GitHub Releases API.
/// Обновление устанавливается exe-установщиком; zip остаётся портативной альтернативой.
/// </summary>
public static class UpdateService
{
    public const string ReleasesPage = "https://github.com/smold22/Fluent-Clean-Uninstall/releases";

    private const string ApiUrl =
        "https://api.github.com/repos/smold22/Fluent-Clean-Uninstall/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FCU-UpdateChecker/1.1");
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

        string? setupUrl = null;
        string? archiveUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var fileName = asset.GetProperty("name").GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString();
                if (url is null) continue;

                if (setupUrl is null &&
                    fileName.StartsWith("FCU-Setup-", StringComparison.OrdinalIgnoreCase) &&
                    fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    setupUrl = url;
                }
                else if (archiveUrl is null &&
                         fileName.StartsWith("FCU-", StringComparison.OrdinalIgnoreCase) &&
                         fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    archiveUrl = url;
                }
            }
        }

        var body = root.TryGetProperty("body", out var notes) ? notes.GetString() ?? "" : "";
        return new ReleaseInfo(tag, name, published, htmlUrl, setupUrl, archiveUrl, body);
    }

    /// <summary>Скачивает установщик во временную папку и сообщает о прогрессе.</summary>
    public static async Task<string> DownloadSetupAsync(
        string url, IProgress<double>? progress = null, CancellationToken token = default)
    {
        var directory = Path.Combine(Path.GetTempPath(), "FCU", "Updates");
        Directory.CreateDirectory(directory);

        var fileName = Path.GetFileName(new Uri(url).LocalPath);
        if (string.IsNullOrWhiteSpace(fileName)) fileName = "FCU-Setup.exe";
        var path = Path.Combine(directory, fileName);

        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? 0;
        await using var source = await response.Content.ReadAsStreamAsync(token);
        await using var target = File.Create(path);

        var buffer = new byte[81920];
        long downloaded = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, token)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), token);
            downloaded += read;
            if (total > 0) progress?.Report(Math.Min(100.0, downloaded * 100.0 / total));
        }

        progress?.Report(100);
        return path;
    }
}
