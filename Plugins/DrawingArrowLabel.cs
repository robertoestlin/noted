using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Noted;

internal sealed partial class DrawingWindow
{
    private static double NormalizeArrowLabelAngleDegrees(double angleDeg)
    {
        while (angleDeg > 90) angleDeg -= 180;
        while (angleDeg < -90) angleDeg += 180;
        return angleDeg;
    }

    /// <summary>Returns the tilt (deg) above which an arrow's label is rendered horizontally in
    /// automatic mode. Per-arrow value (copied from the variant) wins when non-zero; otherwise the
    /// global <c>Settings → Drawing → Arrow label horizontal angle</c> applies.</summary>
    private double GetEffectiveArrowLabelHorizontalThreshold(DrawItem arrow)
    {
        if (arrow.HorizontalLabelAngleDeg > 0)
            return arrow.HorizontalLabelAngleDeg;
        return _host.DrawingSettings.ArrowHorizontalLabelAngleDeg;
    }

    /// <summary>Resolves the actual on-screen angle for an arrow's label from the angle of the line
    /// under it and the arrow's text direction.</summary>
    private double GetArrowLabelDisplayAngle(DrawItem arrow, double pathAngleDeg)
        => arrow.LabelDirection switch
        {
            ArrowLabelDirection.FollowArrow => pathAngleDeg,
            ArrowLabelDirection.Horizontal => 0,
            _ => Math.Abs(pathAngleDeg) > GetEffectiveArrowLabelHorizontalThreshold(arrow) ? 0 : pathAngleDeg,
        };

    private static (Point Midpoint, double AngleDeg, double Length) GetArrowPathMetrics(IReadOnlyList<Point> path)
    {
        var length = PathPolylineLength(path);
        var (mid, angleDeg) = GetPointOnPath(path, length / 2);
        return (mid, angleDeg, length);
    }

    /// <summary>The point <paramref name="distance"/> px along the path, and the label angle of the
    /// line there.</summary>
    private static (Point Point, double AngleDeg) GetPointOnPath(IReadOnlyList<Point> path, double distance)
    {
        var walked = 0.0;
        var result = (path.Count > 0 ? path[0] : default, 0.0);
        for (var i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var d = path[i] - a;
            var segLen = d.Length;
            if (segLen < 0.001)
                continue;

            var t = Math.Clamp((distance - walked) / segLen, 0, 1);
            result = (a + d * t, NormalizeArrowLabelAngleDegrees(Math.Atan2(d.Y, d.X) * 180.0 / Math.PI));
            walked += segLen;
            if (walked >= distance)
                break;
        }
        return result;
    }

    /// <summary>Space between the letters and the end of the line, measured along the line so it looks
    /// the same at every angle.</summary>
    private const double ArrowLabelGap = 6;

    /// <summary>Least space above and below the letters, for lines that pass over them at a low angle.</summary>
    private const double ArrowLabelGapAbove = 3;

