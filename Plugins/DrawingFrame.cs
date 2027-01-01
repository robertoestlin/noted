using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Noted.Services;
using Path = System.IO.Path;

namespace Noted;

/// <summary>Relation between canvas pixels and the printed book page. The scale is fixed, so the page
/// size setting changes how much room the frame gives, never how large text prints: 22 px text is
/// always about 8.5 pt and a 2 px line about 0.78 pt.</summary>
internal static class DrawingBookScale
{
    public const double PxPerMm = 840.0 / 115.0;
    public const double PtPerMm = 72.0 / 25.4;
    public const double PtPerPx = PtPerMm / PxPerMm;

    /// <summary>Smallest text (pt) that is comfortable to read in print.</summary>
    public const double GoodTextPt = 8;
    /// <summary>Text below this size (pt) should never be printed.</summary>
    public const double MinTextPt = 7;
    /// <summary>Thinnest line (pt) that prints reliably.</summary>
    public const double MinLinePt = 0.75;

    public static double MmToPx(double mm) => Math.Round(mm * PxPerMm);
}

/// <summary>Drawing choices remembered per tab, long-term page or documentation page.</summary>
internal sealed class DrawingTabChoices
{
    public bool BookFrame { get; set; }
    public string? ExportFolder { get; set; }
    public DrawingExportFormat Print { get; set; } = new() { On = true, Svg = true, Gray = true };
    public DrawingExportFormat Ebook { get; set; } = new() { On = true, Png = true, Color = true };
    public DrawingExportFormat Custom { get; set; } = new() { Png = true, Color = true };
}

/// <summary>File types and colors chosen for one export target. Both of each can be on.</summary>
internal sealed class DrawingExportFormat
{
    public bool On { get; set; }
    public bool Svg { get; set; }
    public bool Png { get; set; }
    public bool Color { get; set; }
    public bool Gray { get; set; }

    /// <summary>On, but without a file type or color there is nothing to export.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsIncomplete => On && !((Svg || Png) && (Color || Gray));
}

/// <summary>Stores <see cref="DrawingTabChoices"/> keyed by <c>TabDocument.StableTabId</c> in
/// <c>{backupFolder}/drawing-tab-choices.json</c>.</summary>
internal static class DrawingTabChoicesStore
{
    public const string FileName = "drawing-tab-choices.json";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static DrawingTabChoices Get(string backupFolder, string? tabId)
        => !string.IsNullOrEmpty(tabId) && Load(backupFolder).TryGetValue(tabId, out var choices)
            ? choices
            : new DrawingTabChoices();

    public static void Update(string backupFolder, string? tabId, Action<DrawingTabChoices> change)
    {
        if (string.IsNullOrEmpty(tabId)) return;
        try
        {
            var all = Load(backupFolder);
            if (!all.TryGetValue(tabId, out var choices))
                all[tabId] = choices = new DrawingTabChoices();
            change(choices);
            Directory.CreateDirectory(backupFolder);
            File.WriteAllText(Path.Combine(backupFolder, FileName), JsonSerializer.Serialize(all, Options));
        }
        catch
        {
            // A forgotten choice is not worth interrupting the user for.
        }
    }

    private static Dictionary<string, DrawingTabChoices> Load(string backupFolder)
    {
        try
        {
            var path = Path.Combine(backupFolder, FileName);
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, DrawingTabChoices?>>(File.ReadAllText(path));
                if (loaded != null)
                {
                    return loaded.Where(kv => kv.Value != null)
                        .ToDictionary(kv => kv.Key, kv => kv.Value!, StringComparer.OrdinalIgnoreCase);
                }
            }
        }
        catch
        {
            // Unreadable file: start over with defaults.
        }
        return new Dictionary<string, DrawingTabChoices>(StringComparer.OrdinalIgnoreCase);
    }
}

public partial class MainWindow
{
    internal const int DefaultDrawingPageWidthMm = 115;
    internal const int DefaultDrawingPageHeightMm = 160;
    internal const int MinDrawingPageMm = 40;
    internal const int MaxDrawingPageWidthMm = 250;
    internal const int MaxDrawingPageHeightMm = 350;

    private int _drawingPageWidthMm = DefaultDrawingPageWidthMm;
    private int _drawingPageHeightMm = DefaultDrawingPageHeightMm;

    internal int DrawingPageWidthMm => _drawingPageWidthMm;
    internal int DrawingPageHeightMm => _drawingPageHeightMm;

    internal DrawingTabChoices GetDrawingTabChoices(string? tabId)
        => DrawingTabChoicesStore.Get(_backupFolder, tabId);

    internal void UpdateDrawingTabChoices(string? tabId, Action<DrawingTabChoices> change)
        => DrawingTabChoicesStore.Update(_backupFolder, tabId, change);

    internal static int NormalizeDrawingPageMm(int? value, int max, int fallback)
        => value is int mm && mm >= MinDrawingPageMm && mm <= max ? mm : fallback;
}

internal sealed partial class DrawingWindow
{
    private const double FrameTolerance = 0.5;
    private static readonly Point DefaultFrameOrigin = new(50, 50);

