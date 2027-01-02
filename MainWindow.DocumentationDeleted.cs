using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Noted.Models;

namespace Noted;

/// <summary>Deleted documentation pages and sections are kept in <c>doc-packages/deleted</c> and can be restored from the right-click menus.</summary>
public partial class MainWindow
{
    /// <summary>Saves the node before it is deleted. Returns false, after telling the user, when it couldn't be saved.</summary>
    private bool TryKeepDeletedDocNode(DocPackage package, DocNode node)
    {
        foreach (var id in CollectDocNodeIds(node))
        {
            if (_docNodeDocs.TryGetValue(id, out var doc) && FindDocNodeById([node], id) is { } page)
                page.Content = doc.Editor.Text;
        }

        var parent = FindDocNodeParent(package.Nodes, node);
        try
        {
            _documentationService.SaveDeleted(_backupFolder, new DeletedDocItem
            {
                DeletedUtc = DateTime.UtcNow,
                PackageId = package.Id,
                PackageName = package.Name,
                ParentId = parent?.Id,
                ParentName = parent?.Name,
                Node = node
            });
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"'{node.Name}' was not deleted, because no copy of it could be saved.\n\n{ex.Message}",
                "Delete", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private static DocNode? FindDocNodeParent(List<DocNode> nodes, DocNode target)
    {
        foreach (var node in nodes)
        {
            if (node.Children.Contains(target))
                return node;
            if (FindDocNodeParent(node.Children, target) is { } inner)
                return inner;
        }
        return null;
    }

    private static string DocNodeKindName(DocNodeKind kind) => kind switch
    {
        DocNodeKind.Section => "Section",
        DocNodeKind.SubSection => "Sub-section",
        DocNodeKind.SubPage => "Sub-page",
        _ => "Page"
    };

    private void ShowRestoreDeletedDocDialog()
    {
        var deleted = _documentationService.LoadDeleted(_backupFolder);
        var index = ChooseDeletedItem(deleted.Select(d => FormatDeletedItem(d.Item.DeletedUtc,
            DocNodeKindName(d.Item.Node.Kind), d.Item.Node.Name, d.Item.PackageName, d.Item.ParentName)).ToList());
        if (index >= 0)
            RestoreDeletedDocNode(deleted[index].Path, deleted[index].Item);
    }

    private void RestoreDeletedDocNode(string path, DeletedDocItem item)
    {
        var package = _docPackages.FirstOrDefault(p => p.Id == item.PackageId) ?? _docCurrentPackage;
        if (package == null)
            return;
        FlushActiveDocPageText();

        var node = item.Node;
        if (!DocPackageContainsNode(package.Nodes, node.Id))
            PlaceRestoredDocNode(package, item);

        _docCurrentPackage = package;
        package.CurrentNodeId = (FirstPageNode([node]) ?? node).Id;
        MarkDocPackageDirty(package);
        // The open page is read from the package, which now points at the restored one.
        _docCurrentNode = null;
        RefreshDocumentationView();

        // Only drop the saved copy once the package is safely on disk.
        SaveDirtyDocPackages();
        if (!_docDirtyPackageIds.Contains(package.Id))
        {
            try { File.Delete(path); }
            catch { /* it is only placed once, so restoring it again does no harm */ }
        }
    }

    /// <summary>Puts the node back where it was. That place may have been deleted as well, and then it goes
    /// to the closest place that fits.</summary>
    private static void PlaceRestoredDocNode(DocPackage package, DeletedDocItem item)
    {
        var node = item.Node;
        if (FindDocNodeById(package.Nodes, item.ParentId) is { } parent)
        {
            parent.Children.Add(node);
            return;
        }

        if (node.Kind is DocNodeKind.Section or DocNodeKind.SubSection)
        {
            node.Kind = DocNodeKind.Section;
            package.Nodes.Add(node);
            return;
        }

        node.Kind = DocNodeKind.Page;
        var section = package.Nodes.FirstOrDefault(n => n.Kind == DocNodeKind.Section);
        if (section == null)
        {
            section = new DocNode { Id = Guid.NewGuid().ToString("N"), Name = item.ParentName ?? "Restored", Kind = DocNodeKind.Section };
            package.Nodes.Add(section);
        }
        section.Children.Add(node);
    }
}
