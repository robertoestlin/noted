using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using Noted.Models;

namespace Noted;

/// <summary>What the Find dialog searches: the tabs and pages of each workspace, and how to open them.</summary>
public partial class MainWindow
{
    private enum FindScope
    {
        /// <summary>The tab or page that is shown.</summary>
        Current,
        /// <summary>All tabs, the pages of the open notebook, or all documentation.</summary>
        Workspace,
        AllWorkspaces
    }

    /// <summary>A tab or page with text to search. Open shows it and returns its editor.</summary>
    private sealed record FindPage(string Header, string Text, Func<TextEditor> Open);

    /// <summary>A tab, page, section or notebook whose name matches.</summary>
    private sealed record FindNameMatch(string Label, Action Open);

    private static readonly AppMode[] AllAppModes = [AppMode.ShortTerm, AppMode.LongTerm, AppMode.Documentation];

    private static string AppModeName(AppMode mode) => mode switch
    {
        AppMode.LongTerm => "Long-Term Notes",
        AppMode.Documentation => "Documentation",
        _ => "Short-Term Notes"
    };

    private void ShowWorkspaceForFind(AppMode mode)
    {
        if (_appMode != mode)
            SwitchToMode(mode);
    }

    /// <summary>Pages that haven't been opened are read from their stored text, so that no editor is created for them.</summary>
    /// <param name="allNotebooks">Long-term notes only: search every notebook, not just the open one.</param>
    private IEnumerable<FindPage> GetFindPages(AppMode mode, bool allNotebooks)
    {
        switch (mode)
        {
            case AppMode.LongTerm:
                foreach (var notebook in GetLongTermNotebooksForFind(allNotebooks))
                foreach (var page in EnumerateLtPagesInNotebookOrdered(notebook))
                {
                    yield return new FindPage(
                        allNotebooks ? $"{notebook.Name} › {page.Name}" : page.Name,
                        _ltPageDocs.TryGetValue(page.Id, out var doc) ? doc.Editor.Text : page.Content ?? string.Empty,
                        () =>
                        {
                            ShowWorkspaceForFind(mode);
                            NavigateToLongTermPageForFind(notebook, page);
                            return GetOrCreateLtPageDocument(page).Editor;
                        });
                }
                break;

            case AppMode.Documentation:
                foreach (var package in _docPackages)
                foreach (var node in EnumerateDocumentationPageNodesInPackage(package))
                {
                    yield return new FindPage(
                        $"{package.Name} › {node.Name}",
                        _docNodeDocs.TryGetValue(node.Id, out var doc) ? doc.Editor.Text : node.Content ?? string.Empty,
                        () =>
                        {
                            ShowWorkspaceForFind(mode);
                            NavigateToDocumentationNodeForFind(package, node);
                            return GetOrCreateDocNodeDocument(node).Editor;
                        });
                }
                break;

            default:
                foreach (var tab in MainTabControl.Items.OfType<TabItem>())
                {
                    if (!_docs.TryGetValue(tab, out var doc))
                        continue;

                    yield return new FindPage(doc.DisplayHeader, doc.Editor.Text, () =>
                    {
                        ShowWorkspaceForFind(mode);
                        MainTabControl.SelectedItem = tab;
                        return doc.Editor;
                    });
                }
                break;
        }
    }

    private List<FindNameMatch> GetFindNames(AppMode mode, bool allNotebooks, string needle, StringComparison comparison,
        bool wholeWord)
    {
        var names = new List<FindNameMatch>();
        switch (mode)
        {
            case AppMode.LongTerm:
                foreach (var notebook in GetLongTermNotebooksForFind(allNotebooks))
                foreach (var (label, jump) in CollectLongTermStructuralNameFindJumps(notebook, allNotebooks, needle,
                             comparison, wholeWord))
                    names.Add(new FindNameMatch(label, jump));
                break;

            case AppMode.Documentation:
                foreach (var (label, jump) in CollectDocumentationStructuralNameFindJumps(needle, comparison, wholeWord))
                    names.Add(new FindNameMatch(label, jump));
                break;

            default:
                foreach (var tab in MainTabControl.Items.OfType<TabItem>())
                {
                    if (!_docs.TryGetValue(tab, out var doc)
                        || !NeedleMatchesInNamedText(doc.DisplayHeader, needle, comparison, wholeWord))
                        continue;

                    names.Add(new FindNameMatch($"{doc.DisplayHeader}: tab title (name)", () =>
                    {
                        MainTabControl.SelectedItem = tab;
                        doc.Editor.Focus();
                        doc.Editor.TextArea.ClearSelection();
                        doc.Editor.TextArea.Caret.Offset = 0;
                    }));
                }
                break;
        }

        return names.Select(name => name with
        {
            Open = () =>
            {
                ShowWorkspaceForFind(mode);
                name.Open();
            }
        }).ToList();
    }

    private IEnumerable<Notebook> GetLongTermNotebooksForFind(bool allNotebooks)
        => allNotebooks ? _ltNotebooks
            : _ltCurrentNotebook != null ? [_ltCurrentNotebook]
            : [];

    private TabDocument? _findScratchDoc;

    /// <summary>The tab or page that is shown, or an empty document when there is none, for example when a section is selected.</summary>
    private TabDocument GetShownDocumentForFind()
    {
        if (GetActiveEditorTabDocument() is { } shown)
            return shown;
        if (_findScratchDoc != null)
            return _findScratchDoc;

        var editor = CreateEditor(addTagTextMaskingTransformer: false);
        _findScratchDoc = new TabDocument
        {
            StableTabId = "__find_scratch__",
            Editor = editor,
            TagFeaturesEnabled = false
        };
        BindDocumentToEditor(_findScratchDoc, editor);
        return _findScratchDoc;
    }
}
