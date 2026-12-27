using System.Linq;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Noted.Models;

namespace Noted;

/// <summary>Where a drawing started from the editor's right-click menu goes. The anchor follows the
/// line while the text around it is edited.</summary>
internal sealed record DrawingInsertTarget(TabDocument Doc, TextAnchor Anchor);

/// <summary>Placement rules for new drawings: a drawing gets its own line, with an empty line between
/// it and any text above, and never splits or replaces existing text.</summary>
internal static class DrawingPlacement
{
    /// <summary>Inserts <paramref name="marker"/> at or below <paramref name="lineNumber"/> as one
    /// undoable change. Returns the offset just after the marker.</summary>
    public static int InsertAtLine(TextDocument document, int lineNumber, string marker)
    {
        var line = document.GetLineByNumber(Math.Clamp(lineNumber, 1, document.LineCount));
        var newLine = TextUtilities.GetNewLineFromDocument(document, line.LineNumber);

        if (!IsBlank(document, line))
            return Insert(document, line.EndOffset, 0, newLine + newLine + marker);
        if (line.PreviousLine != null && !IsBlank(document, line.PreviousLine))
            return Insert(document, line.EndOffset, 0, newLine + marker);
        return Insert(document, line.Offset, line.Length, marker);
    }

    /// <summary>Inserts below the last line with text; blank lines after it are reused.</summary>
    public static int InsertAtEnd(TextDocument document, string marker)
    {
        var last = document.GetLineByNumber(document.LineCount);
        while (last != null && IsBlank(document, last))
            last = last.PreviousLine;
        var target = last == null ? 1 : Math.Min(last.LineNumber + 2, document.LineCount);
        return InsertAtLine(document, target, marker);
    }

    private static int Insert(TextDocument document, int offset, int length, string text)
    {
        document.Replace(offset, length, text);
        return offset + text.Length;
    }

    private static bool IsBlank(TextDocument document, DocumentLine line)
        => string.IsNullOrWhiteSpace(document.GetText(line.Offset, line.Length));
}

public partial class MainWindow
{
    /// <summary>Set when a right-click lands below the last line, where there is no text position.</summary>
    private bool _editorRightClickBelowText;

    private void CreateDrawingAtClick(TextEditor editor, bool belowText)
    {
        var doc = FindEditorDocAcrossModes(editor);
        if (doc == null || editor.Document == null)
            return;

        new DrawingWindow(this, _lastDrawingThemeName, null, null,
            CreateInsertTarget(doc, belowText), doc.StableTabId) { Owner = this }.Show();
    }

    /// <summary>Remembers the clicked line, or the last selected line when there is a selection.</summary>
    private static DrawingInsertTarget CreateInsertTarget(TabDocument doc, bool belowText)
    {
        var editor = doc.Editor;
        var document = editor.Document;
        int offset;
        if (editor.SelectionLength > 0)
            offset = editor.SelectionStart + editor.SelectionLength - 1; // last selected character
        else if (belowText)
            offset = document.TextLength;
        else
            offset = editor.CaretOffset;

        var anchor = document.CreateAnchor(document.GetLineByOffset(offset).Offset);
        anchor.MovementType = AnchorMovementType.AfterInsertion;
        anchor.SurviveDeletion = true;
        return new DrawingInsertTarget(doc, anchor);
    }

    private bool IsEditorDocumentOpen(TabDocument doc)
        => _docs.Values.Contains(doc) || IsLongTermPageDocument(doc) || IsDocumentationPageDocument(doc);

    private void InsertNewDrawingMarker(TabDocument doc, DrawingInsertTarget? target, string marker)
    {
        var editor = doc.Editor;
        var document = editor.Document;
        int end;
        if (target != null && ReferenceEquals(target.Doc, doc))
        {
            var line = document.GetLineByOffset(Math.Clamp(target.Anchor.Offset, 0, document.TextLength));
            // A marker inside a spreadsheet or code block would become part of it; go below the block.
            var inBlock = IsDocumentationPageDocument(doc)
                ? TryGetFencedMarkdownBlockSpanContainingOffset(document, line.Offset, out var start, out var length)
                : TryGetSpreadsheetBlockSpanContainingOffset(document, line.Offset, out start, out length);
            if (inBlock)
            {
                line = document.GetLineByOffset(start + length - 1);
            }
            end = DrawingPlacement.InsertAtLine(document, line.LineNumber, marker);
        }
        else
        {
            end = DrawingPlacement.InsertAtEnd(document, marker);
        }

        editor.Select(end, 0);
        editor.TextArea.Caret.Offset = end;
        editor.ScrollToLine(document.GetLineByOffset(end).LineNumber);
    }

    /// <summary>Long-term and documentation pages are only written back from the page on screen, so a
    /// drawing saved into another page has to be stored here or it would be lost on exit.</summary>
    private void StoreOffScreenPageText(TabDocument doc)
    {
        if (IsLongTermPageDocument(doc))
        {
            foreach (var notebook in _ltNotebooks)
            {
                var page = FindLtPage(notebook.Sections, doc.StableTabId);
                if (page == null) continue;
                page.Content = doc.Editor.Text;
                MarkLongTermNotebookDirty(notebook);
                return;
            }
        }
        else if (IsDocumentationPageDocument(doc))
        {
            foreach (var package in _docPackages)
            {
                var node = FindDocPage(package.Nodes, doc.StableTabId);
                if (node == null) continue;
                node.Content = doc.Editor.Text;
                MarkDocPackageDirty(package);
                return;
            }
        }
    }

    private static LtPage? FindLtPage(IEnumerable<LtSection> sections, string pageId)
    {
        foreach (var section in sections)
        {
            var page = section.Pages.Concat(section.Pages.SelectMany(p => p.SubPages))
                           .FirstOrDefault(p => p.Id == pageId)
                       ?? FindLtPage(section.SubSections, pageId);
            if (page != null) return page;
        }
        return null;
    }

    private static DocNode? FindDocPage(IEnumerable<DocNode> nodes, string nodeId)
    {
        foreach (var node in nodes)
        {
            var match = node.Id == nodeId ? node : FindDocPage(node.Children, nodeId);
            if (match != null) return match;
        }
        return null;
    }
}
