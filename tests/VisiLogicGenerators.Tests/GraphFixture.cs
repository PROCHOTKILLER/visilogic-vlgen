using VisiLogicGenerators.Core.Inspection;

namespace VisiLogicGenerators.Tests;

/// <summary>Small builder of database snapshots for the graph and impact tests.</summary>
internal sealed class GraphFixture
{
    public const int Contact = 200;
    public const int Coil = 204;

    private readonly List<LadderStripRow> strips = [];
    private readonly List<LadderElementRow> elements = [];
    private readonly List<LadderBindingRow> bindings = [];
    private int nextElement = 100;

    public List<LadderFunctionRow> Functions { get; } = [new LadderFunctionRow(1, "Main", 3)];

    public List<OperandRow> Operands { get; } = [];

    public List<PageRow> Pages { get; } = [];

    public List<HmiElementRow> HmiElements { get; } = [];

    public List<HmiOperandRow> HmiOperands { get; } = [];

    public List<OperandRefRow> OperandRefs { get; } = [];

    public List<HwElementRow> HwElements { get; } = [];

    public List<HwOperandRow> HwOperands { get; } = [];

    public static (int Type, int Address, int In, int Out) In(int type, int address, int pin = 1) => (type, address, pin, 0);

    public static (int Type, int Address, int In, int Out) Out(int type, int address, int pin = 1) => (type, address, 0, pin);

    public GraphFixture Rung(int stripId, int funcId = 1, string? comment = null)
    {
        strips.Add(new LadderStripRow(stripId, funcId, stripId, false, comment, null, 14));
        return this;
    }

    public GraphFixture Element(int stripId, int code, params (int Type, int Address, int In, int Out)[] pins)
    {
        var id = nextElement++;
        elements.Add(new LadderElementRow(id, stripId, code, id, 0, 4, 1, 0));
        foreach (var pin in pins)
        {
            bindings.Add(new LadderBindingRow(id, pin.Type, pin.Address, pin.In, pin.Out));
        }

        return this;
    }

    /// <summary>Rung with a contact on <paramref name="read"/> and a direct coil on <paramref name="written"/>.</summary>
    public GraphFixture Logic(int stripId, (int Type, int Address) read, (int Type, int Address) written, int funcId = 1) =>
        Rung(stripId, funcId)
            .Element(stripId, Contact, In(read.Type, read.Address))
            .Element(stripId, Coil, Out(written.Type, written.Address));

    public InspectionSnapshot Snapshot(bool reversed = false) => new()
    {
        LadderFunctions = Order(Functions, reversed),
        LadderStrips = Order(strips, reversed),
        LadderElements = Order(elements, reversed),
        LadderBindings = Order(bindings, reversed),
        Operands = Order(Operands, reversed),
        Pages = Order(Pages, reversed),
        HmiElements = Order(HmiElements, reversed),
        HmiOperands = Order(HmiOperands, reversed),
        OperandRefs = Order(OperandRefs, reversed),
        HwElements = Order(HwElements, reversed),
        HwOperands = Order(HwOperands, reversed),
    };

    private static List<T> Order<T>(List<T> rows, bool reversed)
    {
        var copy = new List<T>(rows);
        if (reversed)
        {
            copy.Reverse();
        }

        return copy;
    }
}
