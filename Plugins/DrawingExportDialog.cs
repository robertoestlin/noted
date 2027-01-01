using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Ookii.Dialogs.Wpf;
using Noted.Services;
using Path = System.IO.Path;

namespace Noted;

/// <summary>A drawing found in a tab. <see cref="Workspace"/> is <c>null</c> when only the image exists.</summary>
internal sealed class DrawingExportItem
{
    /// <summary>Position in the document (from 1), which also numbers the exported file.</summary>
    public required int Number { get; init; }
    public required string BaseName { get; init; }
    public DrawingWorkspaceDto? Workspace { get; init; }
    public byte[]? ImageBytes { get; init; }
    public DrawingExportModel? Model { get; set; }

    public string Name => $"{BaseName}-{Number:00}";
    public bool CanExport => Model != null || ImageBytes != null;
}

/// <summary>Turns the chosen items and formats into files.</summary>
internal static class DrawingExportPlan
{
    public sealed record Output(string RelativePath, Func<byte[]> Build);

    public static List<Output> Build(IEnumerable<DrawingExportItem> items, DrawingTabChoices choices, double pageWidthMm, double pageHeightMm)
    {
        var printWidthPx = DrawingExporter.PrintWidthPx(pageWidthMm);
        var outputs = new List<Output>();
        foreach (var item in items.Where(i => i.CanExport))
        {
            Add(item, "print", choices.Print, printWidthPx, DrawingBookScale.MinLinePt);
            Add(item, "ebook", choices.Ebook, DrawingExporter.EbookWidthPx, 0);
            Add(item, "custom", choices.Custom, DrawingExporter.EbookWidthPx, 0);
        }
        return outputs;

        void Add(DrawingExportItem item, string folder, DrawingExportFormat format, int widthPx, double minLinePt)
        {
            if (!format.On || format.IsIncomplete) return;
            foreach (var gray in new[] { false, true })
            {
                if (!(gray ? format.Gray : format.Color)) continue;
                var path = Path.Combine(folder, item.Name + (gray ? "-gray" : ""));
                if (item.Model is not { } model)
                {
                    // Only the image exists, so PNG is the only possible type.
                    outputs.Add(new Output(path + ".png", () => gray
                        ? DrawingExporter.EncodePng(DrawingExporter.ToGray(LoadImage(item.ImageBytes!)))
                        : item.ImageBytes!));
                    continue;
                }
                var region = DrawingExporter.GetRegion(model, pageWidthMm, pageHeightMm);
                if (format.Svg)
                {
                    outputs.Add(new Output(path + ".svg", () => new UTF8Encoding(false).GetBytes(
                        DrawingExporter.BuildSvg(model, region, item.Name, gray, minLinePt))));
                }
                if (format.Png)
                {
                    outputs.Add(new Output(path + ".png", () => DrawingExporter.EncodePng(
                        DrawingExporter.RenderBitmap(model, region, widthPx, gray, minLinePt))));
                }
            }
        }
    }

    public static BitmapSource LoadImage(byte[] bytes)
        => BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

    /// <summary>Notes shown next to a drawing, and whether any of them needs attention.</summary>
    public static (string Text, bool Warning) Describe(DrawingExportItem item, DrawingTabChoices choices, double pageWidthMm, double pageHeightMm)
    {
        if (item.Model == null)
        {
            return item.ImageBytes == null
                ? ("The drawing's files are missing, so it can't be exported.", true)
                : ("No drawing data, so only PNG is possible, in its original size.", true);
        }

        var region = DrawingExporter.GetRegion(item.Model, pageWidthMm, pageHeightMm);
        var notes = DescribeModel(item.Model, region, choices.Print.On, choices.Ebook.On);
        return (string.Join("\n", notes.Select(n => n.Text)), notes.Any(n => n.Warning));
    }

    /// <param name="print">Whether the text has to be readable in print.</param>
    /// <param name="ebook">Whether the text has to be readable on a phone.</param>
    public static List<(string Text, bool Warning)> DescribeModel(DrawingExportModel model, DrawingExportRegion region, bool print, bool ebook)
    {
        var notes = new List<(string Text, bool Warning)>();
        if (model.Frame == null)
            notes.Add(("No frame.", false));
        else if (!region.InFrame)
            notes.Add(("No longer fits the book frame, so it is scaled to fit the page.", true));

        var text = DescribeText(model.Texts, region, print, ebook);
        if (text.Text.Length > 0)
            notes.Add(text);
        return notes;
    }

