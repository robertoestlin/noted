using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Noted.Models;

namespace Noted;

/// <summary>Deleted long-term pages and sections are kept in <c>notebooks/deleted</c> and can be restored from the right-click menus.</summary>
public partial class MainWindow
{
    private const string RestoreDeletedHint = "You can get it back: right-click in the list and choose Restore deleted.";

    /// <summary>Saves the item before it is deleted. Returns false, after telling the user, when it couldn't be saved.</summary>
    private bool TryKeepDeletedLtItem(DeletedLtItem item)
    {
        item.DeletedUtc = DateTime.UtcNow;
        item.NotebookId = _ltCurrentNotebook!.Id;
        item.NotebookName = _ltCurrentNotebook.Name;

        var holder = item.Section ?? new LtSection { Pages = { item.Page! } };
        foreach (var page in EnumerateLtPagesInNotebookOrdered(new Notebook { Sections = { holder } }))
        {
            if (_ltPageDocs.TryGetValue(page.Id, out var doc))
                page.Content = doc.Editor.Text;
        }

        try
        {
            _longTermNotesService.SaveDeleted(_backupFolder, item);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"'{item.Name}' was not deleted, because no copy of it could be saved.\n\n{ex.Message}",
                "Delete", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void AddRestoreDeletedLtItem(ContextMenu menu)
    {
        var restore = new MenuItem { Header = "Restore deleted..." };
        restore.Click += (_, _) => ShowRestoreDeletedLtDialog();
        menu.Items.Add(new Separator());
        menu.Items.Add(restore);
    }

    private void ShowRestoreDeletedLtDialog()
    {
        var deleted = _longTermNotesService.LoadDeleted(_backupFolder);
        if (deleted.Count == 0)
        {
            MessageBox.Show(this, "There are no deleted pages or sections.", "Restore deleted",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new Window
        {
            Title = "Restore deleted",
            Width = 560,
            Height = 380,
            MinWidth = 400,
            MinHeight = 240,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var restore = new Button { Content = "Restore", Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        buttons.Children.Add(restore);
        buttons.Children.Add(new Button { Content = "Cancel", Width = 90, IsCancel = true });
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var list = new ListBox();
        foreach (var (path, item) in deleted)
        {
            var place = item.SectionName == null ? item.NotebookName : $"{item.NotebookName} › {item.SectionName}";
            list.Items.Add(new ListBoxItem
            {
                Content = $"{item.DeletedUtc.ToLocalTime():yyyy-MM-dd HH:mm}   {(item.Section != null ? "Section" : "Page")} '{item.Name}' from {place}",
                Tag = (path, item)
            });
        }
        list.SelectedIndex = 0;
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem != null)
                dlg.DialogResult = true;
        };
        restore.Click += (_, _) => dlg.DialogResult = list.SelectedItem != null;
        root.Children.Add(list);
        dlg.Content = root;
        dlg.Loaded += (_, _) => (list.SelectedItem as ListBoxItem)?.Focus();

        if (dlg.ShowDialog() == true && list.SelectedItem is ListBoxItem { Tag: ValueTuple<string, DeletedLtItem> chosen })
            RestoreDeletedLtItem(chosen.Item1, chosen.Item2);
    }

    private static void InsertAt<T>(List<T> list, int index, T item)
        => list.Insert(Math.Clamp(index, 0, list.Count), item);

    private void RestoreDeletedLtItem(string path, DeletedLtItem item)
    {
        var notebook = _ltNotebooks.FirstOrDefault(n => n.Id == item.NotebookId) ?? _ltCurrentNotebook;
        if (notebook == null)
            return;
        FlushActiveLongTermPageText();

        // The place it was in may have been deleted as well.
        LtSection section;
        if (item.Section != null)
        {
            section = item.Section;
            var parent = section.SubSections.Count == 0
                ? notebook.Sections.FirstOrDefault(s => s.Id == item.SectionId)
                : null;
            InsertAt(parent?.SubSections ?? notebook.Sections, item.Index, section);
        }
        else
        {
            var page = item.Page!;
            var found = FindLtSectionById(notebook, item.SectionId) ?? notebook.Sections.FirstOrDefault();
            if (found == null)
            {
                found = new LtSection { Id = Guid.NewGuid().ToString("N"), Name = item.SectionName ?? "Restored" };
                notebook.Sections.Add(found);
            }
            section = found;
            var parent = page.SubPages.Count == 0
                ? section.Pages.FirstOrDefault(p => p.Id == item.ParentPageId)
                : null;
            InsertAt(parent?.SubPages ?? section.Pages, item.Index, page);
        }

        _ltCurrentNotebook = notebook;
        _ltCurrentSection = section;
        _ltCurrentPage = item.Page ?? FirstPageInSection(section);
        _ltIndex.CurrentId = notebook.Id;
        notebook.CurrentSectionId = section.Id;
        notebook.CurrentPageId = _ltCurrentPage?.Id;
        MarkLongTermIndexDirty();
        MarkLongTermNotebookDirty(notebook);
        RefreshLongTermView();

        // Only drop the saved copy once the notebook is safely on disk.
        SaveDirtyLongTermNotebooks();
        if (!_ltDirtyNotebookIds.Contains(notebook.Id))
        {
            try { File.Delete(path); }
            catch { /* it can be restored twice, which does no harm */ }
        }
    }
}
