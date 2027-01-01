using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Noted;

/// <summary>One painted shape or run of text, as geometry in canvas pixels once
/// <see cref="Matrix"/> is applied.</summary>
internal sealed record DrawingPrimitive(Geometry Geometry, Matrix Matrix, Brush? Fill, Pen? Pen, Geometry? Clip);

/// <summary>The primitives of one canvas element and the shadow it casts, if any.</summary>
internal sealed record DrawingExportElement(List<DrawingPrimitive> Primitives, Effect? Shadow);

/// <summary>A text in a drawing with the font size the user has set for it.</summary>
internal sealed record DrawingText(string Text, double FontSize);

/// <summary>Resolution-independent copy of a drawing, always without the grid and the book frame.</summary>
internal sealed record DrawingExportModel(List<DrawingExportElement> Elements, Rect Bounds, Rect? Frame, List<DrawingText> Texts);

/// <summary>The part of the canvas that is exported. Its width always equals the page width.</summary>
internal sealed record DrawingExportRegion(Rect Rect, bool InFrame, double PageWidthMm)
{
    public double PtPerPx => PageWidthMm * DrawingBookScale.PtPerMm / Rect.Width;
}

internal static class DrawingExporter
{
    public const int EbookWidthPx = 1800;
    public const int PrintDpi = 600;
    private const double TrimPadding = 4;

    public static int PrintWidthPx(double pageWidthMm) => (int)Math.Round(pageWidthMm / 25.4 * PrintDpi);

    /// <summary>Framed drawings use the full frame width, so they all share one scale; unused height is
    /// trimmed. Other drawings are centered on the page width at the same scale and only shrunk when
    /// they are too large for the page.</summary>
    public static DrawingExportRegion GetRegion(DrawingExportModel model, double pageWidthMm, double pageHeightMm)
    {
        var pageWidth = DrawingBookScale.MmToPx(pageWidthMm);
        var pageHeight = DrawingBookScale.MmToPx(pageHeightMm);
        var content = Rect.Inflate(model.Bounds, TrimPadding, TrimPadding);

        if (model.Frame is Rect frame)
        {
            var tolerant = Rect.Inflate(frame, 0.5, 0.5);
            if (tolerant.Contains(model.Bounds))
            {
                var top = Math.Max(frame.Top, content.Top);
                var bottom = Math.Min(frame.Bottom, content.Bottom);
                return new DrawingExportRegion(new Rect(frame.X, top, frame.Width, bottom - top), true, pageWidthMm);
            }
        }

        var shrink = Math.Max(1, Math.Max(content.Width / pageWidth, content.Height / pageHeight));
        var width = pageWidth * shrink;
        return new DrawingExportRegion(
            new Rect(content.X + (content.Width - width) / 2, content.Y, width, content.Height), false, pageWidthMm);
    }

    // ---- PNG ----

    /// <param name="minLinePt">Thinner lines are drawn at this thickness; 0 keeps every line as it is.</param>
    public static BitmapSource RenderBitmap(DrawingExportModel model, DrawingExportRegion region, int widthPx, bool gray, double minLinePt = 0)
    {
        var minThickness = minLinePt / region.PtPerPx;
        var rect = region.Rect;
        var scale = widthPx / rect.Width;
        var heightPx = Math.Max(1, (int)Math.Ceiling(rect.Height * scale));

        var content = new ContainerVisual { Transform = new TranslateTransform(-rect.X, -rect.Y) };
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
            dc.DrawRectangle(Brushes.White, null, Rect.Inflate(rect, 2, 2));
        content.Children.Add(background);

        foreach (var element in model.Elements)
        {
            var visual = new DrawingVisual { Effect = element.Shadow };
            using (var dc = visual.RenderOpen())
            {
                foreach (var p in element.Primitives)
                {
                    if (p.Clip != null) dc.PushClip(p.Clip);
                    dc.PushTransform(new MatrixTransform(p.Matrix));
                    dc.DrawGeometry(gray ? ToGray(p.Fill) : p.Fill, PreparePen(p.Pen, gray, minThickness), p.Geometry);
                    dc.Pop();
                    if (p.Clip != null) dc.Pop();
                }
            }
            content.Children.Add(visual);
        }

        var root = new ContainerVisual();
        root.Children.Add(content);
        var bitmap = new RenderTargetBitmap(widthPx, heightPx, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);

        // Opaque pixels, and a resolution that gives the page width when placed in a document.
        var format = gray ? PixelFormats.Gray8 : PixelFormats.Bgr24;
        var converted = new FormatConvertedBitmap(bitmap, format, null, 0);
        var stride = (widthPx * format.BitsPerPixel + 31) / 32 * 4;
        var pixels = new byte[stride * heightPx];
        converted.CopyPixels(pixels, stride, 0);
        var dpi = widthPx / (region.PageWidthMm / 25.4);
        var result = BitmapSource.Create(widthPx, heightPx, dpi, dpi, format, null, pixels, stride);
        result.Freeze();
        return result;
    }

