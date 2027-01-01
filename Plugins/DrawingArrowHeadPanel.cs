using System.Windows;
using System.Windows.Controls;

namespace Noted;

/// <summary>Which ends of an arrow have a head, in the left panel.</summary>
internal sealed partial class DrawingWindow
{
    private static readonly string[] ArrowHeadChoicesHorizontal = { "None", "Left", "Right", "Both ends" };
    private static readonly string[] ArrowHeadChoicesVertical = { "None", "Top", "Bottom", "Both ends" };
    /// <summary>For arrows not drawn yet, in the same order as <see cref="ArrowHeadStyle"/>.</summary>
    private static readonly string[] ArrowHeadChoicesNew = { "None", "One end", "Both ends" };

    private const string ArrowHeadToolTip =
        "Which ends of the arrow have a head (E): the way it was drawn, both ends, the opposite way, none";

    private void BuildArrowHeadControls(Panel panel)
    {
        _arrowStyleHeader = SectionHeader("Arrowheads");
        _arrowStyleHeader.ToolTip = ArrowHeadToolTip;
        panel.Children.Add(_arrowStyleHeader);
        _arrowHeadCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 4), ToolTip = ArrowHeadToolTip };
        _arrowHeadCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressPropertyChanges || _arrowHeadCombo.SelectedIndex < 0) return;
            OnArrowHeadChosen(_arrowHeadCombo.SelectedIndex);
        };
        panel.Children.Add(_arrowHeadCombo);
        RefreshArrowHeadControls();
    }

    private void OnArrowHeadChosen(int choice)
    {
        var arrows = _selection.Where(i => i.Kind == "arrow").ToList();
        if (arrows.Count == 0)
        {
            _arrowHead = (ArrowHeadStyle)choice;
            PersistLooseStyleFromCurrent();
            return;
        }

        _arrowHead = choice switch
        {
            0 => ArrowHeadStyle.None,
            3 => ArrowHeadStyle.Double,
            _ => ArrowHeadStyle.Simple,
        };
        var changed = arrows.Where(i => ArrowHeadChoice(i) != choice).ToList();
        if (changed.Count == 0) return;
        CommitTextEdit();
        SnapshotForUndo();
        foreach (var it in changed)
        {
            it.ArrowHead = _arrowHead;
            if (_arrowHead == ArrowHeadStyle.Simple)
                it.SimpleHeadAtP2 = (choice == 2) != IsArrowDrawnBackwards(it);
        }
        Redraw();
    }

    /// <summary>The E key: the way the arrow was drawn, both ends, the opposite way, none, and around again.
    /// Several arrows follow the first one, each in the direction it was drawn.</summary>
    private void CycleArrowHeads()
    {
        var arrows = _selection.Where(i => i.Kind == "arrow").ToList();
        if (arrows.Count == 0) return;

        var first = arrows[0];
        var (head, asDrawn) = first.ArrowHead switch
        {
            ArrowHeadStyle.None => (ArrowHeadStyle.Simple, true),
            ArrowHeadStyle.Double => (ArrowHeadStyle.Simple, false),
            _ when first.SimpleHeadAtP2 == first.DrawnTowardP2 => (ArrowHeadStyle.Double, true),
            _ => (ArrowHeadStyle.None, true),
        };

        CommitTextEdit();
        SnapshotForUndo();
        _arrowHead = head;
        foreach (var it in arrows)
        {
            it.ArrowHead = head;
            it.SimpleHeadAtP2 = it.DrawnTowardP2 == asDrawn;
        }
        RefreshArrowHeadControls();
        Redraw();
    }

    /// <summary>The arrow's place in the list: none, left or upper end, right or lower end, both.</summary>
    private static int ArrowHeadChoice(DrawItem arrow) => arrow.ArrowHead switch
    {
        ArrowHeadStyle.None => 0,
        ArrowHeadStyle.Double => 3,
        _ => arrow.SimpleHeadAtP2 != IsArrowDrawnBackwards(arrow) ? 2 : 1,
    };

    /// <summary>Shows the heads of the selected arrows, named after how the arrow lies right now.
    /// Nothing is chosen when the selected arrows differ, so any choice can be applied to all.</summary>
    private void RefreshArrowHeadControls()
    {
        if (_arrowHeadCombo == null) return;
        var arrow = SelectionPropertySource() is { Kind: "arrow" } sel ? sel : null;
        var names = arrow == null ? ArrowHeadChoicesNew
            : IsArrowMostlyHorizontal(arrow) ? ArrowHeadChoicesHorizontal
            : ArrowHeadChoicesVertical;
        var choice = arrow == null ? (int)_arrowHead : ArrowHeadChoice(arrow);
        if (arrow != null && _selection.Any(i => ArrowHeadChoice(i) != choice))
            choice = -1;

        var wasSuppressed = _suppressPropertyChanges;
        _suppressPropertyChanges = true;
        try
        {
            if (!ReferenceEquals(_arrowHeadCombo.ItemsSource, names))
                _arrowHeadCombo.ItemsSource = names;
            _arrowHeadCombo.SelectedIndex = choice;
        }
        finally
        {
            _suppressPropertyChanges = wasSuppressed;
        }
    }
}
