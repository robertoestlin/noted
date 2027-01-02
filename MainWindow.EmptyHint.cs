using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Noted.Services;

namespace Noted;

public partial class MainWindow
{
    /// <summary>The list with a gray text over it that is only shown while the list is empty.</summary>
    private static Grid WithEmptyHint(ListBox list, string text)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        var whenEmpty = new DataTrigger { Binding = new Binding(nameof(ItemsControl.HasItems)) { Source = list }, Value = false };
        whenEmpty.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible));
        style.Triggers.Add(whenEmpty);

        var hint = new TextBlock
        {
            Text = text,
            Style = style,
            Foreground = ThemeBrushes.DimGray,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20),
            IsHitTestVisible = false
        };
        var grid = new Grid();
        grid.Children.Add(list);
        grid.Children.Add(hint);
        return grid;
    }
}