    public static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // ---- Grayscale ----

    /// <summary>Gray with the same perceived brightness as the color.</summary>
    public static Color ToGray(Color c)
    {
        var g = FromLinear(Luminance(ToLinear(c.R), ToLinear(c.G), ToLinear(c.B)));
        return Color.FromArgb(c.A, g, g, g);
    }

    private static double Luminance(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

    private static double ToLinear(byte value)
    {
        var x = value / 255.0;
        return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static byte FromLinear(double y)
    {
        var s = y <= 0.0031308 ? y * 12.92 : 1.055 * Math.Pow(y, 1 / 2.4) - 0.055;
        return (byte)Math.Round(Math.Clamp(s, 0, 1) * 255);
    }

    private static Brush? ToGray(Brush? brush)
    {
        switch (brush)
        {
            case SolidColorBrush solid:
                return new SolidColorBrush(ToGray(solid.Color)) { Opacity = solid.Opacity };
            case GradientBrush gradient:
                var copy = gradient.Clone();
                foreach (var stop in copy.GradientStops)
                    stop.Color = ToGray(stop.Color);
                return copy;
            default:
                return brush;
        }
    }

    private static Pen? PreparePen(Pen? pen, bool gray, double minThickness)
    {
        if (pen is not { Thickness: > 0 }) return pen;
        var copy = pen.Clone();
        if (gray) copy.Brush = ToGray(pen.Brush);
        copy.Thickness = Math.Max(pen.Thickness, minThickness);
        return copy;
    }

    /// <summary>Grayscale copy of an existing image, on white where it is transparent.</summary>
    public static BitmapSource ToGray(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        var source = new byte[width * 4 * height];
        new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0).CopyPixels(source, width * 4, 0);

        var linear = Enumerable.Range(0, 256).Select(v => ToLinear((byte)v)).ToArray();
        var encoded = Enumerable.Range(0, 4096).Select(v => FromLinear(v / 4095.0)).ToArray();
        var stride = (width + 3) / 4 * 4;
        var result = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                var white = 255 - source[i + 3];
                var luminance = Luminance(linear[Math.Min(255, source[i + 2] + white)],
                    linear[Math.Min(255, source[i + 1] + white)], linear[Math.Min(255, source[i] + white)]);
                result[y * stride + x] = encoded[(int)Math.Round(Math.Clamp(luminance, 0, 1) * 4095)];
            }
        }
        var bitmap = BitmapSource.Create(width, height, image.DpiX, image.DpiY, PixelFormats.Gray8, null, result, stride);
        bitmap.Freeze();
        return bitmap;
    }

    // ---- SVG ----

    /// <param name="minLinePt">Thinner lines are drawn at this thickness; 0 keeps every line as it is.</param>
    public static string BuildSvg(DrawingExportModel model, DrawingExportRegion region, string title, bool gray, double minLinePt)
    {
        var rect = region.Rect;
        var minThickness = minLinePt / region.PtPerPx;
        var mmPerPx = region.PageWidthMm / rect.Width;
        var origin = new Matrix(1, 0, 0, 1, -rect.X, -rect.Y);
        var defs = new StringBuilder();
        var body = new StringBuilder();
        var nextId = 1;

        string Paint(string attribute, Brush? brush)
        {
            switch (gray ? ToGray(brush) : brush)
            {
                case SolidColorBrush { Color.A: > 0 } solid:
                    var opacity = solid.Color.A / 255.0 * solid.Opacity;
                    return $" {attribute}=\"{Hex(solid.Color)}\"" + (opacity < 1 ? $" {attribute}-opacity=\"{N(opacity)}\"" : "");
                case LinearGradientBrush gradient:
                    var id = $"g{nextId++}";
                    defs.Append($"<linearGradient id=\"{id}\" x1=\"{N(gradient.StartPoint.X)}\" y1=\"{N(gradient.StartPoint.Y)}\" x2=\"{N(gradient.EndPoint.X)}\" y2=\"{N(gradient.EndPoint.Y)}\">");
                    foreach (var stop in gradient.GradientStops)
                    {
                        defs.Append($"<stop offset=\"{N(stop.Offset)}\" stop-color=\"{Hex(stop.Color)}\"");
                        if (stop.Color.A < 255) defs.Append($" stop-opacity=\"{N(stop.Color.A / 255.0)}\"");
                        defs.Append("/>");
                    }
                    defs.Append("</linearGradient>\n");
                    return $" {attribute}=\"url(#{id})\"";
                default:
                    return $" {attribute}=\"none\"";
            }
        }

        foreach (var p in model.Elements.SelectMany(e => e.Primitives))
        {
            var data = PathData(p.Geometry, p.Matrix * origin, out var evenOdd);
            if (data.Length == 0) continue;

            body.Append("<path");
            if (p.Clip != null)
            {
                var id = $"c{nextId++}";
                defs.Append($"<clipPath id=\"{id}\"><path d=\"{PathData(p.Clip, origin, out _)}\"/></clipPath>\n");
                body.Append($" clip-path=\"url(#{id})\"");
            }
            body.Append(Paint("fill", p.Fill));
            if (evenOdd && p.Fill != null) body.Append(" fill-rule=\"evenodd\"");
            if (p.Pen is { Thickness: > 0 } pen)
            {
                var thickness = Math.Max(pen.Thickness, minThickness);
                body.Append(Paint("stroke", pen.Brush)).Append($" stroke-width=\"{N(thickness)}\"");
                var dashes = pen.DashStyle?.Dashes;
                var dashed = dashes is { Count: > 0 };
                var cap = dashed ? pen.DashCap : pen.StartLineCap;
                if (cap != PenLineCap.Flat)
                    body.Append($" stroke-linecap=\"{(cap == PenLineCap.Square ? "square" : "round")}\"");
                if (pen.LineJoin == PenLineJoin.Miter)
                    body.Append($" stroke-miterlimit=\"{N(pen.MiterLimit)}\"");
                else
                    body.Append($" stroke-linejoin=\"{(pen.LineJoin == PenLineJoin.Round ? "round" : "bevel")}\"");
                if (dashed)
                    body.Append($" stroke-dasharray=\"{string.Join(" ", dashes!.Select(d => N(d * thickness)))}\"");
            }
            body.Append($" d=\"{data}\"/>\n");
        }

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(region.PageWidthMm)}mm\" height=\"{N(rect.Height * mmPerPx)}mm\" viewBox=\"0 0 {N(rect.Width)} {N(rect.Height)}\">\n"
            + $"<title>{SecurityElement.Escape(title)}</title>\n"
            + (defs.Length > 0 ? $"<defs>\n{defs}</defs>\n" : "")
            + body
            + "</svg>\n";
    }

    private static string N(double value)
    {
        var rounded = Math.Round(value, 3);
        return (rounded == 0 ? 0 : rounded).ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>SVG path data with <paramref name="matrix"/> (moves and rotations only) applied.</summary>
    private static string PathData(Geometry geometry, Matrix matrix, out bool evenOdd)
    {
        var path = PathGeometry.CreateFromGeometry(geometry);
        evenOdd = path.FillRule == FillRule.EvenOdd;
        if (path.Transform != null)
            matrix = path.Transform.Value * matrix;
        var angle = Math.Atan2(matrix.M12, matrix.M11) * 180 / Math.PI;

        var sb = new StringBuilder();
        void Points(char command, IEnumerable<Point> points)
        {
            sb.Append(command);
            sb.AppendJoin(' ', points.Select(p => matrix.Transform(p)).Select(p => $"{N(p.X)} {N(p.Y)}"));
        }

        foreach (var figure in path.Figures)
        {
            Points('M', [figure.StartPoint]);
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case LineSegment s: Points('L', [s.Point]); break;
                    case PolyLineSegment s: Points('L', s.Points); break;
                    case BezierSegment s: Points('C', [s.Point1, s.Point2, s.Point3]); break;
                    case PolyBezierSegment s: Points('C', s.Points); break;
                    case QuadraticBezierSegment s: Points('Q', [s.Point1, s.Point2]); break;
                    case PolyQuadraticBezierSegment s: Points('Q', s.Points); break;
                    case ArcSegment s:
                        sb.Append($"A{N(s.Size.Width)} {N(s.Size.Height)} {N(s.RotationAngle + angle)} {(s.IsLargeArc ? 1 : 0)} {(s.SweepDirection == SweepDirection.Clockwise ? 1 : 0)} ");
                        var end = matrix.Transform(s.Point);
                        sb.Append($"{N(end.X)} {N(end.Y)}");
                        break;
                }
            }
            if (figure.IsClosed) sb.Append('Z');
        }
        return sb.ToString();
    }
}

