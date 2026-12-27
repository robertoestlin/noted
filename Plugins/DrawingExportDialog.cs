using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Ookii.Dialogs.Wpf;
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
        var outputs = new List<Output>();
        foreach (var item in items)
        {
            void Svg(string folder, bool grey, double minLinePt) => outputs.Add(new Output(
                Path.Combine(folder, item.Name + ".svg"),
                () => new UTF8Encoding(false).GetBytes(DrawingExporter.BuildSvg(item.Model!,
                    DrawingExporter.GetRegion(item.Model!, pageWidthMm, pageHeightMm), item.Name, grey, minLinePt))));
            void Png(string folder, bool grey) => outputs.Add(new Output(
                Path.Combine(folder, item.Name + ".png"),
                () => DrawingExporter.EncodePng(DrawingExporter.RenderBitmap(item.Model!,
                    DrawingExporter.GetRegion(item.Model!, pageWidthMm, pageHeightMm), DrawingExporter.EbookWidthPx, grey))));
            void CopyImage(string folder) => outputs.Add(new Output(
                Path.Combine(folder, item.Name + ".png"), () => item.ImageBytes!));

            var custom = choices.ExportCustom && (choices.CustomPng || choices.CustomSvg);
            if (item.Model == null)
            {
                if (item.ImageBytes == null) continue;
                if (choices.ExportPrint) CopyImage("print");
                if (choices.ExportEbook) CopyImage("ebook");
                if (custom) CopyImage("custom");
                continue;
            }
            if (choices.ExportPrint) Svg("print", grey: true, DrawingBookScale.MinLinePt);
            if (choices.ExportEbook) Png("ebook", grey: false);
            if (custom && choices.CustomPng) Png("custom", choices.CustomGrey);
            if (custom && choices.CustomSvg) Svg("custom", choices.CustomGrey, 0);
        }
        return outputs;
    }

    /// <summary>Notes shown next to a drawing, and whether any of them needs attention.</summary>
    public static (string Text, bool Warning) Describe(DrawingExportItem item, DrawingTabChoices choices, double pageWidthMm, double pageHeightMm)
    {
        if (item.Model == null)
        {
            return item.ImageBytes == null
                ? ("The drawing's files are missing, so it can't be exported.", true)
                : ("No drawing data. The existing PNG is copied as it is.", true);
        }

        var region = DrawingExporter.GetRegion(item.Model, pageWidthMm, pageHeightMm);
        var notes = new List<string>();
        var warning = false;
        if (item.Model.Frame == null)
        {
            notes.Add("No frame.");
        }
        else if (!region.InFrame)
        {
            notes.Add("No longer fits the book frame, so it is scaled to fit the page.");
            warning = true;
        }

        if (!double.IsInfinity(item.Model.SmallestTextPx))
        {
            var pt = item.Model.SmallestTextPx * region.PtPerPx;
            notes.Add($"Smallest text prints at {pt:0.0} pt.");
            if (choices.ExportPrint && Math.Round(pt, 1) < DrawingBookScale.GoodTextPt)
            {
                notes.Add(Math.Round(pt, 1) < DrawingBookScale.MinTextPt ? "Too small for print!" : "A bit small for print.");
                warning = true;
            }
            // Same relative size as 8 pt on the standard page: about 44 px of an 1,800 px wide image.
            var ebookPx = item.Model.SmallestTextPx * DrawingExporter.EbookWidthPx / region.Rect.Width;
            if (choices.ExportEbook && ebookPx < 44)
            {
                notes.Add("Hard to read on a phone.");
                warning = true;
            }
        }
        return (string.Join(" ", notes), warning);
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
    private const int ThumbnailWidth = 200;

    private sealed class Row
    {
        public required DrawingExportItem Item { get; init; }
        public required CheckBox Check { get; init; }
        public required Image Thumbnail { get; init; }
        public required TextBlock Status { get; init; }
        public BitmapSource? Colour { get; set; }
        public BitmapSource? Grey { get; set; }
    }

    private readonly MainWindow _host;
    private readonly string _tabId;
    private readonly List<Row> _rows = new();
    private readonly CheckBox _selectAll;
    private readonly RadioButton _previewGrey;
    private readonly CheckBox _print, _ebook, _custom, _customPng, _customSvg, _customGrey;
    private readonly TextBox _folder;
    private readonly Button _export;
    private bool _updating;

    public DrawingExportWindow(MainWindow host, string tabName, string tabId, string baseName, List<DrawingExportItem> items)
    {
        _host = host;
        _tabId = tabId;
        var choices = host.GetDrawingTabChoices(tabId);

        Title = $"Export drawings – {tabName}";
        Width = 700;
        Height = 640;
        MinWidth = 560;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(14) };

        // ---- Top: select all + preview ----
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = false };
        _selectAll = new CheckBox { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        _selectAll.Click += (_, _) =>
        {
            var check = _rows.Any(r => r.Item.CanExport && r.Check.IsChecked != true);
            _updating = true;
            foreach (var row in _rows.Where(r => r.Item.CanExport))
                row.Check.IsChecked = check;
            _updating = false;
            Refresh();
        };
        top.Children.Add(_selectAll);
        var preview = new StackPanel { Orientation = Orientation.Horizontal };
        preview.Children.Add(new TextBlock { Text = "Preview:", Margin = new Thickness(0, 0, 8, 0) });
        preview.Children.Add(new RadioButton { Content = "Colour", IsChecked = true, Margin = new Thickness(0, 0, 10, 0) });
        _previewGrey = new RadioButton { Content = "Grey" };
        _previewGrey.Checked += (_, _) => QueueThumbnails();
        _previewGrey.Unchecked += (_, _) => QueueThumbnails();
        preview.Children.Add(_previewGrey);
        DockPanel.SetDock(preview, Dock.Right);
        top.Children.Add(preview);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        // ---- Bottom: formats, folder, buttons ----
        var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        CheckBox Option(Panel panel, string text, bool isChecked, string? toolTip = null)
        {
            var box = new CheckBox { Content = text, IsChecked = isChecked, ToolTip = toolTip, Margin = new Thickness(0, 0, 16, 6) };
            box.Click += (_, _) => Refresh();
            panel.Children.Add(box);
            return box;
        }
        _print = Option(bottom, "Printed book – greyscale SVG", choices.ExportPrint, "Lines are at least 0.75 pt. Text becomes outlines. Shadows are left out.");
        _ebook = Option(bottom, $"E-book – colour PNG, {DrawingExporter.EbookWidthPx:N0} px wide", choices.ExportEbook);
        var customRow = new WrapPanel();
        _custom = Option(customRow, "Custom:", choices.ExportCustom);
        _customPng = Option(customRow, "PNG", choices.CustomPng);
        _customSvg = Option(customRow, "SVG", choices.CustomSvg);
        _customGrey = Option(customRow, "Greyscale", choices.CustomGrey);
        bottom.Children.Add(customRow);

        var folderRow = new DockPanel { Margin = new Thickness(0, 6, 0, 12) };
        var folderLabel = new TextBlock { Text = "Folder:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        folderRow.Children.Add(folderLabel);
        var browse = new Button { Content = "Browse…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(browse, Dock.Right);
        folderRow.Children.Add(browse);
        _folder = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(choices.ExportFolder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Noted drawings", baseName)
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

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _export = new Button { MinWidth = 110, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        _export.Click += (_, _) => Export();
        buttons.Children.Add(_export);
        buttons.Children.Add(new Button { Content = "Cancel", MinWidth = 90, Padding = new Thickness(12, 5, 12, 5), IsCancel = true });
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        // ---- Middle: the drawings ----
        var list = new StackPanel();
        foreach (var item in items)
            list.Children.Add(BuildRow(item));
        root.Children.Add(new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        });

        Content = root;
        Refresh();
        Loaded += (_, _) => QueueThumbnails();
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
        var thumbnail = new Image { Width = ThumbnailWidth, MaxHeight = 130, Stretch = Stretch.Uniform };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Width = 330 };
        text.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(status);

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            MinHeight = 40,
            Child = thumbnail,
        });
        content.Children.Add(text);
        check.Content = content;
        check.Checked += (_, _) => Refresh();
        check.Unchecked += (_, _) => Refresh();
        _rows.Add(new Row { Item = item, Check = check, Thumbnail = thumbnail, Status = status });
        return check;
    }

    private DrawingTabChoices ReadChoices() => new()
    {
        ExportFolder = _folder.Text.Trim(),
        ExportPrint = _print.IsChecked == true,
        ExportEbook = _ebook.IsChecked == true,
        ExportCustom = _custom.IsChecked == true,
        CustomPng = _customPng.IsChecked == true,
        CustomSvg = _customSvg.IsChecked == true,
        CustomGrey = _customGrey.IsChecked == true,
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
        _customPng.IsEnabled = _customSvg.IsEnabled = _customGrey.IsEnabled = choices.ExportCustom;

        var selected = SelectedItems();
        var available = _rows.Count(r => r.Item.CanExport);
        _selectAll.IsChecked = selected.Count == 0 ? false : selected.Count == available ? true : null;
        _selectAll.Content = $"Select all ({selected.Count} of {available})";
        _export.Content = $"Export {selected.Count}";
        _export.IsEnabled = choices.ExportFolder!.Length > 0
            && DrawingExportPlan.Build(selected, choices, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm).Count > 0;
    }

    /// <summary>Renders missing previews one at a time so the window stays responsive.</summary>
    private void QueueThumbnails()
    {
        var grey = _previewGrey.IsChecked == true;
        foreach (var row in _rows)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!IsLoaded || grey != (_previewGrey.IsChecked == true)) return;
                try
                {
                    row.Thumbnail.Source = grey ? row.Grey ??= RenderThumbnail(row.Item, true) : row.Colour ??= RenderThumbnail(row.Item, false);
                }
                catch
                {
                    // A missing preview doesn't stop the export.
                }
            });
        }
    }

    private BitmapSource? RenderThumbnail(DrawingExportItem item, bool grey)
    {
        if (item.Model != null)
        {
            var region = DrawingExporter.GetRegion(item.Model, _host.DrawingPageWidthMm, _host.DrawingPageHeightMm);
            return DrawingExporter.RenderBitmap(item.Model, region, ThumbnailWidth * 2, grey);
        }
        return item.ImageBytes == null
            ? null
            : BitmapFrame.Create(new MemoryStream(item.ImageBytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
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

        _host.UpdateDrawingTabChoices(_tabId, c =>
        {
            c.ExportFolder = folder;
            c.ExportPrint = choices.ExportPrint;
            c.ExportEbook = choices.ExportEbook;
            c.ExportCustom = choices.ExportCustom;
            c.CustomPng = choices.CustomPng;
            c.CustomSvg = choices.CustomSvg;
            c.CustomGrey = choices.CustomGrey;
        });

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
