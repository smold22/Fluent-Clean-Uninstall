using System.Reflection;
using System.Runtime.InteropServices;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Pages;

public sealed partial class AboutPage : Page
{
    private readonly string _version;

    public AboutPage()
    {
        InitializeComponent();
        _version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "6.3";
        VersionText.Text = $"Версия {_version} • {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()} • Windows";
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "Проверка обновлений…";
        ReleaseLink.Visibility = Visibility.Collapsed;
        DownloadLink.Visibility = Visibility.Collapsed;

        try
        {
            var release = await UpdateService.CheckAsync();
            UpdateStatusText.Text =
                $"Последний официальный выпуск: {release.Name} ({release.Tag}) от {release.Published:dd.MM.yyyy}. " +
                $"Текущая сборка FCU: {_version}.";

            ReleaseLink.NavigateUri = new Uri(release.HtmlUrl);
            ReleaseLink.Visibility = Visibility.Visible;

            if (release.ArchiveUrl is not null)
            {
                DownloadLink.NavigateUri = new Uri(release.ArchiveUrl);
                DownloadLink.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"Не удалось проверить обновления: {ex.Message}";
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }
}
