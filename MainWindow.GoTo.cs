using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Noted.Models;

namespace Noted;

/// <summary>Go To (Ctrl+P): finds tabs, long-term notes, documentation, settings and plugins by name.</summary>
public partial class MainWindow
{
    /// <summary>A setting, or a whole tab in the Settings window when Name is empty.</summary>
    private sealed record SettingPlace(string Tab, string Section, string Name);

    /// <summary>What was open when Go To was opened, to come back to after previews.</summary>
    private sealed class GoToOrigin
    {
        public AppMode Mode { get; init; }
        public TabItem? Tab { get; init; }
        public TabItem? PreviousTab { get; init; }

        public Notebook? Notebook { get; init; }
        public LtSection? Section { get; init; }
        public LtPage? Page { get; init; }
        public string? NotebookIndexId { get; init; }
        public required List<(Notebook Notebook, string? SectionId, string? PageId)> Notebooks { get; init; }

        public DocPackage? Package { get; init; }
        public DocNode? Node { get; init; }
        public required List<(DocPackage Package, string? NodeId)> Packages { get; init; }
    }

    private List<(SettingPlace Place, List<string> Choices)>? _settingPlaces;

    private void ExecuteGoTo()
    {
        EnsureWorkspaceBuilt(AppMode.LongTerm);
        EnsureWorkspaceBuilt(AppMode.Documentation);

        var origin = CaptureGoToOrigin();
        GoToEntry? current = null;
        var groups = new List<GoToGroup>
        {
            new("Tabs", GetGoToTabs(ref current)),
            new("Long-Term Notes", GetGoToLongTermNotes(ref current)),
            new("Documentation", GetGoToDocumentation(ref current)),
            new("Settings", GetGoToSettings()),
            new("Plugins", GetGoToPlugins(), FindByLocation: true)
        };

        var previewed = false;
        var window = new GoToWindow(groups, current, entry =>
        {
            if (entry is { CanPreview: true })
            {
                previewed = true;
                entry.Open();
            }
            else if (previewed)
            {
                previewed = false;
                RestoreGoToOrigin(origin);
            }
        })
        {
            Owner = this
        };
        PlaceGoToWindow(window);
        window.ShowDialog();

        // Pages that were only passed on the way must not be remembered as the last opened ones.
        if (previewed)
            RestoreGoToOrigin(origin);

        window.Chosen?.Open();
        if (window.Chosen is null or { CanPreview: true })
            FocusShownEditor();
    }