    /// <summary>Tab whose frame choice seeds new drawings and is updated by the toggle.</summary>
    private readonly string? _choicesTabId;
    private bool _frameVisible;
    private Point _frameOrigin = DefaultFrameOrigin;
    private ToggleButton? _frameToggle;
    private readonly Dictionary<DrawItem, (int Start, int Count)> _itemVisuals = new();

    private Size FrameSize => new(
        DrawingBookScale.MmToPx(_host.DrawingSettings.PageWidthMm),
        DrawingBookScale.MmToPx(_host.DrawingSettings.PageHeightMm));

    private Rect FrameRect => new(_frameOrigin, FrameSize);

    private ToggleButton BuildFrameToggle()
    {
        _frameToggle = new ToggleButton
        {
            Content = "Book frame",
            ToolTip = "Show how much room there is on the book page (B). "
                + "While it is on, the drawing must fit inside it to be saved.",
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(3),
        };
        _frameToggle.Click += (_, _) => ToggleFrame();
        return _frameToggle;
    }

    /// <summary>User-driven toggle: also becomes the choice for new drawings in this tab.</summary>
    private void ToggleFrame()
    {
        var visible = !_frameVisible;
        if (visible)
            _frameOrigin = ChooseFrameOrigin(ComputePaintedBounds());
        SetFrame(visible, _frameOrigin);
        if (_items.Count > 0)
            _hasUnsavedChanges = true;
        _host.UpdateDrawingTabChoices(_choicesTabId, c => c.BookFrame = visible);
    }

    private void SetFrame(bool visible, Point origin)
    {
        _frameVisible = visible;
        _frameOrigin = origin;
        if (_frameToggle != null)
            _frameToggle.IsChecked = visible;
        UpdateCanvasSizeForViewport();
        Redraw();
    }

    /// <summary>Keeps the default position when the content already fits there, otherwise centers the
    /// frame on the content (without leaving the canvas).</summary>
    private Point ChooseFrameOrigin(Rect content)
    {
        var size = FrameSize;
        if (content.IsEmpty || Contains(new Rect(DefaultFrameOrigin, size), content))
            return DefaultFrameOrigin;

        static double Place(double start, double length, double room)
            => length <= room ? Math.Max(0, Math.Round(start - (room - length) / 2)) : Math.Max(0, Math.Floor(start));
        return new Point(
            Place(content.X, content.Width, size.Width),
            Place(content.Y, content.Height, size.Height));
    }

    private static bool Contains(Rect outer, Rect inner)
        => inner.Left >= outer.Left - FrameTolerance && inner.Top >= outer.Top - FrameTolerance
           && inner.Right <= outer.Right + FrameTolerance && inner.Bottom <= outer.Bottom + FrameTolerance;

    private void LayoutCanvasNow()
    {
        if (_canvas.IsLoaded)
        {
            _canvas.UpdateLayout();
            return;
        }
        var size = new Size(_canvas.Width, _canvas.Height);
        _canvas.Measure(size);
        _canvas.Arrange(new Rect(size));
    }

    /// <summary>What an item really paints: strokes, arrowheads, rotated labels and text that spills
    /// out of its shape. Requires an up-to-date canvas layout.</summary>
    private Rect GetPaintedBounds(DrawItem item)
    {
        var result = Rect.Empty;
        if (!_itemVisuals.TryGetValue(item, out var range))
            return result;
        for (var i = range.Start; i < range.Start + range.Count && i < _canvas.Children.Count; i++)
        {
            var child = _canvas.Children[i];
            var bounds = VisualTreeHelper.GetDescendantBounds(child);
            if (!bounds.IsEmpty)
                result.Union(child.TransformToAncestor(_canvas).TransformBounds(bounds));
        }
        return result;
    }

    private Rect ComputePaintedBounds()
    {
        LayoutCanvasNow();
        var result = Rect.Empty;
        foreach (var item in _items)
            result.Union(GetPaintedBounds(item));
        return result;
    }

    private List<Rect> FindBoundsOutsideFrame()
    {
        LayoutCanvasNow();
        var frame = FrameRect;
        return _items.Select(GetPaintedBounds)
            .Where(b => !b.IsEmpty && !Contains(frame, b))
            .ToList();
    }