    /// <summary>Compares font sizes as the user sees them in the drawing with what the chosen formats
    /// need, and names the texts that have to change.</summary>
    private static (string Text, bool Warning) DescribeText(List<DrawingText> texts, DrawingExportRegion region, bool print, bool ebook)
    {
        if (texts.Count == 0)
            return ("", false);

        // The e-book limit is the same relative size as 8 pt on the standard page: 44 of 1,800 px.
        var printSize = DrawingBookScale.GoodTextPt / region.PtPerPx;
        var phoneSize = 44 * region.Rect.Width / DrawingExporter.EbookWidthPx;
        var smallest = texts.Min(t => t.FontSize);
        // Differences that disappear when rounded to 0.1 pt are not worth a warning.
        var badPrint = print && Math.Round(smallest * region.PtPerPx, 1) < DrawingBookScale.GoodTextPt;
        var badPhone = ebook && smallest < phoneSize;
        if (!badPrint && !badPhone)
            return ($"Smallest font size: {smallest:0.#}. OK.", false);

        var needed = Math.Ceiling(Math.Max(badPrint ? printSize : 0, badPhone ? phoneSize : 0));
        var small = texts.Where(t => t.FontSize < needed).OrderBy(t => t.FontSize).ToList();
        var largest = small[^1].FontSize;
        var used = $"{smallest:0.#}" + (largest - smallest >= 0.05 ? $"–{largest:0.#}" : "");
        var names = small.Select(t => Shorten(t.Text)).Distinct().ToList();
        var listed = string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" and {names.Count - 3} more" : "");

        var headline = badPrint
            ? (smallest * region.PtPerPx < DrawingBookScale.MinTextPt ? "Text is too small for print" : "Text is a bit small for print")
                + (badPhone ? " and phones." : ".")
            : "Text is too small for phones.";
        var advice = $"Font size needed: {needed:0} or larger";
        // When the whole drawing is shrunk to fit the page, making it smaller helps as well.
        if (region.PtPerPx < DrawingBookScale.PtPerPx * 0.995)
            advice += ", or make the drawing smaller";
        return ($"{headline}\nFont size used: {used} ({listed})\n{advice}", true);
    }

    private static string Shorten(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return "“" + (line.Length > 20 ? line[..19].TrimEnd() + "…" : line) + "”";
    }

    public static string SafeFileName(string? name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string((name ?? "").Trim().Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray())
            .Trim('-', '.');
        if (safe.Length > 60) safe = safe[..60].TrimEnd('-', '.');
        return safe.Length == 0 ? "drawing" : safe;
    }
}

public partial class MainWindow
{
    private void ShowExportDrawingsDialog(TextEditor editor)
    {
        var doc = FindEditorDocAcrossModes(editor);
        if (doc == null || editor.Document == null)
            return;

        var fileNames = new List<string>();
        foreach (var line in editor.Document.Lines)
        {
            if (TryGetInlineImageMarker(editor.Document.GetText(line.Offset, line.Length), out var marker)
                && IsDrawingFileName(marker.FileName)
                && !fileNames.Contains(marker.FileName, StringComparer.OrdinalIgnoreCase))
            {
                fileNames.Add(marker.FileName);
            }
        }

        var baseName = DrawingExportPlan.SafeFileName(doc.Header);
        var items = fileNames.Select((fileName, i) => new DrawingExportItem
        {
            Number = i + 1,
            BaseName = baseName,
            Workspace = TryLoadDrawingWorkspace(editor, fileName),
            ImageBytes = TryReadDrawingImage(editor, fileName),
        }).ToList();

        // One hidden window renders all drawings; it has to be closed or it would keep the app alive.
        var renderer = DrawingWindow.CreateForExport(this, _lastDrawingThemeName);
        try
        {
            foreach (var item in items.Where(i => i.Workspace != null))
            {
                try
                {
                    var model = renderer.CaptureForExport(item.Workspace!);
                    if (!model.Bounds.IsEmpty) item.Model = model;
                }
                catch (Exception ex)
                {
                    AppendAppLog($"Export drawings: could not read {item.Name}: {ex.Message}");
                }
            }
        }
        finally
        {
            renderer.Close();
        }

        new DrawingExportWindow(this, doc.Header, doc.StableTabId, baseName, items) { Owner = this }.ShowDialog();
    }

    private byte[]? TryReadDrawingImage(TextEditor editor, string fileName)
    {
        try
        {
            if (TryGetDocPackageIdForEditor(editor, out var packageId))
                return _documentationService.TryReadImage(_backupFolder, packageId, fileName);
            var path = Path.Combine(GetBackupImagesFolderPath(), fileName);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch
        {
            return null;
        }
    }
}

internal sealed class DrawingExportWindow : Window
{
    private const double TextColumnWidth = 320;
    /// <summary>Rendered size of the previews; they are scaled down to the room in the window.</summary>
    private const int PreviewWidthPx = 1100;

