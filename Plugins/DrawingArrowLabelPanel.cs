using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Noted;

/// <summary>Direction and position of the text on selected arrows, in the left panel.</summary>
internal sealed partial class DrawingWindow
{
    private enum ArrowLabelDirection { Automatic, FollowArrow, Horizontal }

    private TextBlock? _arrowLabelDirectionHeader;
    private ComboBox? _arrowLabelDirectionCombo;
    private TextBlock? _arrowLabelPositionHeader;
    private StackPanel? _arrowLabelPositionPanel;
    private Slider? _arrowLabelPositionSlider;
    private TextBox? _arrowLabelPositionBox;
    private TextBlock? _arrowLabelPositionStart;
    private TextBlock? _arrowLabelPositionEnd;
    /// <summary>True once the current drag or typing has its undo step, so all of it is one undo.</summary>
    private bool _arrowLabelPositionUndoTaken;

    private void BuildArrowLabelControls(Panel panel)
    {
        _arrowLabelDirectionHeader = SectionHeader("Text direction");
        panel.Children.Add(_arrowLabelDirectionHeader);
        _arrowLabelDirectionCombo = new ComboBox
        {
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = "Automatic follows the arrow, but turns the text horizontal when the arrow is steep. "
                + "Change the angle under Settings > Drawing.",
        };
        // Same order as ArrowLabelDirection.
        _arrowLabelDirectionCombo.Items.Add("Automatic (by angle)");
        _arrowLabelDirectionCombo.Items.Add("Follow arrow");
        _arrowLabelDirectionCombo.Items.Add("Horizontal");
        _arrowLabelDirectionCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressPropertyChanges || _arrowLabelDirectionCombo.SelectedIndex < 0) return;
            var direction = (ArrowLabelDirection)_arrowLabelDirectionCombo.SelectedIndex;
            var arrows = _selection.Where(i => i.Kind == "arrow" && i.LabelDirection != direction).ToList();
            if (arrows.Count == 0) return;
            CommitTextEdit();
            SnapshotForUndo();
            foreach (var it in arrows)
                it.LabelDirection = direction;
            Redraw();
        };
        panel.Children.Add(_arrowLabelDirectionCombo);

        _arrowLabelPositionHeader = SectionHeader("Text position");
        panel.Children.Add(_arrowLabelPositionHeader);
        _arrowLabelPositionPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        panel.Children.Add(_arrowLabelPositionPanel);

        var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
        _arrowLabelPositionBox = MakeNumberBox(50, 0, 100, v => SetArrowLabelPosition(v, fromBox: true));
        _arrowLabelPositionBox.Width = 50;
        _arrowLabelPositionBox.GotKeyboardFocus += (_, _) => _arrowLabelPositionUndoTaken = false;
        valueRow.Children.Add(_arrowLabelPositionBox);
        valueRow.Children.Add(new TextBlock { Text = "%", Margin = new Thickness(4, 3, 6, 0) });
        valueRow.Children.Add(BuildArrowLabelMiddleIcon());
        _arrowLabelPositionPanel.Children.Add(valueRow);

        // Leaving out the steps next to 50 makes the slider stick to the middle.
        var steps = new DoubleCollection(Enumerable.Range(0, 101).Where(i => i == 50 || Math.Abs(i - 50) > 3).Select(i => (double)i));
        _arrowLabelPositionSlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = 50,
            Ticks = steps,
            IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true,
            Focusable = false,
            ToolTip = "Drag to move the text along the arrow. It sticks to the middle.",
        };
        _arrowLabelPositionSlider.PreviewMouseLeftButtonDown += (_, _) => _arrowLabelPositionUndoTaken = false;
        _arrowLabelPositionSlider.ValueChanged += (_, e) =>
        {
            if (!_suppressPropertyChanges) SetArrowLabelPosition(e.NewValue);
        };
        _arrowLabelPositionPanel.Children.Add(_arrowLabelPositionSlider);

        // The slider's own ticks are its steps, so the marks for the ends and the middle are separate.
        _arrowLabelPositionPanel.Children.Add(new TickBar
        {
            Placement = TickBarPlacement.Bottom,
            Minimum = 0,
            Maximum = 100,
            Ticks = new DoubleCollection { 0, 50, 100 },
            ReservedSpace = 11, // width of the slider's thumb
            Height = 6,
            Fill = Brushes.DimGray,
        });
        var labels = new Grid();
        TextBlock AddLabel(string text, HorizontalAlignment alignment)
        {
            var label = new TextBlock { Text = text, FontSize = 11, Foreground = Brushes.DimGray, HorizontalAlignment = alignment };
            labels.Children.Add(label);
            return label;
        }
        _arrowLabelPositionStart = AddLabel("Left", HorizontalAlignment.Left);
        AddLabel("Middle", HorizontalAlignment.Center);
        _arrowLabelPositionEnd = AddLabel("Right", HorizontalAlignment.Right);
        _arrowLabelPositionPanel.Children.Add(labels);
    }

    /// <summary>Small icon (two arrows pointing at a center line) that puts the text back in the middle.</summary>
    private FrameworkElement BuildArrowLabelMiddleIcon()
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M8,1 V13 M0.5,7 H5.5 M3.5,5 L5.5,7 L3.5,9 M15.5,7 H10.5 M12.5,5 L10.5,7 L12.5,9"),
            Stroke = Brushes.DimGray,
            StrokeThickness = 1.2,
            Width = 16,
            Height = 14,
        };
        var icon = new Border
        {
            Child = glyph,
            Background = Brushes.Transparent, // the whole square is clickable, not just the lines
            Padding = new Thickness(4, 3, 4, 3),
            Margin = new Thickness(0, 0, 0, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Put the text in the middle",
        };
        var accent = new SolidColorBrush(Color.FromRgb(0x21, 0x96, 0xF3));
        icon.MouseEnter += (_, _) => glyph.Stroke = accent;
        icon.MouseLeave += (_, _) => glyph.Stroke = Brushes.DimGray;
        icon.MouseLeftButtonDown += (_, e) =>
        {
            _arrowLabelPositionUndoTaken = false;
            SetArrowLabelPosition(50);
            e.Handled = true;
        };
        return icon;
    }

    /// <summary>Moves the text of the selected arrows, in percent from the left or upper end.</summary>
    private void SetArrowLabelPosition(double percent, bool fromBox = false)
    {
        var arrows = _selection.Where(i => i.Kind == "arrow").ToList();
        if (arrows.Count == 0) return;
        CommitTextEdit();
        if (!_arrowLabelPositionUndoTaken)
        {
            SnapshotForUndo();
            _arrowLabelPositionUndoTaken = true;
        }
        foreach (var it in arrows)
            it.LabelPosition = IsArrowDrawnBackwards(it) ? 1 - percent / 100 : percent / 100;
        ShowArrowLabelPosition(percent, updateBox: !fromBox);
        Redraw();
    }

    private void ShowArrowLabelPosition(double percent, bool updateBox = true)
    {
        if (_arrowLabelPositionSlider == null || _arrowLabelPositionBox == null) return;
        var wasSuppressed = _suppressPropertyChanges;
        _suppressPropertyChanges = true;
        try
        {
            _arrowLabelPositionSlider.Value = percent;
            if (updateBox)
                _arrowLabelPositionBox.Text = percent.ToString("0.##");
        }
        finally
        {
            _suppressPropertyChanges = wasSuppressed;
        }
    }

    private static bool IsArrowMostlyHorizontal(DrawItem arrow)
        => Math.Abs(arrow.P2.X - arrow.P1.X) >= Math.Abs(arrow.P2.Y - arrow.P1.Y);

    /// <summary>True when the arrow starts at its right (or, if it is mostly vertical, lower) end.
    /// The slider's left side always means the left or upper end, whichever way the arrow was drawn.</summary>
    private static bool IsArrowDrawnBackwards(DrawItem arrow)
    {
        var d = arrow.P2 - arrow.P1;
        return IsArrowMostlyHorizontal(arrow) ? d.X < 0 : d.Y < 0;
    }

    /// <summary>Shows the controls while arrows are selected, with the values of the selected arrow.</summary>
    private void RefreshArrowLabelControls()
    {
        var arrow = SelectionPropertySource() is { Kind: "arrow" } sel ? sel : null;
        SetPropertySectionVisibility(_arrowLabelDirectionHeader, arrow != null);
        SetPropertySectionVisibility(_arrowLabelDirectionCombo, arrow != null);
        SetPropertySectionVisibility(_arrowLabelPositionHeader, arrow != null);
        SetPropertySectionVisibility(_arrowLabelPositionPanel, arrow != null);
        _arrowLabelPositionUndoTaken = false;
        if (arrow == null || _arrowLabelDirectionCombo == null || _arrowLabelPositionStart == null || _arrowLabelPositionEnd == null)
            return;

        var wasSuppressed = _suppressPropertyChanges;
        _suppressPropertyChanges = true;
        try
        {
            _arrowLabelDirectionCombo.SelectedIndex = (int)arrow.LabelDirection;
        }
        finally
        {
            _suppressPropertyChanges = wasSuppressed;
        }
        var horizontal = IsArrowMostlyHorizontal(arrow);
        _arrowLabelPositionStart.Text = horizontal ? "Left" : "Top";
        _arrowLabelPositionEnd.Text = horizontal ? "Right" : "Bottom";
        ShowArrowLabelPosition(Math.Round(100 * (IsArrowDrawnBackwards(arrow) ? 1 - arrow.LabelPosition : arrow.LabelPosition), 2));
    }
}
