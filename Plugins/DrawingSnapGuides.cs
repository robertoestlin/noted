using System.Windows;

namespace Noted;

/// <summary>draw.io-style alignment and equal-spacing snap while moving shapes.</summary>
internal static class DrawingSnapGuides
{
    public const double DefaultSnapDistance = 8;
    public const double SpacingGuideOffset = 14;
    public const double SpacingCapLength = 7;
    private const double GapMatchTolerance = 3;
    private const double SameAlignmentTolerance = 0.5;

    public readonly struct GuideLine
    {
        public bool IsVertical { get; init; }
        public bool IsSpacing { get; init; }
        public double Position { get; init; }
        public double Start { get; init; }
        public double End { get; init; }
    }

    /// <param name="otherBounds">Everything the moved shape can line up with.</param>
    /// <param name="spacingBounds">The shapes to space evenly against. Leave out arrows and lines: their
    /// bounds cover the gaps between the shapes they connect, which hides those gaps.</param>
    public static (double Dx, double Dy, IReadOnlyList<GuideLine> Guides) AdjustMove(
        double dx,
        double dy,
        Rect movingBounds,
        IReadOnlyList<Rect> otherBounds,
        IReadOnlyList<Rect> spacingBounds,
        double snapDistance = DefaultSnapDistance)
    {
        if (movingBounds.Width <= 0 && movingBounds.Height <= 0)
            return (dx, dy, Array.Empty<GuideLine>());

        var others = otherBounds
            .Where(r => r.Width > 0.5 || r.Height > 0.5)
            .ToList();
        if (others.Count == 0)
            return (dx, dy, Array.Empty<GuideLine>());

        var guides = new List<GuideLine>();
        var vSpan = ComputeVerticalSpan(movingBounds, others);
        var hSpan = ComputeHorizontalSpan(movingBounds, others);

        var proposed = Offset(movingBounds, dx, dy);
        var snapDx = SnapAlignAxis(proposed, others, vertical: false, snapDistance, guides, vSpan);
        proposed = Offset(movingBounds, dx + snapDx, dy);
        var snapDy = SnapAlignAxis(proposed, others, vertical: true, snapDistance, guides, hSpan);

        proposed = Offset(movingBounds, dx + snapDx, dy + snapDy);
        var spacingShapes = spacingBounds.Where(r => r.Width > 0.5 || r.Height > 0.5).ToList();
        var sameRow = spacingShapes.Where(r => OverlapsVertically(r, proposed)).ToList();
        var sameColumn = spacingShapes.Where(r => OverlapsHorizontally(r, proposed)).ToList();
        var (spaceDx, horizontalGap) = SnapSpacingHorizontal(proposed, sameRow, snapDistance);
        var (spaceDy, verticalGap) = SnapSpacingVertical(proposed, sameColumn, snapDistance);

        // Even spacing wins over lining up, so drop the lines the shape was just moved away from.
        if (Math.Abs(spaceDx) > SameAlignmentTolerance)
            guides.RemoveAll(g => g.IsVertical);
        if (Math.Abs(spaceDy) > SameAlignmentTolerance)
            guides.RemoveAll(g => !g.IsVertical);

        // Measure from where the shape ends up and not from the mouse, so that all the equal gaps
        // stay marked for as long as the shape sticks.
        var snapped = Offset(proposed, spaceDx, spaceDy);
        if (horizontalGap is { } hGap)
            AddMatchingHorizontalSpacingGuides(sameRow.Append(snapped).OrderBy(r => r.Left).ToList(), hGap, guides);
        if (verticalGap is { } vGap)
            AddMatchingVerticalSpacingGuides(sameColumn.Append(snapped).OrderBy(r => r.Top).ToList(), vGap, guides);

        return (dx + snapDx + spaceDx, dy + snapDy + spaceDy, guides);
    }

    private static bool OverlapsVertically(Rect a, Rect b)
        => a.Top < b.Bottom && b.Top < a.Bottom;

    private static bool OverlapsHorizontally(Rect a, Rect b)
        => a.Left < b.Right && b.Left < a.Right;