internal sealed partial class DrawingWindow
{
    /// <summary>Creates a window that is never shown and only used with <see cref="CaptureForExport"/>.
    /// The caller must close it.</summary>
    internal static DrawingWindow CreateForExport(IDrawingHost host, string? themeName)
        => new(host, themeName, null, null, headless: true) { ShowInTaskbar = false };

    /// <summary>Loads a saved drawing and copies everything it paints as vectors.</summary>
    internal DrawingExportModel CaptureForExport(DrawingWorkspaceDto workspace)
    {
        SetFrame(false, DefaultFrameOrigin);
        ApplyWorkspace(workspace);

        foreach (var label in _canvas.Children.OfType<System.Windows.Controls.TextBlock>())
        {
            // Arrow labels are tuned for screen pixels; exports are scaled, so use exact metrics.
            TextOptions.SetTextFormattingMode(label, TextFormattingMode.Ideal);
            label.UseLayoutRounding = false;
        }
        LayoutCanvasNow();

        var elements = new List<DrawingExportElement>();
        foreach (UIElement child in _canvas.Children)
        {
            var primitives = new List<DrawingPrimitive>();
            CollectVisual(child, Matrix.Identity, null, primitives);
            if (primitives.Count > 0)
                elements.Add(new DrawingExportElement(primitives, child.Effect));
        }

        var bounds = Rect.Empty;
        foreach (var p in elements.SelectMany(e => e.Primitives))
        {
            var b = Rect.Transform(p.Geometry.GetRenderBounds(p.Pen), p.Matrix);
            if (p.Clip != null) b.Intersect(p.Clip.Bounds);
            bounds.Union(b);
        }

        return new DrawingExportModel(elements, bounds,
            workspace.FrameVisible ? new Rect(new Point(workspace.FrameX, workspace.FrameY), FrameSize) : null,
            workspace.Items.Where(i => !string.IsNullOrWhiteSpace(i.Text)).Select(i => new DrawingText(i.Text, i.FontSize)).ToList());
    }

