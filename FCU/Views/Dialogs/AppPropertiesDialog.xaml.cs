using System.Diagnostics;
using BCU.WinUI.Localization;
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
            FileInfoText.Text = Loc.Get("L71ED4800");
            CertificateText.Text = Loc.Get("L774661E0");
            return;
        }

        try
        {
            var file = FileVersionInfo.GetVersionInfo(path);
            FileInfoText.Text = Loc.Format("LA2344AF8", path, file.FileDescription, file.FileVersion);
        }
        catch (Exception ex)
        {
            FileInfoText.Text = Loc.Format("L9A7EE184", path, ex.Message);
        }

        try
        {
#pragma warning disable SYSLIB0057 // API is obsolete in .NET 10, but still the simplest signed-file reader
            using var certificate = X509Certificate2.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            CertificateText.Text = Loc.Format("LE1F06FEC", certificate.Subject) +
                                   Loc.Format("L5635A63C", certificate.Issuer);
        }
        catch
        {
            CertificateText.Text = Loc.Get("LBA891950");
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
            SuggestedFileName = Loc.Format("LB53BF3B6", Sanitize(App.Name))
        };
        picker.FileTypeChoices.Add(Loc.Get("L6E4A3290"), [".txt"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(BCU.WinUI.App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var report = string.Join("\n",
                Loc.Format("LF2241B90", App.Name),
                Loc.Format("L5635A63C", App.Publisher),
                Loc.Format("L44BBD879", App.Version),
                Loc.Format("LD3D5AAA0", App.InstallDate),
                Loc.Format("LB45AC4CF", App.SizeText),
                Loc.Format("LEF7BF567", App.ArchitectureText),
                Loc.Format("L55EE74D9", App.InstallLocation),
                Loc.Format("LA23712AE", App.UninstallString),
                Loc.Format("L17F050DE", App.QuietUninstallString),
                Loc.Format("L1BD6AA2F", App.RegistryPath),
                Loc.Format("LE3ECA4C5", App.Comment),
                Loc.Format("L96025BBE", FileInfoText.Text),
                Loc.Format("LE352806B", CertificateText.Text));
            await FileIO.WriteTextAsync(file, report);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await new ContentDialog
            {
                Title = Loc.Get("L9116A68E"),
                Content = ex.Message,
                CloseButtonText = Loc.Get("L4AE50D30"),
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
