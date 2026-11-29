using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace BCU.WinUI.Views.Dialogs;

public sealed partial class AppPropertiesDialog : ContentDialog
{
    public InstalledApp App { get; }

    public AppPropertiesDialog(InstalledApp app)
    {
        App = app;
        InitializeComponent();
        LoadFileInfo();
    }

    private void LoadFileInfo()
    {
        var path = UninstallerPath();
        if (!File.Exists(path))
        {
            FileInfoText.Text = "Файл деинсталлятора не найден — команда может ссылаться на MSI, Store или внешнюю службу.";
            CertificateText.Text = "Сертификат недоступен.";
            return;
        }

        try
        {
            var file = FileVersionInfo.GetVersionInfo(path);
            FileInfoText.Text = $"Файл: {path}\nОписание: {file.FileDescription}\nВерсия файла: {file.FileVersion}";
        }
        catch (Exception ex)
        {
            FileInfoText.Text = $"Файл: {path}\nСведения недоступны: {ex.Message}";
        }

        try
        {
#pragma warning disable SYSLIB0057 // API is obsolete in .NET 10, but still the simplest signed-file reader
            using var certificate = X509Certificate2.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            CertificateText.Text = $"Сертификат: {certificate.Subject}\n" +
                                   $"Издатель: {certificate.Issuer}";
        }
        catch
        {
            CertificateText.Text = "Сертификат подписи не найден или недействителен.";
        }
    }

    private string UninstallerPath()
    {
        var command = App.UninstallString.Trim();
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : command;
        }
        var split = command.IndexOf(' ');
        return split < 0 ? command : command[..split];
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(App.InstallLocation) || !Directory.Exists(App.InstallLocation)) return;
        try
        {
            await Launcher.LaunchFolderPathAsync(App.InstallLocation);
        }
        catch { /* folder may have been removed by the uninstaller */ }
    }

    private void CopyCommand_Click(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(string.IsNullOrWhiteSpace(App.QuietUninstallString)
            ? App.UninstallString
            : App.QuietUninstallString);
        Clipboard.SetContent(package);
    }

    private void OpenRegistry_Click(object sender, RoutedEventArgs e)
    {
        var path = App.RegistryPath;
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!path.Contains('\\', StringComparison.Ordinal)) return;

        var hive = path.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase) ? "HKCU" : "HKLM";
        var key = path.StartsWith("HK", StringComparison.OrdinalIgnoreCase) ? path : $"{hive}\\{path}";
        try
        {
            Process.Start(new ProcessStartInfo("regedit.exe", $@"/regedit64 ""{key}""")
            {
                UseShellExecute = true
            });
        }
        catch { /* registry editor might be disabled by policy */ }
    }

    private async void SaveReport_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"отчёт-{Sanitize(App.Name)}"
        };
        picker.FileTypeChoices.Add("Текстовый файл", [".txt"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(BCU.WinUI.App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var report = string.Join("\n",
                $"Программа: {App.Name}",
                $"Издатель: {App.Publisher}",
                $"Версия: {App.Version}",
                $"Дата установки: {App.InstallDate}",
                $"Размер: {App.SizeText}",
                $"Разрядность: {App.ArchitectureText}",
                $"Папка установки: {App.InstallLocation}",
                $"Команда удаления: {App.UninstallString}",
                $"Тихая команда: {App.QuietUninstallString}",
                $"Раздел реестра: {App.RegistryPath}",
                $"Заметка: {App.Comment}",
                $"Файл: {FileInfoText.Text}",
                $"Сертификат: {CertificateText.Text}");
            await FileIO.WriteTextAsync(file, report);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await new ContentDialog
            {
                Title = "Ошибка сохранения отчёта",
                Content = ex.Message,
                CloseButtonText = "Закрыть",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            }.ShowAsync();
        }
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(value.Where(c => !invalid.Contains(c)).Take(60).ToArray());
    }
}