    /// <summary>Returns the <em>tight</em> bounds of the arrow label glyphs. The visible TextBlock /
    /// edit TextBox is sized to this so the box's geometric center coincides with the text's
    /// geometric center — which keeps the arrow line passing through the visual middle of the
    /// text instead of dropping toward the baseline (which happened when the box was bigger than
    /// the text and the glyphs sat at the top of the padded box). The clearance buffer used by
    /// <see cref="RenderArrowShaft"/> is added there instead, so the line still stops with a
    /// few pixels of breathing room before touching the glyphs.</summary>
    private static (Size Size, Rect Ink) MeasureArrowLabel(DrawItem arrow, string? text, Visual visual, double maxWidth)
    {
        var dpi = VisualTreeHelper.GetDpi(visual).PixelsPerDip;
        var display = string.IsNullOrEmpty(text) ? " " : text;
        var typeface = new Typeface(arrow.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        FormattedText Format(TextFormattingMode mode) => new(
            display,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            arrow.FontSize,
            Brushes.Black,
            null,
            mode,
            dpi)
        {
            MaxTextWidth = maxWidth,
        };
        var ft = Format(TextFormattingMode.Ideal);
        // Exports use exact letter widths and the screen whole pixels, which are often wider. With room
        // for only one of them, the last letter would wrap out of sight in the other.
        var onScreen = Format(TextFormattingMode.Display);
        var w = Math.Min(maxWidth, Math.Max(Math.Max(ft.Width, onScreen.Width), 8));
        var h = Math.Max(arrow.FontSize, Math.Max(ft.Height, onScreen.Height));
        // The line height includes room for accents and descenders that most labels don't use. The gap
        // in the line follows the letters instead (relative to the center of the label).
        var inkBottom = ft.Height + ft.OverhangAfter;
        var ink = new Rect(-w / 2, inkBottom - ft.Extent - h / 2, w, ft.Extent);
        return (new Size(w, h), ink);
    }

    /// <summary>Wrap width for labels that cross the line instead of running along it, where the
    /// length of the arrow says nothing about the room for text.</summary>
    private const double ArrowLabelCrossingWidth = 240;

    /// <summary>Shaft that always stays visible at each end of a labelled arrow.</summary>
    private const double ArrowLabelMinVisibleEnd = 10;

    /// <param name="Ink">What the letters cover, relative to <paramref name="Center"/> before rotation.</param>
    private readonly record struct ArrowLabelPlacement(Point Center, double AngleDeg, Size Size, Rect Ink);

    /// <summary>Where an arrow's label goes. Position 0.5 is exactly the middle of the path; 0 and 1
    /// are as close to P1 and P2 as the text fits without covering the end or its arrowhead.</summary>
    private ArrowLabelPlacement GetArrowLabelPlacement(DrawItem arrow, string? text, Visual visual, IReadOnlyList<Point> path)
    {
        var length = PathPolylineLength(path);

        ArrowLabelPlacement Layout(Point center, double pathAngleDeg)
        {
            var angleDeg = GetArrowLabelDisplayAngle(arrow, pathAngleDeg);
            var maxWidth = Math.Max(24, length - 24);
            if (Math.Abs(pathAngleDeg - angleDeg) > 30)
                maxWidth = Math.Max(maxWidth, ArrowLabelCrossingWidth);
            var (size, ink) = MeasureArrowLabel(arrow, text, visual, maxWidth);
            return new ArrowLabelPlacement(center, angleDeg, size, ink);
        }

        var distance = length / 2;
        var offset = Math.Clamp(arrow.LabelPosition, 0, 1) * 2 - 1;
        if (offset != 0)
        {
            // How far the gap reaches from the middle of the text, if it sat on the first or last leg.
            var (end, endAngle) = GetPointOnPath(path, offset < 0 ? 0 : length);
            var reach = new Vector(Math.Cos(endAngle * Math.PI / 180), Math.Sin(endAngle * Math.PI / 180)) * 2000;
            TryClipToArrowLabel(end - reach, end + reach, Layout(end, endAngle), out var from, out var to);
            var halfGap = Math.Max(0.5 - from, to - 0.5) * 2 * reach.Length;
            var margin = halfGap + Math.Max(ArrowLabelMinVisibleEnd, ArrowHeadSize(arrow));
            distance += offset * Math.Max(0, length / 2 - margin);
        }

        var (center, lineAngle) = GetPointOnPath(path, distance);
        return Layout(center, lineAngle);
    }

    /// <summary>Bounds of the arrow's label on the canvas, or <see cref="Rect.Empty"/> without text.</summary>
    private Rect GetArrowLabelBounds(DrawItem arrow, IReadOnlyList<Point> path)
    {
        var text = GetArrowLabelText(arrow);
        if (string.IsNullOrEmpty(text) || PathPolylineLength(path) < 8)
            return Rect.Empty;
        var label = GetArrowLabelPlacement(arrow, text, _canvas, path);
        var box = new Rect(-label.Size.Width / 2, -label.Size.Height / 2, label.Size.Width, label.Size.Height);
        var matrix = Matrix.Identity;
        matrix.Rotate(label.AngleDeg);
        matrix.Translate(label.Center.X, label.Center.Y);
        return Rect.Transform(box, matrix);
    }

    private static void LayoutArrowLabelElement(FrameworkElement element, ArrowLabelPlacement label)
    {
        var (center, angleDeg, size, _) = label;
        // Use Display formatting + ClearType so small label text stays crisp instead of falling
        // back to WPF's animation-friendly (but blurry at small sizes) Ideal text path.
        TextOptions.SetTextFormattingMode(element, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(element, TextRenderingMode.ClearType);
        // Round size up to even pixels and round the canvas position to integers so the label
        // doesn't land on a half-pixel — half-pixel positioning is the other major source of
        // fuzziness for text on a horizontal arrow.
        var w = Math.Ceiling(size.Width);
        if (w % 2 != 0) w += 1;
        var h = Math.Ceiling(size.Height);
        if (h % 2 != 0) h += 1;
        element.Width = w;
        element.Height = h;
        element.UseLayoutRounding = true;
        Canvas.SetLeft(element, Math.Round(center.X - w / 2));
        Canvas.SetTop(element, Math.Round(center.Y - h / 2));
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        // Skip the rotate transform entirely when the label is effectively horizontal so WPF can
        // use the pixel-snapped text path. Rotated labels can't be perfectly pixel-aligned but
        // Display + ClearType above still gives the best available quality.
        element.RenderTransform = Math.Abs(angleDeg) < 0.05
            ? Transform.Identity
            : new RotateTransform(angleDeg);
    }

    private string? GetArrowLabelText(DrawItem arrow)
    {
        if (ReferenceEquals(arrow, _editingItem) && _activeEditor is TextBox box)
            return box.Text;
        return arrow.Text;
    }

    private static void AddArrowLineSegment(Canvas surface, DrawItem it, Point a, Point b)
    {
        var line = new System.Windows.Shapes.Line
        {
            X1 = a.X,
            Y1 = a.Y,
            X2 = b.X,
            Y2 = b.Y,
            Stroke = it.Stroke,
            StrokeThickness = it.StrokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false,
        };
        if (it.IsDashed)
        {
            // DashArray units are multiples of the stroke thickness, so the dash pattern stays
            // visually consistent across the arrow's thickness range. Round-capped dashes match
            // the line style used by the loose Line tool.
            line.StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 3 };
            line.StrokeDashCap = PenLineCap.Round;
        }
        surface.Children.Add(line);
    }

    /// <summary>Draws the line, leaving out the parts that run behind the label.</summary>
    private void RenderArrowShaft(DrawItem it, Canvas surface)
    {
        var path = GetArrowPathPoints(it);
        var length = PathPolylineLength(path);
        var text = GetArrowLabelText(it);
        ArrowLabelPlacement? label = string.IsNullOrEmpty(text) || length < 8
            ? null
            : GetArrowLabelPlacement(it, text, surface, path);

        var walked = 0.0;
        for (var i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            if (PointsNearlyEqual(a, b))
                continue;

            var segLen = (b - a).Length;
            if (label is { } l && TryClipToArrowLabel(a, b, l, out var from, out var to))
            {
                // Keep a bit of line at both ends of the arrow, however short it is.
                from = Math.Max(from * segLen, ArrowLabelMinVisibleEnd - walked);
                to = Math.Min(to * segLen, length - ArrowLabelMinVisibleEnd - walked);
                if (to > from)
                {
                    var dir = (b - a) / segLen;
                    if (from > 0.5)
                        AddArrowLineSegment(surface, it, a, a + dir * from);
                    if (to < segLen - 0.5)
                        AddArrowLineSegment(surface, it, a + dir * to, b);
                    walked += segLen;
                    continue;
                }
            }
            AddArrowLineSegment(surface, it, a, b);
            walked += segLen;
        }
    }

    /// <summary>Finds the part of a→b (as fractions 0–1) that has to be hidden to keep the line clear of
    /// the letters. Clipping every segment, not just the one under the label, also keeps the line clear
    /// of text that sits next to a bend.</summary>
    private static bool TryClipToArrowLabel(Point a, Point b, ArrowLabelPlacement label, out double from, out double to)
    {
        var matrix = Matrix.Identity;
        matrix.Translate(-label.Center.X, -label.Center.Y);
        matrix.Rotate(-label.AngleDeg);
        a = matrix.Transform(a);
        b = matrix.Transform(b);

        var near = label.Ink;
        near.Inflate(ArrowLabelGap, ArrowLabelGapAbove);
        if (!TryClipToRect(a, b, near, out from, out to))
            return false;
        if (TryClipToRect(a, b, label.Ink, out var inkFrom, out var inkTo))
        {
            var gap = ArrowLabelGap / (b - a).Length;
            from = Math.Max(0, Math.Min(from, inkFrom - gap));
            to = Math.Min(1, Math.Max(to, inkTo + gap));
        }
        return true;
    }

    private static bool TryClipToRect(Point a, Point b, Rect rect, out double from, out double to)
    {
        double min = 0, max = 1;
        bool Clip(double origin, double delta, double low, double high)
        {
            if (Math.Abs(delta) < 1e-9)
                return origin > low && origin < high;
            var t0 = (low - origin) / delta;
            var t1 = (high - origin) / delta;
            min = Math.Max(min, Math.Min(t0, t1));
            max = Math.Min(max, Math.Max(t0, t1));
            return max > min;
        }

        var hit = Clip(a.X, b.X - a.X, rect.Left, rect.Right) && Clip(a.Y, b.Y - a.Y, rect.Top, rect.Bottom);
        from = min;
        to = max;
        return hit;
    }

    private void RenderArrowLabel(DrawItem it, Canvas surface)
    {
        // Skip the rendered TextBlock while this arrow is being edited; the live edit TextBox is
        // already on the canvas at the same position. Drawing both produces a visible "double"
        // because WPF's TextBlock and TextBox don't render glyphs at byte-identical positions
        // inside an identically-sized box. Other shape kinds (rect / ellipse / diamond) use the
        // same skip in RenderItem. The shaft-gap calculation still runs (it consults
        // GetArrowLabelText, which returns the in-progress editor text) so the line stays hidden
        // behind the TextBox as the user types.
        if (ReferenceEquals(it, _editingItem))
            return;

        var text = GetArrowLabelText(it);
        if (string.IsNullOrEmpty(text))
            return;

        var path = GetArrowPathPoints(it);
        if (PathPolylineLength(path) < 8)
            return;

        var tb = new TextBlock
        {
            Text = text,
            FontSize = it.FontSize,
            FontFamily = it.FontFamily,
            Foreground = it.TextColor,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(0),
            IsHitTestVisible = false,
        };
        // Same placement as RenderArrowShaft uses, so the gap in the line always matches the text.
        LayoutArrowLabelElement(tb, GetArrowLabelPlacement(it, text, surface, path));
        surface.Children.Add(tb);
    }
}
