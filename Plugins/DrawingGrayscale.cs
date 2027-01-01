using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace Noted;

internal sealed partial class DrawingWindow
{
    private bool _grayscale;
    private ToggleButton? _grayscaleToggle;

    private ToggleButton BuildGrayscaleToggle()
    {
        _grayscaleToggle = new ToggleButton
        {
            Content = "Grayscale",
            ToolTip = "Show the drawing in gray, as in a book without color (M). The colors are kept.",
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(3),
        };
        _grayscaleToggle.Click += (_, _) => ToggleGrayscale();
        return _grayscaleToggle;
    }

    private void ToggleGrayscale()
    {
        SetGrayscale(!_grayscale);
        if (_items.Count > 0)
            _hasUnsavedChanges = true;
    }

    internal void SetGrayscale(bool on)
    {
        if (_grayscaleToggle != null)
            _grayscaleToggle.IsChecked = on;
        if (_grayscale == on) return;
        _grayscale = on;
        Redraw();
    }

    /// <summary>Recolors what is painted, never the items, with the same gray as the export.</summary>
    private static void ShowInGrayscale(UIElementCollection visuals)
    {
        foreach (var visual in visuals)
        {
            switch (visual)
            {
                case Shape shape:
                    shape.Fill = DrawingExporter.ToGray(shape.Fill);
                    shape.Stroke = DrawingExporter.ToGray(shape.Stroke);
                    break;
                case TextBlock text:
                    text.Foreground = DrawingExporter.ToGray(text.Foreground);
                    text.Background = DrawingExporter.ToGray(text.Background);
                    break;
            }
        }
    }
}