    /// <summary>
    /// Sticky-snap step: combine raw mouse delta with previously held-back motion,
    /// run the snap engine, and report the applied delta plus the new held-back motion.
    /// Reversing direction releases the held motion so the snap doesn't fight a clear reversal.
    /// </summary>
    public static (double Dx, double Dy, double NextHeldDx, double NextHeldDy, IReadOnlyList<GuideLine> Guides) StickyStep(
        double rawDx,
        double rawDy,
        double heldDx,
        double heldDy,
        Rect movingBounds,
        IReadOnlyList<Rect> otherBounds,
        IReadOnlyList<Rect> spacingBounds,
        double snapDistance = DefaultSnapDistance)
    {
        if (Math.Sign(rawDx) != 0 && Math.Sign(heldDx) != 0 && Math.Sign(rawDx) != Math.Sign(heldDx))
            heldDx = 0;
        if (Math.Sign(rawDy) != 0 && Math.Sign(heldDy) != 0 && Math.Sign(rawDy) != Math.Sign(heldDy))
            heldDy = 0;

        var intentDx = rawDx + heldDx;
        var intentDy = rawDy + heldDy;
        var (snappedDx, snappedDy, guides) = AdjustMove(intentDx, intentDy, movingBounds, otherBounds, spacingBounds, snapDistance);
        var nextHeldDx = intentDx - snappedDx;
        var nextHeldDy = intentDy - snappedDy;
        return (snappedDx, snappedDy, nextHeldDx, nextHeldDy, guides);
    }

    public static bool IsSnapEngaged(double heldDx, double heldDy)
        => Math.Abs(heldDx) > 0.001 || Math.Abs(heldDy) > 0.001;

    private static Rect Offset(Rect r, double dx, double dy)
        => new(r.X + dx, r.Y + dy, r.Width, r.Height);

    private static (double Top, double Bottom) ComputeVerticalSpan(Rect moving, List<Rect> others)
    {
        var top = moving.Top;
        var bottom = moving.Bottom;
        foreach (var r in others)
        {
            top = Math.Min(top, r.Top);
            bottom = Math.Max(bottom, r.Bottom);
        }
        return (top, bottom);
    }

    private static (double Left, double Right) ComputeHorizontalSpan(Rect moving, List<Rect> others)
    {
        var left = moving.Left;
        var right = moving.Right;
        foreach (var r in others)
        {
            left = Math.Min(left, r.Left);
            right = Math.Max(right, r.Right);
        }
        return (left, right);
    }

    private enum AlignEdgeKind { Min, Mid, Max }

    private static bool IsCompatibleAlignPair(AlignEdgeKind moving, AlignEdgeKind target)
    {
        if (moving == AlignEdgeKind.Mid || target == AlignEdgeKind.Mid)
            return moving == AlignEdgeKind.Mid && target == AlignEdgeKind.Mid;
        if (moving == AlignEdgeKind.Min && target == AlignEdgeKind.Max)
            return false;
        if (moving == AlignEdgeKind.Max && target == AlignEdgeKind.Min)
            return false;
        return true;
    }

    private static double SnapAlignAxis(
        Rect proposed,
        List<Rect> others,
        bool vertical,
        double snapDistance,
        List<GuideLine> guides,
        (double Start, double End) span)
    {
        (double Pos, AlignEdgeKind Kind)[] movingEdges = vertical
            ?
            [
                (proposed.Top, AlignEdgeKind.Min),
                (proposed.Top + proposed.Height / 2, AlignEdgeKind.Mid),
                (proposed.Bottom, AlignEdgeKind.Max),
            ]
            :
            [
                (proposed.Left, AlignEdgeKind.Min),
                (proposed.Left + proposed.Width / 2, AlignEdgeKind.Mid),
                (proposed.Right, AlignEdgeKind.Max),
            ];

        var matches = new List<(double Delta, double Target, AlignEdgeKind Kind, int Other)>();
        foreach (var (edge, movingKind) in movingEdges)
        {
            for (var i = 0; i < others.Count; i++)
            {
                var r = others[i];
                (double Pos, AlignEdgeKind Kind)[] targets = vertical
                    ?
                    [
                        (r.Top, AlignEdgeKind.Min),
                        (r.Top + r.Height / 2, AlignEdgeKind.Mid),
                        (r.Bottom, AlignEdgeKind.Max),
                    ]
                    :
                    [
                        (r.Left, AlignEdgeKind.Min),
                        (r.Left + r.Width / 2, AlignEdgeKind.Mid),
                        (r.Right, AlignEdgeKind.Max),
                    ];

                foreach (var (target, targetKind) in targets)
                {
                    if (!IsCompatibleAlignPair(movingKind, targetKind))
                        continue;

                    var delta = target - edge;
                    if (Math.Abs(delta) <= snapDistance)
                        matches.Add((delta, target, movingKind, i));
                }
            }
        }

        if (matches.Count == 0)
            return 0;

        // Shapes of the same size line up at top, center and bottom at once. Centers win when the
        // matches are this close.
        var nearest = matches.Min(m => Math.Abs(m.Delta));
        var best = matches
            .Where(m => Math.Abs(m.Delta) - nearest <= SameAlignmentTolerance)
            .OrderByDescending(m => m.Kind == AlignEdgeKind.Mid)
            .ThenBy(m => Math.Abs(m.Delta))
            .First();

        var aligned = matches
            .Where(m => Math.Abs(m.Delta - best.Delta) <= SameAlignmentTolerance)
            .OrderBy(m => Math.Abs(m.Delta - best.Delta))
            .ToList();

        // An outer line only adds something when it marks a shape that isn't centered as well.
        var centered = aligned.Where(m => m.Kind == AlignEdgeKind.Mid).Select(m => m.Other).ToHashSet();
        var shown = aligned
            .Where(m => m.Kind == AlignEdgeKind.Mid || !centered.Contains(m.Other));

        var positions = new List<double>();
        foreach (var match in shown)
        {
            if (positions.Any(p => Math.Abs(p - match.Target) <= 2 * SameAlignmentTolerance))
                continue;
            positions.Add(match.Target);
            guides.Add(new GuideLine
            {
                IsVertical = !vertical,
                Position = match.Target,
                Start = span.Start,
                End = span.End,
            });
        }

        return best.Delta;
    }