    private sealed class Row
    {
        public required DrawingExportItem Item { get; init; }
        public required CheckBox Check { get; init; }
        public required Image Color { get; init; }
        public required Image Gray { get; init; }
        public required TextBlock Status { get; init; }
    }

    private sealed record FormatRow(string Name, CheckBox On, CheckBox Svg, CheckBox Png, CheckBox Color, CheckBox Gray)
    {
        public DrawingExportFormat Read() => new()
        {
            On = On.IsChecked == true,
            Svg = Svg.IsChecked == true,
            Png = Png.IsChecked == true,
            Color = Color.IsChecked == true,
            Gray = Gray.IsChecked == true,
        };
    }

    private readonly MainWindow _host;
    private readonly string _tabId;
    private readonly string _suggestedFolder;
    private readonly List<Row> _rows = new();
    private readonly CheckBox _selectAll;
    private readonly FormatRow _print, _ebook, _custom;
    private readonly TextBlock _summary;
    private readonly TextBox _folder;
    private readonly Button _export;
    private bool _updating;

    public DrawingExportWindow(MainWindow host, string tabName, string tabId, string baseName, List<DrawingExportItem> items)
    {
        AppTheme.KeepLight(this);
        _host = host;
        _tabId = tabId;
        _suggestedFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Noted drawings", baseName);
        var choices = host.GetDrawingTabChoices(tabId);

        Title = $"Export drawings – {tabName}";
        Width = 1200;
        Height = 800;
        MinWidth = 760;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) => PlaceOnOwnerScreen(0.8, 0.9);
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(14) };

        // ---- Top: select all ----
        _selectAll = new CheckBox { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        _selectAll.Click += (_, _) =>
        {
            var check = _rows.Any(r => r.Item.CanExport && r.Check.IsChecked != true);
            _updating = true;
            foreach (var row in _rows.Where(r => r.Item.CanExport))
                row.Check.IsChecked = check;
            _updating = false;
            Refresh();
        };
        DockPanel.SetDock(_selectAll, Dock.Top);
        root.Children.Add(_selectAll);

        // ---- Bottom: formats, folder, buttons ----
        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var formats = new Grid();
        for (var i = 0; i < 6; i++)
            formats.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        FormatRow AddFormat(string name, DrawingExportFormat format, string note)
        {
            var rowIndex = formats.RowDefinitions.Count;
            formats.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            T Place<T>(int column, T element, double right) where T : FrameworkElement
            {
                element.Margin = new Thickness(0, 0, right, 6);
                element.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(element, rowIndex);
                Grid.SetColumn(element, column);
                formats.Children.Add(element);
                return element;
            }
            CheckBox Option(int column, string text, bool isChecked, double right)
            {
                var box = Place(column, new CheckBox { Content = text, IsChecked = isChecked }, right);
                box.Click += (_, _) => Refresh();
                return box;
            }
            var row = new FormatRow(name,
                Option(0, name, format.On, 28),
                Option(1, "SVG", format.Svg, 14),
                Option(2, "PNG", format.Png, 28),
                Option(3, "Color", format.Color, 14),
                Option(4, "Grayscale", format.Gray, 28));
            row.On.FontWeight = FontWeights.SemiBold;
            Place(5, new TextBlock { Text = note, Foreground = Brushes.Gray }, 0);
            return row;
        }
        _print = AddFormat("Printed book", choices.Print, $"PNG in {DrawingExporter.PrintDpi} dpi, lines at least 0.75 pt");
        _ebook = AddFormat("E-book", choices.Ebook, $"PNG {DrawingExporter.EbookWidthPx:N0} px wide");
        _custom = AddFormat("Custom", choices.Custom, $"PNG {DrawingExporter.EbookWidthPx:N0} px wide");
        formats.ToolTip = "In SVG files, text becomes outlines and shadows are left out.";
        bottom.Children.Add(formats);

        var folderRow = new DockPanel { Margin = new Thickness(0, 6, 0, 12) };
        var folderLabel = new TextBlock { Text = "Folder:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        folderRow.Children.Add(folderLabel);
        var browse = new Button { Content = "Browse…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browse, Dock.Right);
        folderRow.Children.Add(browse);
        _folder = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(choices.ExportFolder)
                ? _suggestedFolder
                : choices.ExportFolder,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2),
        };
        _folder.TextChanged += (_, _) => Refresh();
        folderRow.Children.Add(_folder);
        browse.Click += (_, _) =>
        {
            var picker = new VistaFolderBrowserDialog { Description = "Export drawings to", UseDescriptionForTitle = true };
            if (Directory.Exists(_folder.Text)) picker.SelectedPath = _folder.Text;
            if (picker.ShowDialog(this) == true) _folder.Text = picker.SelectedPath;
        };
        bottom.Children.Add(folderRow);

        var buttonRow = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(buttons, Dock.Right);
        buttonRow.Children.Add(buttons);
        _summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        buttonRow.Children.Add(_summary);
        _export = new Button { MinWidth = 110, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        _export.Click += (_, _) => Export();
        buttons.Children.Add(_export);
        buttons.Children.Add(new Button { Content = "Cancel", MinWidth = 90, Padding = new Thickness(12, 5, 12, 5), IsCancel = true });
        bottom.Children.Add(buttonRow);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        // ---- Middle: the drawings ----
        var list = new StackPanel();
        foreach (var item in items)
            list.Children.Add(BuildRow(item));
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Visible };
        scroll.SizeChanged += (_, e) => ResizePreviews(e.NewSize);
        root.Children.Add(new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            Child = scroll,
        });

