namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Element operand value: an address (type + number) or a numeric constant (<see cref="VlxOperandTypes.Constant"/>).</summary>
public sealed record VlxValue(int TypeCode, int Address, decimal? Constant = null)
{
    public bool IsConstant => Constant.HasValue;

    public static VlxValue ForConstant(decimal value) => new(VlxOperandTypes.Constant, 0, value);
}

/// <summary>Binding of an operand to an element: input/output indexes matching the <c>expimp_LdrElmsOprs</c> table.</summary>
public sealed record VlxBindingSpec(VlxValue Value, int InIndex, int OutIndex);

/// <summary>Rung element before placement on the grid.</summary>
public sealed record VlxElementSpec(
    VlxOpcode Opcode,
    int Width,
    IReadOnlyList<VlxBindingSpec> Bindings,
    string MoreParamsText = "");

/// <summary>A position in the series logic of a rung: a single element or a group of parallel (OR) branches.</summary>
public abstract record VlxSeriesItem
{
    private protected VlxSeriesItem()
    {
    }

    public static implicit operator VlxSeriesItem(VlxElementSpec element) => FromVlxElementSpec(element);

    public static VlxSeriesItem FromVlxElementSpec(VlxElementSpec element) => new VlxSingleItem(element);
}

/// <summary>A single element in series.</summary>
public sealed record VlxSingleItem(VlxElementSpec Element) : VlxSeriesItem;

/// <summary>Group of parallel branches; each branch is a chain of series elements, branch 0 lies in the main row.</summary>
public sealed record VlxParallelSpec(IReadOnlyList<IReadOnlyList<VlxElementSpec>> Branches) : VlxSeriesItem;

/// <summary>Rung: comment, series positions (elements and OR groups) and outputs (coils, timers, blocks) stacked in the coil column.</summary>
public sealed record VlxRungSpec(string Comment, IReadOnlyList<VlxSeriesItem> Items, IReadOnlyList<VlxElementSpec> Outputs)
{
    /// <summary>Series rung with one output (compatible with the model preceding parallel branches).</summary>
    public VlxRungSpec(string comment, IReadOnlyList<VlxElementSpec> elements, VlxElementSpec output)
        : this(comment, [.. elements.Select(e => (VlxSeriesItem)new VlxSingleItem(e))], [output])
    {
    }

    /// <summary>All rung elements (including branches and all outputs) in order of occurrence.</summary>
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

/// <summary>Operand information (description text, timer power-up value) stored in <c>expimp_LdrOperands</c>.</summary>
public sealed record VlxOperandInfo(string Description, decimal PresetValue);

/// <summary>A validated subroutine ready to be laid out on the grid.</summary>
public sealed record VlxSubroutineSpec(
    string Name,
    IReadOnlyList<VlxRungSpec> Rungs,
    IReadOnlyDictionary<(int TypeCode, int Address), VlxOperandInfo> OperandInfo);

/// <summary>Operand binding in the plan (row of <c>expimp_LdrElmsOprs</c>).</summary>
public sealed record PlannedBinding(int TypeCode, int Address, int InIndex, int OutIndex);

/// <summary>Plan element (row of <c>expimp_LdrElements</c>), wires included.</summary>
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

/// <summary>Plan rung (row of <c>expimp_LdrStrips</c>); <paramref name="Height"/> goes to <c>LdrStrips.Height</c>.</summary>
public sealed record PlannedStrip(
    int StripId,
    int SequenceNumber,
    string Comment,
    bool IsReturn,
    IReadOnlyList<PlannedElement> Elements,
    int Height = VlxGeometry.StripHeight);

/// <summary>Plan operand (row of <c>expimp_LdrOperands</c>).</summary>
public sealed record PlannedOperand(
    int TypeCode,
    int Address,
    int AddressingType,
    string Description,
    decimal PowerUp);

/// <summary>Complete, pure (database free) plan of the .vlx file content.</summary>
public sealed record VlxPlan(
    string FunctionName,
    IReadOnlyList<PlannedStrip> Strips,
    IReadOnlyList<PlannedOperand> Operands);