    private readonly struct GapPair
    {
        public double Size { get; init; }
        public Rect First { get; init; }
        public Rect Second { get; init; }
    }

    /// <summary>Returns how far to move, and the gap size that was matched (null when nothing is near).</summary>
    private static (double Delta, double? Gap) SnapSpacingHorizontal(Rect proposed, List<Rect> others, double snapDistance)
    {
        var sorted = others.OrderBy(r => r.Left).ToList();
        var gaps = new List<GapPair>();
        for (var i = 0; i < sorted.Count - 1; i++)
        {
            var size = sorted[i + 1].Left - sorted[i].Right;
            if (size >= 1)
                gaps.Add(new GapPair { Size = size, First = sorted[i], Second = sorted[i + 1] });
        }

        double? bestDx = null;
        double? matched = null;
        foreach (var gap in gaps)
        {
            var before = bestDx;
            ConsiderSnap(proposed.Left, gap.First.Right + gap.Size, snapDistance, ref bestDx);
            if (bestDx != before) matched = gap.Size;
            before = bestDx;
            ConsiderSnap(proposed.Left, gap.Second.Right + gap.Size, snapDistance, ref bestDx);
            if (bestDx != before) matched = gap.Size;
            before = bestDx;
            ConsiderSnap(proposed.Left, gap.First.Left - gap.Size - proposed.Width, snapDistance, ref bestDx);
            if (bestDx != before) matched = gap.Size;

            // In the middle of the gap, with the same space on both sides.
            var half = (gap.Size - proposed.Width) / 2;
            if (half < 1) continue;
            before = bestDx;
            ConsiderSnap(proposed.Left, gap.First.Right + half, snapDistance, ref bestDx);
            if (bestDx != before) matched = half;
        }

        var allHorizontal = others.Append(proposed).OrderBy(r => r.Left).ToList();
        for (var i = 0; i < allHorizontal.Count - 2; i++)
        {
            var g1 = allHorizontal[i + 1].Left - allHorizontal[i].Right;
            var g2 = allHorizontal[i + 2].Left - allHorizontal[i + 1].Right;
            if (g1 < 1 || Math.Abs(g1 - g2) > GapMatchTolerance) continue;

            var targetLeft = allHorizontal[i + 2].Right + g1;
            var tripleDelta = targetLeft - proposed.Left;
            if (Math.Abs(tripleDelta) <= snapDistance
                && (bestDx == null || Math.Abs(tripleDelta) < Math.Abs(bestDx.Value)))
            {
                bestDx = tripleDelta;
                matched = g1;
            }
        }

        return (bestDx ?? 0, matched);
    }