        Content = root;
        Refresh();
        Loaded += (_, _) => QueueThumbnails();
        Closed += (_, _) => SaveChoices();
    }

    private FrameworkElement BuildRow(DrawingExportItem item)
    {
        var check = new CheckBox
        {
            IsChecked = item.CanExport,
            IsEnabled = item.CanExport,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(8, 0, 0, 0),
            Margin = new Thickness(8),
        };
        var color = new Image { Stretch = Stretch.Uniform };
        var gray = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(color, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(gray, BitmapScalingMode.HighQuality);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0), Width = TextColumnWidth };
        text.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(status);

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (caption, image) in new[] { ("Color", color), ("Grayscale", gray) })
        {
            var preview = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            preview.Children.Add(new Border
            {
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                MinHeight = 40,
                Child = image,
            });
            preview.Children.Add(new TextBlock
            {
                Text = caption,
                FontSize = 12,
                Foreground = Brushes.Gray,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            content.Children.Add(preview);
        }
        content.Children.Add(text);
        check.Content = content;
        check.Checked += (_, _) => Refresh();
        check.Unchecked += (_, _) => Refresh();
        _rows.Add(new Row { Item = item, Check = check, Color = color, Gray = gray, Status = status });
        return check;
    }

    private DrawingTabChoices ReadChoices() => new()
    {
        ExportFolder = _folder.Text.Trim(),
        Print = _print.Read(),
        Ebook = _ebook.Read(),
        Custom = _custom.Read(),
    };

    private List<DrawingExportItem> SelectedItems()
        => _rows.Where(r => r.Item.CanExport && r.Check.IsChecked == true).Select(r => r.Item).ToList();

    private void Refresh()
    {
        if (_updating || _export == null) return;
        var choices = ReadChoices();
        foreach (var row in _rows)
        {
            var (text, warning) = DrawingExportPlan.Describe(row.Item, choices, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm);
            row.Status.Text = warning ? "⚠ " + text : text;
            row.Status.Foreground = warning ? Brushes.Firebrick : Brushes.DimGray;
        }
        foreach (var row in new[] { _print, _ebook, _custom })
            row.Svg.IsEnabled = row.Png.IsEnabled = row.Color.IsEnabled = row.Gray.IsEnabled = row.On.IsChecked == true;

        var selected = SelectedItems();
        var available = _rows.Count(r => r.Item.CanExport);
        _selectAll.IsChecked = selected.Count == 0 ? false : selected.Count == available ? true : null;
        _selectAll.Content = $"Select all ({selected.Count} of {available})";
        _export.Content = $"Export {selected.Count}";
        var fileCount = DrawingExportPlan.Build(selected, choices, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm).Count;
        var incomplete = new[] { _print, _ebook, _custom }.FirstOrDefault(r => r.Read().IsIncomplete);
        _export.IsEnabled = choices.ExportFolder!.Length > 0 && fileCount > 0 && incomplete == null;
        _summary.Text = incomplete != null
            ? $"{incomplete.Name}: choose at least one file type and one color."
            : fileCount == 1 ? "1 file" : $"{fileCount} files";
        _summary.Foreground = incomplete != null ? Brushes.Firebrick : Brushes.DimGray;
    }

    /// <summary>Centers the window on the owner's screen, sized as a share of the area above the taskbar.</summary>
    private void PlaceOnOwnerScreen(double widthShare, double heightShare)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var ownerHandle = Owner == null ? handle : new WindowInteropHelper(Owner).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(ownerHandle, MonitorDefaultToNearest), ref info))
            return;

        var area = info.WorkArea;
        int areaWidth = area.Right - area.Left, areaHeight = area.Bottom - area.Top;
        int width = (int)(areaWidth * widthShare), height = (int)(areaHeight * heightShare);
        SetWindowPos(handle, IntPtr.Zero, area.Left + (areaWidth - width) / 2, area.Top + (areaHeight - height) / 2,
            width, height, SwpNoZOrder | SwpNoActivate);
    }

    private const uint MonitorDefaultToNearest = 2;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor; public NativeRect WorkArea; public uint Flags; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>Shares the width between the two previews, and keeps a tall drawing low enough to be
    /// seen in full without scrolling.</summary>
    private void ResizePreviews(Size available)
    {
        const double checkBoxAndMargins = 110;
        var width = Math.Max(120, (available.Width - TextColumnWidth - checkBoxAndMargins) / 2);
        var maxHeight = Math.Max(120, available.Height - 60);
        foreach (var image in _rows.SelectMany(r => new[] { r.Color, r.Gray }))
        {
            image.Width = width;
            image.MaxHeight = maxHeight;
        }
    }

    /// <summary>Renders the previews one drawing at a time so the window stays responsive.</summary>
    private void QueueThumbnails()
    {
        foreach (var row in _rows)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!IsLoaded) return;
                try
                {
                    row.Color.Source = RenderThumbnail(row.Item, false);
                    row.Gray.Source = RenderThumbnail(row.Item, true);
                }
                catch
                {
                    // A missing preview doesn't stop the export.
                }
            });
        }
    }

    private BitmapSource? RenderThumbnail(DrawingExportItem item, bool gray)
    {
        if (item.Model != null)
        {
            var region = DrawingExporter.GetRegion(item.Model, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm);
            return DrawingExporter.RenderBitmap(item.Model, region, PreviewWidthPx, gray);
        }
        if (item.ImageBytes == null) return null;
        var image = DrawingExportPlan.LoadImage(item.ImageBytes);
        return gray ? DrawingExporter.ToGray(image) : image;
    }

    /// <summary>Remembers folder, file types and colors for this tab, also when nothing was exported.</summary>
    private void SaveChoices()
    {
        var choices = ReadChoices();
        // The suggested folder follows the tab name, so only a folder the user chose is stored.
        var folder = choices.ExportFolder!;
        var chosen = Path.IsPathFullyQualified(folder)
            && !string.Equals(folder, _suggestedFolder, StringComparison.OrdinalIgnoreCase);
        _host.UpdateDrawingTabChoices(_tabId, c =>
        {
            c.ExportFolder = chosen ? folder : null;
            c.Print = choices.Print;
            c.Ebook = choices.Ebook;
            c.Custom = choices.Custom;
        });
    }

    private void Export()
    {
        var choices = ReadChoices();
        var outputs = DrawingExportPlan.Build(SelectedItems(), choices, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm);
        var folder = choices.ExportFolder!;
        if (!Path.IsPathFullyQualified(folder))
        {
            MessageBox.Show(this, "Choose a folder with its full path, for example C:\\Books\\Drawings.",
                "Export drawings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var existing = outputs.Count(o => File.Exists(Path.Combine(folder, o.RelativePath)));
        if (existing > 0
            && MessageBox.Show(this,
                existing == 1 ? "1 file already exists in this folder. Replace it?" : $"{existing} files already exist in this folder. Replace them?",
                "Export drawings", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            return;
        }

        var errors = new List<string>();
        var previousCursor = Cursor;
        Cursor = System.Windows.Input.Cursors.Wait;
        try
        {
            foreach (var output in outputs)
            {
                try
                {
                    var path = Path.Combine(folder, output.RelativePath);
                    var bytes = output.Build();
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, bytes);
                }
                catch (Exception ex)
                {
                    errors.Add($"{output.RelativePath}: {ex.Message}");
                }
            }
        }
        finally
        {
            Cursor = previousCursor;
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this,
                $"{outputs.Count - errors.Count} of {outputs.Count} files were exported. These failed:\n\n"
                + string.Join("\n", errors.Take(8)) + (errors.Count > 8 ? $"\n… and {errors.Count - 8} more" : ""),
                "Export drawings", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (MessageBox.Show(this, $"Exported {outputs.Count} {(outputs.Count == 1 ? "file" : "files")} to:\n{folder}\n\nOpen the folder?",
                "Export drawings", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
        {
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
            catch { /* the files are exported either way */ }
        }
        DialogResult = true;
    }
}