    private static void CollectVisual(Visual visual, Matrix parent, Geometry? clip, List<DrawingPrimitive> result)
    {
        var offset = VisualTreeHelper.GetOffset(visual);
        var matrix = VisualTreeHelper.GetTransform(visual)?.Value ?? Matrix.Identity;
        matrix.Translate(offset.X, offset.Y);
        matrix.Append(parent);

        clip = CombineClip(clip, VisualTreeHelper.GetClip(visual), matrix);
        if (VisualTreeHelper.GetDrawing(visual) is DrawingGroup drawing)
            CollectDrawing(drawing, matrix, clip, result);
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
        {
            if (VisualTreeHelper.GetChild(visual, i) is Visual child)
                CollectVisual(child, matrix, clip, result);
        }
    }

    private static void CollectDrawing(Drawing drawing, Matrix matrix, Geometry? clip, List<DrawingPrimitive> result)
    {
        switch (drawing)
        {
            case DrawingGroup group:
                if (group.Transform != null)
                    matrix = group.Transform.Value * matrix;
                clip = CombineClip(clip, group.ClipGeometry, matrix);
                foreach (var child in group.Children)
                    CollectDrawing(child, matrix, clip, result);
                break;
            case GeometryDrawing { Geometry: not null } shape:
                Add(shape.Geometry, shape.Brush, shape.Pen);
                break;
            case GlyphRunDrawing { GlyphRun: not null } text:
                Add(text.GlyphRun.BuildGeometry(), text.ForegroundBrush, null);
                break;
        }

        void Add(Geometry geometry, Brush? fill, Pen? pen)
        {
            var bounds = geometry.GetRenderBounds(pen);
            if (bounds.IsEmpty) return;
            var needsClip = clip != null
                && clip.FillContainsWithDetail(new RectangleGeometry(Rect.Transform(bounds, matrix))) != IntersectionDetail.FullyContains;
            result.Add(new DrawingPrimitive(geometry, matrix, fill, pen, needsClip ? clip : null));
        }
    }

    private static Geometry? CombineClip(Geometry? current, Geometry? added, Matrix matrix)
    {
        if (added == null) return current;
        var geometry = added.Clone();
        geometry.Transform = new MatrixTransform((added.Transform?.Value ?? Matrix.Identity) * matrix);
        return current == null ? geometry : Geometry.Combine(current, geometry, GeometryCombineMode.Intersect, null);
    }
}
