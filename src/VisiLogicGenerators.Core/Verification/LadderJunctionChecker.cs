using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>A rung element as geometry only (grid coordinates), independent of the data source (.vlx or .vlp).</summary>
public readonly record struct LadderGeometryElement(int ElementId, int ElementType, int Xs, int Ys, int Dx, int Dy);

/// <summary>A detected gap of a vertical connection in one rung.</summary>
public sealed record LadderJunctionIssue(int ElementId, string Message);

/// <summary>Checks that vertical lines (101) connect to horizontal lines and elements according to the rule of splitting at the junction point.</summary>
public static class LadderJunctionChecker
{
    // [ARCHITECTURE AND ADR]
    // The rule follows from reading K9 (23 rungs with lines 101): each end of a segment 101 lies at a point where a line 100 ends
    // or starts, or at the left or right edge of an element in the same row; lines 100 are split in the junction column.
    // The check is shared by the .vlx verifier (VLX037) and the .vlp verifier (PRJ125), therefore it works on pure coordinates.

    /// <summary>Width assumed for an element of unknown width (a safe margin: fewer false warnings).</summary>
    private const int UnknownWidthTolerance = 17;

    /// <summary>Returns the gaps for the elements of one rung.</summary>
    public static IReadOnlyList<LadderJunctionIssue> Check(IReadOnlyList<LadderGeometryElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);

        var issues = new List<LadderJunctionIssue>();
        foreach (var vertical in elements.Where(e => e.ElementType == (int)VlxOpcode.WireVertical && e.Dy > 0))
        {
            foreach (var row in new[] { vertical.Ys, vertical.Ys + vertical.Dy })
            {
                if (!Touches(elements, vertical, row))
                {
                    issues.Add(new LadderJunctionIssue(
                        vertical.ElementId,
                        Msg.Format(CoreText.Verification_JunctionSegmentEnd, vertical.Xs, row)));
                }

                if (elements.Any(e => e.ElementType == (int)VlxOpcode.WireHorizontal && e.Ys == row && e.Xs < vertical.Xs && vertical.Xs < e.Xs + e.Dx))
                {
                    issues.Add(new LadderJunctionIssue(
                        vertical.ElementId,
                        Msg.Format(CoreText.Verification_JunctionUnsplitLine, vertical.Xs, row)));
                }
            }
        }

        return issues;
    }

    private static bool Touches(IReadOnlyList<LadderGeometryElement> elements, LadderGeometryElement vertical, int row)
    {
        var column = vertical.Xs;
        foreach (var other in elements)
        {
            if (other.ElementId == vertical.ElementId && other.ElementType == vertical.ElementType)
            {
                continue;
            }

            switch (other.ElementType)
            {
                case (int)VlxOpcode.WireHorizontal:
                    if (other.Ys == row && (other.Xs == column || other.Xs + other.Dx == column))
                    {
                        return true;
                    }

                    break;
                case (int)VlxOpcode.WireVertical:
                    if (other.Xs == column && (other.Ys == row || other.Ys + other.Dy == row))
                    {
                        return true;
                    }

                    break;
                default:
                    if (other.Ys == row && TouchesElementEdge(other, column))
                    {
                        return true;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool TouchesElementEdge(LadderGeometryElement element, int column)
    {
        if (element.Xs == column)
        {
            return true;
        }

        return VlxGeometry.WidthOf(element.ElementType) is { } width
            ? element.Xs + width == column
            : column > element.Xs && column <= element.Xs + UnknownWidthTolerance;
    }
}