    /// <summary>Returns how far to move, and the gap size that was matched (null when nothing is near).</summary>
    private static (double Delta, double? Gap) SnapSpacingVertical(Rect proposed, List<Rect> others, double snapDistance)
    {
        var sorted = others.OrderBy(r => r.Top).ToList();
        var gaps = new List<GapPair>();
        for (var i = 0; i < sorted.Count - 1; i++)
        {
            var size = sorted[i + 1].Top - sorted[i].Bottom;
            if (size >= 1)
                gaps.Add(new GapPair { Size = size, First = sorted[i], Second = sorted[i + 1] });
        }

        double? bestDy = null;
        double? matched = null;
        foreach (var gap in gaps)
        {
            var before = bestDy;
            ConsiderSnap(proposed.Top, gap.First.Bottom + gap.Size, snapDistance, ref bestDy);
            if (bestDy != before) matched = gap.Size;
            before = bestDy;
            ConsiderSnap(proposed.Top, gap.Second.Bottom + gap.Size, snapDistance, ref bestDy);
            if (bestDy != before) matched = gap.Size;
            before = bestDy;
            ConsiderSnap(proposed.Top, gap.First.Top - gap.Size - proposed.Height, snapDistance, ref bestDy);
            if (bestDy != before) matched = gap.Size;

            // In the middle of the gap, with the same space on both sides.
            var half = (gap.Size - proposed.Height) / 2;
            if (half < 1) continue;
            before = bestDy;
            ConsiderSnap(proposed.Top, gap.First.Bottom + half, snapDistance, ref bestDy);
            if (bestDy != before) matched = half;
        }

        var allVertical = others.Append(proposed).OrderBy(r => r.Top).ToList();
        for (var i = 0; i < allVertical.Count - 2; i++)
        {
            var g1 = allVertical[i + 1].Top - allVertical[i].Bottom;
            var g2 = allVertical[i + 2].Top - allVertical[i + 1].Bottom;
            if (g1 < 1 || Math.Abs(g1 - g2) > GapMatchTolerance) continue;

            var targetTop = allVertical[i + 2].Bottom + g1;
            var tripleDelta = targetTop - proposed.Top;
            if (Math.Abs(tripleDelta) <= snapDistance
                && (bestDy == null || Math.Abs(tripleDelta) < Math.Abs(bestDy.Value)))
            {
                bestDy = tripleDelta;
                matched = g1;
            }
        }

        return (bestDy ?? 0, matched);
    }

    private static bool ConsiderSnap(double edge, double target, double snapDistance, ref double? bestDelta)
    {
        var delta = target - edge;
        if (Math.Abs(delta) > snapDistance) return false;
        if (bestDelta == null || Math.Abs(delta) < Math.Abs(bestDelta.Value))
            bestDelta = delta;
        return true;
    }

    private static void AddMatchingHorizontalSpacingGuides(List<Rect> sortedByLeft, double referenceGap, List<GuideLine> guides)
    {
        var matching = new List<(Rect First, Rect Second)>();
        for (var i = 0; i < sortedByLeft.Count - 1; i++)
        {
            var gap = sortedByLeft[i + 1].Left - sortedByLeft[i].Right;
            if (gap >= 1 && Math.Abs(gap - referenceGap) <= GapMatchTolerance)
                matching.Add((sortedByLeft[i], sortedByLeft[i + 1]));
        }

        // One gap on its own is not equal to anything.
        if (matching.Count < 2)
            return;
        foreach (var (first, second) in matching)
            AddHorizontalSpacingGuide(guides, first, second);
    }

    private static void AddMatchingVerticalSpacingGuides(List<Rect> sortedByTop, double referenceGap, List<GuideLine> guides)
    {
        var matching = new List<(Rect First, Rect Second)>();
        for (var i = 0; i < sortedByTop.Count - 1; i++)
        {
            var gap = sortedByTop[i + 1].Top - sortedByTop[i].Bottom;
            if (gap >= 1 && Math.Abs(gap - referenceGap) <= GapMatchTolerance)
                matching.Add((sortedByTop[i], sortedByTop[i + 1]));
        }

        // One gap on its own is not equal to anything.
        if (matching.Count < 2)
            return;
        foreach (var (first, second) in matching)
            AddVerticalSpacingGuide(guides, first, second);
    }

    private static void AddHorizontalSpacingGuide(List<GuideLine> guides, Rect leftObject, Rect rightObject)
    {
        var gapStart = leftObject.Right;
        var gapEnd = rightObject.Left;
        if (gapEnd - gapStart < 1) return;
        guides.Add(new GuideLine
        {
            IsVertical = false,
            IsSpacing = true,
            Position = Math.Max(leftObject.Bottom, rightObject.Bottom) + SpacingGuideOffset,
            Start = gapStart,
            End = gapEnd,
        });
    }

    private static void AddVerticalSpacingGuide(List<GuideLine> guides, Rect topObject, Rect bottomObject)
    {
        var gapStart = topObject.Bottom;
        var gapEnd = bottomObject.Top;
        if (gapEnd - gapStart < 1) return;
        guides.Add(new GuideLine
        {
            IsVertical = true,
            IsSpacing = true,
            Position = Math.Max(topObject.Right, bottomObject.Right) + SpacingGuideOffset,
            Start = gapStart,
            End = gapEnd,
        });
    }
}
