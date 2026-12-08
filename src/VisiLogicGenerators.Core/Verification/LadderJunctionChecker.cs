using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Verification;

/// <summary>Element rungu w postaci samej geometrii (współrzędne siatki), niezależnej od źródła danych (.vlx albo .vlp).</summary>
public readonly record struct LadderGeometryElement(int ElementId, int ElementType, int Xs, int Ys, int Dx, int Dy);

/// <summary>Wykryta nieszczelność połączenia pionowego w jednym rungu.</summary>
public sealed record LadderJunctionIssue(int ElementId, string Message);

/// <summary>Sprawdza, czy linie pionowe (101) łączą się z liniami poziomymi i elementami zgodnie z zasadą podziału w punkcie styku.</summary>
public static class LadderJunctionChecker
{
    // [ARCHITEKTURA I ADR]
    // Reguła wynika z odczytu K9 (23 rungi z liniami 101): każdy koniec odcinka 101 leży w punkcie, w którym kończy się albo zaczyna
    // linia 100, albo przy lewej lub prawej krawędzi elementu w tym samym rzędzie; linie 100 są dzielone w kolumnie styku.
    // Sprawdzenie jest wspólne dla weryfikatora .vlx (VLX037) i .vlp (PRJ125), dlatego działa na czystych współrzędnych.

    /// <summary>Szerokość przyjmowana dla elementu o nieznanej szerokości (zapas bezpieczny: mniej fałszywych ostrzeżeń).</summary>
    private const int UnknownWidthTolerance = 17;

    /// <summary>Zwraca nieszczelności dla elementów jednego rungu.</summary>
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
                        $"odcinek 101 w kolumnie {vertical.Xs}: koniec w rzędzie {row} nie dotyka końca linii 100 ani krawędzi elementu"));
                }

                if (elements.Any(e => e.ElementType == (int)VlxOpcode.WireHorizontal && e.Ys == row && e.Xs < vertical.Xs && vertical.Xs < e.Xs + e.Dx))
                {
                    issues.Add(new LadderJunctionIssue(
                        vertical.ElementId,
                        $"linia 100 przechodzi przez punkt styku odcinka 101 (kolumna {vertical.Xs}, rząd {row}) bez podziału"));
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