    /// <summary>Draws the frame on the overlay, which is never part of the saved image.</summary>
    private void RenderBookFrame()
    {
        if (!_frameVisible) return;

        var outside = FindBoundsOutsideFrame();
        var frame = FrameRect;
        var red = new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F));
        var brush = outside.Count > 0 ? red : new SolidColorBrush(Color.FromRgb(0x5C, 0x6B, 0xC0));

        void Add(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            // Behind selection handles and snap guides.
            _overlay.Children.Insert(0, element);
        }

        // Drawn just outside the usable area so the line itself takes no room.
        Add(new Rectangle
        {
            Width = frame.Width + 2,
            Height = frame.Height + 2,
            Stroke = brush,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 6, 4 },
        }, frame.X - 1, frame.Y - 1);
        Add(new TextBlock
        {
            Text = $"Book page {_host.DrawingSettings.PageWidthMm} × {_host.DrawingSettings.PageHeightMm} mm"
                + (outside.Count > 0 ? " – marked parts are outside" : ""),
            Foreground = brush,
            FontSize = 11,
        }, frame.X, Math.Max(0, frame.Y - 17));

        foreach (var bounds in outside)
        {
            Add(new Rectangle
            {
                Width = bounds.Width + 6,
                Height = bounds.Height + 6,
                Stroke = red,
                StrokeThickness = 2,
                Fill = new SolidColorBrush(Color.FromArgb(0x20, 0xD3, 0x2F, 0x2F)),
            }, bounds.X - 3, bounds.Y - 3);
        }
    }

    /// <summary>Returns <c>true</c> when saving may go ahead. When something is outside the frame the
    /// user can fit the drawing (and review it before saving) or turn the frame off and save.</summary>
    private bool ConfirmInsideFrame()
    {
        if (!_frameVisible || FindBoundsOutsideFrame().Count == 0)
            return true;

        var dlg = new Window
        {
            Title = "Outside the book frame",
            Width = 470,
            SizeToContent = SizeToContent.Height,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
        };
        AppTheme.KeepLight(dlg);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock
        {
            Text = "The drawing can't be saved while parts of it are outside the book frame. "
                + "They are marked in red.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 16),
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var choice = "";
        void AddButton(string text, string result, bool isDefault = false, bool isCancel = false)
        {
            var button = new Button
            {
                Content = text,
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = isDefault,
                IsCancel = isCancel,
            };
            button.Click += (_, _) => { choice = result; dlg.Close(); };
            row.Children.Add(button);
        }
        AddButton("Fit to frame", "fit", isDefault: true);
        AddButton("Turn off frame and save", "off");
        AddButton("Cancel", "", isCancel: true);
        root.Children.Add(row);
        dlg.Content = root;
        dlg.ShowDialog();

        if (choice == "off")
        {
            ToggleFrame();
            return true;
        }
        if (choice == "fit")
        {
            var fits = FitToFrame();
            var smallest = _items.Where(i => !string.IsNullOrWhiteSpace(i.Text))
                .Select(i => i.FontSize).DefaultIfEmpty(double.PositiveInfinity).Min();
            if (!fits)
            {
                MessageBox.Show(this, "The drawing is still too large for the frame. Make some parts smaller and try again.",
                    "Fit to frame", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else if (Math.Round(smallest * DrawingBookScale.PtPerPx, 1) < DrawingBookScale.GoodTextPt)
            {
                MessageBox.Show(this,
                    "The drawing now fits, but some text became too small for print.\n\n"
                    + $"Font size used: {smallest:0.#}\n"
                    + $"Font size needed: {Math.Ceiling(DrawingBookScale.GoodTextPt / DrawingBookScale.PtPerPx):0} or larger\n\n"
                    + "Check the drawing, then save it. Ctrl+Z restores it.",
                    "Fit to frame", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        return false;
    }

    /// <summary>Moves everything inside the frame, shrinking only when it is too large. Line thickness
    /// is kept so lines stay printable. Returns whether everything ended up inside.</summary>
    private bool FitToFrame()
    {
        CommitTextEdit();
        if (_items.Count == 0) return true;
        SnapshotForUndo();

        var frame = FrameRect;
        // Text wrapping and fixed-size arrowheads don't scale exactly, so approach the size in steps.
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var bounds = ComputePaintedBounds();
            if (bounds.IsEmpty) break;
            var factor = Math.Min(1, Math.Min(frame.Width / bounds.Width, frame.Height / bounds.Height));
            if (factor >= 1) break;
            foreach (var item in _items)
                ScaleItem(item, factor * 0.998);
            Redraw();
        }

        var content = ComputePaintedBounds();
        if (!content.IsEmpty)
        {
            static double Shift(double start, double end, double min, double max)
                => start < min ? min - start : end > max ? max - end : 0;
            var dx = Shift(content.Left, content.Right, frame.Left, frame.Right);
            var dy = Shift(content.Top, content.Bottom, frame.Top, frame.Bottom);
            foreach (var item in _items)
                TranslateItem(item, dx, dy);
        }
        UpdatePropertyPanelForSelection();
        Redraw();
        return FindBoundsOutsideFrame().Count == 0;
    }

    private static void ScaleItem(DrawItem item, double factor)
    {
        Point Scale(Point p) => new(p.X * factor, p.Y * factor);
        item.P1 = Scale(item.P1);
        item.P2 = Scale(item.P2);
        for (var i = 0; i < item.RouteBends.Count; i++)
            item.RouteBends[i] = Scale(item.RouteBends[i]);
        for (var i = 0; i < item.Points.Count; i++)
            item.Points[i] = Scale(item.Points[i]);
        item.FontSize *= factor;
        item.CornerRadius *= factor;
        item.ClearanceMargin *= factor;
    }
}
