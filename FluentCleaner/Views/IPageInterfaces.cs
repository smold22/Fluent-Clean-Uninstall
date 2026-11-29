using Microsoft.UI.Xaml.Controls;

namespace FluentCleaner.Views;

/// <summary>Pages that support the global TitleBar search box implement this.</summary>
public interface ISearchablePage
{
    void OnSearch(string text);
}

/// <summary>
/// Pages with their own actions implement this; they appear at the top of the app menu
/// (the ∨ beside the plus) whenever the page is the one in front.
/// </summary>
public interface IPageActions
{
    void BuildActions(MenuFlyout flyout);
}

/// <summary>
/// Pages that can reload their content. Refresh in the app menu and F5 call this.
/// </summary>
public interface IRefreshablePage
{
    void Refresh();
}

public static class MenuFlyoutExtensions
{
    // Segoe Fluent Icons glyphs shared by the select/none/defaults menu items.
    public const string SelectAllGlyph = "\uE8B3";      // SelectAll
    public const string SelectNoneGlyph = "\uE8E6";     // ClearSelection
    public const string SelectDefaultsGlyph = "\uE7A7"; // Undo - restore the saved defaults
    public const string RefreshGlyph = "\uE72C";        // Refresh

    public static void AddItem(this MenuFlyout flyout, string label, Action action, string? glyph = null)
    {
        var item = new MenuFlyoutItem { Text = label };
        if (glyph is not null)
            item.Icon = new FontIcon { Glyph = glyph };
        item.Click += (_, _) => action();
        flyout.Items.Add(item);
    }
}