using Microsoft.UI.Xaml;
using BCU.WinUI.Localization;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Settings;

/// <summary>
/// Блок «Внешний вид» в точности по Fluent Cleaner: тема, фон окна и язык.
/// Все подписи на русском языке, переключатели применяются сразу.
/// </summary>
public sealed partial class AppearanceSettingsView : UserControl
{
    private bool _ready;

    public AppearanceSettingsView()
    {
        InitializeComponent();
        ReloadSettings();
        _ready = true;
    }

    public void ReloadSettings()
    {
        var settings = App.State.Settings.Current;
        ThemeCombo.SelectedIndex = settings.Theme switch
        {
            "light" => 1,
            "dark" => 2,
            _ => 0
        };
        BackdropCombo.SelectedIndex = settings.Backdrop switch
        {
            "micaalt" => 1,
            "acrylic" => 2,
            _ => 0
        };
        LanguageCombo.SelectedIndex = settings.Language switch { "ru" => 1, "en" => 2, _ => 0 };
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var theme = ThemeCombo.SelectedIndex switch
        {
            1 => "light",
            2 => "dark",
            _ => "system"
        };
        App.State.Settings.Current.Theme = theme;
        App.State.SaveSettings();
        App.ApplyTheme(theme);
    }

    private void BackdropCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var backdrop = BackdropCombo.SelectedIndex switch
        {
            1 => "micaalt",
            2 => "acrylic",
            _ => "mica"
        };
        App.State.Settings.Current.Backdrop = backdrop;
        App.State.SaveSettings();
        App.ApplyBackdrop(backdrop);
    }

    private async void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var language = (LanguageCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "system";
        App.State.Settings.Current.Language = language;
        App.State.SaveSettings();

        var dialog = new ContentDialog
        {
            Title = Loc.Get("LC236909F"),
            Content = Loc.Get("L65224F5E"),
            PrimaryButtonText = Loc.Get("LB643075D"),
            CloseButtonText = Loc.Get("LFD042C9A"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                {
                    UseShellExecute = true,
                    WorkingDirectory = AppContext.BaseDirectory
                });
                Application.Current.Exit();
            }
            catch { /* перезапуск не обязателен для работы приложения */ }
        }
    }
}