    /// <summary>To the right, so that the tabs, the lists of pages and the start of the text can be seen.</summary>
    private void PlaceGoToWindow(Window window)
    {
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget == null || Content is not FrameworkElement content)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            return;
        }

        var fromDevice = source.CompositionTarget.TransformFromDevice;
        var topLeft = fromDevice.Transform(content.PointToScreen(new Point(0, 0)));
        const double marginTop = 90;
        const double margin = 24;
        window.Height = Math.Clamp(content.ActualHeight - marginTop - margin, window.MinHeight, window.Height);
        window.Left = topLeft.X + Math.Max(margin, content.ActualWidth - window.Width - margin);
        window.Top = topLeft.Y + marginTop;
    }

    private void FocusShownEditor()
        => Dispatcher.BeginInvoke(() => GetActiveEditorTabDocument()?.Editor.Focus(), DispatcherPriority.Input);

    // ── What can be found ───────────────────────────────────────────────────

    private List<GoToEntry> GetGoToTabs(ref GoToEntry? current)
    {
        var entries = new List<GoToEntry>();
        foreach (var tab in MainTabControl.Items.OfType<TabItem>())
        {
            if (!_docs.TryGetValue(tab, out var doc))
                continue;

            var entry = new GoToEntry(doc.DisplayHeader, string.Empty, string.Empty, CanPreview: true, () =>
            {
                SwitchToMode(AppMode.ShortTerm, focusEditor: false);
                MainTabControl.SelectedItem = tab;
            });
            entries.Add(entry);
            if (_appMode == AppMode.ShortTerm && ReferenceEquals(tab, MainTabControl.SelectedItem))
                current = entry;
        }
        return entries;
    }

    private List<GoToEntry> GetGoToLongTermNotes(ref GoToEntry? current)
    {
        var entries = new List<GoToEntry>();
        GoToEntry? shown = null;

        GoToEntry Add(string name, string location, Action open)
        {
            var entry = new GoToEntry(name, location, string.Empty, CanPreview: true, () =>
            {
                SwitchToMode(AppMode.LongTerm, focusEditor: false);
                open();
            });
            entries.Add(entry);
            return entry;
        }

        void AddPage(Notebook notebook, LtPage page, string location)
        {
            var entry = Add(page.Name, location, () => NavigateToLongTermPageForFind(notebook, page));
            if (ReferenceEquals(page, _ltCurrentPage))
                shown = entry;
            foreach (var subPage in page.SubPages)
                AddPage(notebook, subPage, $"{location} › {page.Name}");
        }

        void AddSection(Notebook notebook, LtSection section, string location)
        {
            var entry = Add(section.Name, location, () => NavigateToLongTermSectionForFind(notebook, section));
            if (_ltCurrentPage == null && ReferenceEquals(section, _ltCurrentSection))
                shown = entry;
            foreach (var page in section.Pages)
                AddPage(notebook, page, $"{location} › {section.Name}");
            foreach (var subSection in section.SubSections)
                AddSection(notebook, subSection, $"{location} › {section.Name}");
        }

        foreach (var notebook in _ltNotebooks)
        {
            Add(notebook.Name, "Notebook", () =>
            {
                ShowLongTermNotebookForFind(notebook);
                RefreshLongTermView();
            });
            foreach (var section in notebook.Sections)
                AddSection(notebook, section, notebook.Name);
        }

        if (_appMode == AppMode.LongTerm)
            current = shown;
        return entries;
    }

    private List<GoToEntry> GetGoToDocumentation(ref GoToEntry? current)
    {
        var entries = new List<GoToEntry>();
        GoToEntry? shown = null;

        GoToEntry Add(string name, string location, Action open)
        {
            var entry = new GoToEntry(name, location, string.Empty, CanPreview: true, () =>
            {
                SwitchToMode(AppMode.Documentation, focusEditor: false);
                open();
            });
            entries.Add(entry);
            return entry;
        }

        void AddNode(DocPackage package, DocNode node, string location)
        {
            var entry = Add(node.Name, location, () => NavigateToDocumentationNodeForFind(package, node));
            if (ReferenceEquals(node, _docCurrentNode))
                shown = entry;
            foreach (var child in DocNodesSortedForTree(node.Children))
                AddNode(package, child, $"{location} › {node.Name}");
        }

        foreach (var package in _docPackages)
        {
            Add(package.Name, "Package", () => NavigateToDocumentationPackageSurfaceForFind(package));
            foreach (var node in DocNodesSortedForTree(package.Nodes))
                AddNode(package, node, package.Name);
        }

        if (_appMode == AppMode.Documentation)
            current = shown;
        return entries;
    }

    private List<GoToEntry> GetGoToSettings()
    {
        if (_settingPlaces == null)
        {
            var places = new List<(SettingPlace Place, List<string> Choices)>();
            ShowSettingsDialog(collectOnly: places);
            _settingPlaces = places;
        }

        var entries = _settingPlaces
            .Select(setting =>
            {
                var place = setting.Place;
                return new GoToEntry(
                    place.Name.Length > 0 ? place.Name : place.Tab,
                    place.Name.Length == 0 ? "Settings tab"
                        : place.Section.Length > 0 ? $"{place.Tab} › {place.Section}"
                        : place.Tab,
                    string.Empty,
                    CanPreview: false,
                    () => ShowSettingsDialog(goTo: place))
                {
                    Choices = setting.Choices
                };
            })
            .ToList();
        entries.Insert(0, new GoToEntry("Settings", "All settings", string.Empty, CanPreview: false, () => ShowSettingsDialog()));
        return entries;
    }

    /// <summary>Everything in the Plugins menu, so new plugins are found without adding them here.</summary>
    private List<GoToEntry> GetGoToPlugins()
    {
        var entries = new List<GoToEntry>();

        void AddItems(ItemsControl menu, string location)
        {
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                var name = (item.Header as string ?? string.Empty).Replace("_", string.Empty);
                if (item.HasItems)
                    AddItems(item, name);
                else if (item.IsEnabled)
                    entries.Add(new GoToEntry(name, location, item.InputGestureText ?? string.Empty, CanPreview: false,
                        () => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item))));
            }
        }

        AddItems(MenuItemPlugins, string.Empty);
        return entries;
    }

    // ── Coming back from previews ───────────────────────────────────────────

    private GoToOrigin CaptureGoToOrigin() => new()
    {
        Mode = _appMode,
        Tab = MainTabControl.SelectedItem as TabItem,
        PreviousTab = _previousSelectedTab,
        Notebook = _ltCurrentNotebook,
        Section = _ltCurrentSection,
        Page = _ltCurrentPage,
        NotebookIndexId = _ltIndex.CurrentId,
        Notebooks = _ltNotebooks.Select(n => (n, n.CurrentSectionId, n.CurrentPageId)).ToList(),
        Package = _docCurrentPackage,
        Node = _docCurrentNode,
        Packages = _docPackages.Select(p => (p, p.CurrentNodeId)).ToList()
    };

    private void RestoreGoToOrigin(GoToOrigin origin)
    {
        if (origin.Tab != null && MainTabControl.Items.Contains(origin.Tab))
            MainTabControl.SelectedItem = origin.Tab;
        _previousSelectedTab = origin.PreviousTab;

        RestoreLongTermNotes(origin);
        RestoreDocumentation(origin);
        SwitchToMode(origin.Mode, focusEditor: false);
    }

    private void RestoreLongTermNotes(GoToOrigin origin)
    {
        void RestoreIds()
        {
            foreach (var (notebook, sectionId, pageId) in origin.Notebooks)
            {
                notebook.CurrentSectionId = sectionId;
                notebook.CurrentPageId = pageId;
            }
        }

        FlushActiveLongTermPageText();
        RestoreIds();
        _ltCurrentNotebook = origin.Notebook;
        _ltIndex.CurrentId = origin.NotebookIndexId;
        RefreshLtNotebookCombo();

        // Filling the trees selects items in them, which can change the section, the page and the ids.
        _ltCurrentSection = origin.Section;
        _ltCurrentPage = origin.Page;
        RefreshLtSectionsTree();
        _ltCurrentPage = origin.Page;
        RefreshLtPagesTree();
        _ltCurrentPage = origin.Page;
        RestoreIds();
        ShowActiveLongTermPageEditor();
    }

    private void RestoreDocumentation(GoToOrigin origin)
    {
        void RestoreIds()
        {
            foreach (var (package, nodeId) in origin.Packages)
                package.CurrentNodeId = nodeId;
        }

        FlushActiveDocPageText();
        RestoreIds();
        _docCurrentPackage = origin.Package;
        RefreshDocPackageCombo();
        _docCurrentNode = origin.Node;
        RefreshDocTree();
        _docCurrentNode = origin.Node;
        RestoreIds();
        ShowActiveDocPageEditor();
    }

    // ── Settings ────────────────────────────────────────────────────────────

    /// <summary>Reads the settings from the Settings window itself, so new settings are found without adding them here.</summary>
    private static List<(SettingPlace Place, TabItem Tab, FrameworkElement? Label, FrameworkElement? Field)> FindSettings(
        TabControl tabControl)
    {
        var settings = new List<(SettingPlace, TabItem, FrameworkElement?, FrameworkElement?)>();
        foreach (var tab in tabControl.Items.OfType<TabItem>())
        {
            var tabName = tab.Header as string ?? string.Empty;
            settings.Add((new SettingPlace(tabName, string.Empty, string.Empty), tab, null, null));

            // A text that ends with a colon names the next field.
            TextBlock? label = null;
            Walk(tab.Content, string.Empty);

            void Add(string section, string name, FrameworkElement? labelElement, FrameworkElement field)
            {
                settings.Add((new SettingPlace(tabName, section, name.Trim().TrimEnd(':')), tab, labelElement, field));
                label = null;
            }

            void Walk(object? element, string section)
            {
                switch (element)
                {
                    case TextBlock text:
                        if (text.Text.TrimEnd().EndsWith(':'))
                            label = text;
                        break;
                    case CheckBox { Content: string name } checkBox:
                        Add(section, name, checkBox, checkBox);
                        break;
                    case ButtonBase button:
                        // Buttons with only a symbol say what they are for in their tooltip.
                        if (button is { Content: not string, ToolTip: string toolTip })
                            Add(section, toolTip, null, button);
                        break;
                    case TextBox or ComboBox:
                        if (label != null)
                            Add(section, label.Text, label, (FrameworkElement)element);
                        break;
                    case ItemsControl:
                        break;
                    case Expander { Header: string header } expander:
                        Add(section, header, null, expander);
                        Walk(expander.Content, header);
                        break;
                    case DependencyObject parent:
                        foreach (var child in LogicalTreeHelper.GetChildren(parent))
                            Walk(child, section);
                        break;
                }
            }
        }
        return settings;
    }

    /// <summary>The choices in a drop-down list. Plain numbers are left out, they say nothing about the setting.</summary>
    private static List<string> GetSettingChoices(FrameworkElement? field)
        => field is ComboBox box
            ? box.Items.Cast<object>()
                .Select(item => (item is ComboBoxItem { Content: var content } ? content : item) as string ?? string.Empty)
                .Where(choice => choice.Any(char.IsLetter))
                .ToList()
            : [];

    /// <summary>Opens the right tab in the Settings window and shows the setting with its name in bold.</summary>
    private static void ShowSetting(TabControl tabControl, SettingPlace place)
    {
        var (found, tab, label, field) = FindSettings(tabControl).FirstOrDefault(setting => setting.Place == place);
        if (found == null)
            return;

        tab.IsSelected = true;
        if (field == null)
            return;

        for (DependencyObject? parent = field; parent != null; parent = LogicalTreeHelper.GetParent(parent))
        {
            if (parent is Expander expander)
                expander.IsExpanded = true;
        }

        switch (label)
        {
            case TextBlock text:
                text.FontWeight = FontWeights.Bold;
                break;
            case Control control:
                control.FontWeight = FontWeights.Bold;
                break;
        }

        tabControl.UpdateLayout();
        field.BringIntoView();
        label?.BringIntoView();
        field.Focus();
        if (field is TextBox box)
            box.SelectAll();
    }
}
