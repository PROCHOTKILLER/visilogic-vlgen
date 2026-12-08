namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Wartość operandu elementu: adres (typ + numer) albo stała liczbowa (<see cref="VlxOperandTypes.Constant"/>).</summary>
public sealed record VlxValue(int TypeCode, int Address, decimal? Constant = null)
{
    public bool IsConstant => Constant.HasValue;

    public static VlxValue ForConstant(decimal value) => new(VlxOperandTypes.Constant, 0, value);
}

/// <summary>Powiązanie operandu z elementem: indeksy wejścia/wyjścia zgodne z tabelą <c>expimp_LdrElmsOprs</c>.</summary>
public sealed record VlxBindingSpec(VlxValue Value, int InIndex, int OutIndex);

/// <summary>Element rungu przed rozmieszczeniem na siatce.</summary>
public sealed record VlxElementSpec(
    VlxOpcode Opcode,
    int Width,
    IReadOnlyList<VlxBindingSpec> Bindings,
    string MoreParamsText = "");

/// <summary>Pozycja logiki szeregowej rungu: pojedynczy element albo grupa gałęzi równoległych (OR).</summary>
public abstract record VlxSeriesItem
{
    private protected VlxSeriesItem()
    {
    }

    public static implicit operator VlxSeriesItem(VlxElementSpec element) => FromVlxElementSpec(element);

    public static VlxSeriesItem FromVlxElementSpec(VlxElementSpec element) => new VlxSingleItem(element);
}

/// <summary>Pojedynczy element w szeregu.</summary>
public sealed record VlxSingleItem(VlxElementSpec Element) : VlxSeriesItem;

/// <summary>Grupa gałęzi równoległych; każda gałąź to ciąg elementów połączonych szeregowo, gałąź 0 leży w rzędzie głównym.</summary>
public sealed record VlxParallelSpec(IReadOnlyList<IReadOnlyList<VlxElementSpec>> Branches) : VlxSeriesItem;

/// <summary>Rung: komentarz, pozycje szeregowe (elementy i grupy OR) oraz wyjścia (cewki, timery, bloki) ułożone w kolumnie cewki.</summary>
public sealed record VlxRungSpec(string Comment, IReadOnlyList<VlxSeriesItem> Items, IReadOnlyList<VlxElementSpec> Outputs)
{
    /// <summary>Rung szeregowy z jednym wyjściem (zgodny z modelem sprzed gałęzi równoległych).</summary>
    public VlxRungSpec(string comment, IReadOnlyList<VlxElementSpec> elements, VlxElementSpec output)
        : this(comment, [.. elements.Select(e => (VlxSeriesItem)new VlxSingleItem(e))], [output])
    {
    }

    /// <summary>Wszystkie elementy rungu (także z gałęzi i wszystkie wyjścia) w kolejności wystąpienia.</summary>
    public IEnumerable<VlxElementSpec> EnumerateElements()
    {
        foreach (var item in Items)
        {
            switch (item)
            {
                case VlxSingleItem single:
                    yield return single.Element;
                    break;
                case VlxParallelSpec parallel:
                    foreach (var element in parallel.Branches.SelectMany(branch => branch))
                    {
                        yield return element;
                    }

                    break;
            }
        }

        foreach (var output in Outputs)
        {
            yield return output;
        }
    }
}

/// <summary>Opis operandu (opis tekstowy, wartość początkowa timera) zapisywany w <c>expimp_LdrOperands</c>.</summary>
public sealed record VlxOperandInfo(string Description, decimal PresetValue);

/// <summary>Zwalidowany podprogram gotowy do rozmieszczenia na siatce.</summary>
public sealed record VlxSubroutineSpec(
    string Name,
    IReadOnlyList<VlxRungSpec> Rungs,
    IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> OperandInfo);

/// <summary>Powiązanie operandu w planie (wiersz <c>expimp_LdrElmsOprs</c>).</summary>
public sealed record PlannedBinding(int TypeCode, int Address, int InIndex, int OutIndex);

/// <summary>Element planu (wiersz <c>expimp_LdrElements</c>), także przewody.</summary>
public sealed record PlannedElement(
    int ElementId,
    int StripId,
    int ElementType,
    int Xs,
    int Ys,
    int Dx,
    int Dy,
    string MoreParamsText,
    IReadOnlyList<PlannedBinding> Bindings,
    int Flow = 0);

/// <summary>Rung planu (wiersz <c>expimp_LdrStrips</c>); <paramref name="Height"/> trafia do <c>LdrStrips.Height</c>.</summary>
public sealed record PlannedStrip(
    int StripId,
    int SequenceNumber,
    string Comment,
    bool IsReturn,
    IReadOnlyList<PlannedElement> Elements,
    int Height = VlxGeometry.StripHeight);

/// <summary>Operand planu (wiersz <c>expimp_LdrOperands</c>).</summary>
public sealed record PlannedOperand(
    int TypeCode,
    int Address,
    int AddressingType,
    string Description,
    decimal PowerUp);

/// <summary>Kompletny, czysty (bez bazy danych) plan zawartości pliku .vlx.</summary>
public sealed record VlxPlan(
    string FunctionName,
    IReadOnlyList<PlannedStrip> Strips,
    IReadOnlyList<PlannedOperand> Operands);
