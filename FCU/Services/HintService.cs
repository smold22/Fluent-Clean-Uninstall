using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Services;

/// <summary>Управление подсказками (InfoBar): запоминает закрытые пользователем.</summary>
public static class HintService
{
    public static void Bind(InfoBar bar, string key)
    {
        if (bar is null || string.IsNullOrWhiteSpace(key)) return;

        var dismissed = App.State.Settings.Current.DismissedHints ??= [];
        bar.IsOpen = !dismissed.Contains(key, StringComparer.OrdinalIgnoreCase);
        bar.Tag = key;
        bar.CloseButtonClick -= OnClose;
        bar.CloseButtonClick += OnClose;
    }

    private static void OnClose(InfoBar sender, object args)
    {
        var key = sender.Tag as string;
        if (string.IsNullOrWhiteSpace(key)) return;

        var settings = App.State.Settings.Current;
        settings.DismissedHints ??= [];
        if (!settings.DismissedHints.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            settings.DismissedHints.Add(key);
            App.State.SaveSettings();
        }

        sender.IsOpen = false;
    }
}
