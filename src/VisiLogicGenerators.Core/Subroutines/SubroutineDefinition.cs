using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Operands;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Subroutines;

/// <summary>Subroutine operand description: text and (for timers) the power-up value.</summary>
[Description("Description of an operand used in the subroutine: description text and (for a timer) the preset value.")]
public sealed class SubroutineOperandDefinition
{
    [Description("Operand address: type MB, SB, MI, SI, ML, SL, MF, I, O, T, C, MDW or SDW and number 0..8191, e.g. 'MB 20' or 'T 1'.")]
    public string? Address { get; set; }

    [Description("Operand description, max. 50 characters; empty is allowed.")]
    public string? Description { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("Timer preset value (number >= 0, e.g. 50); only for operands of type T.")]
    public string? Preset { get; set; }
}

/// <summary>A rung element in the JSON file; the fields used depend on <see cref="Type"/> (contact, compare, math, store, inc, dec, linearize, call, coil, timer).</summary>
[Description("Rung element; the fields used depend on 'type'. A constant value is a text that does not start with a letter (e.g. 100) and is allowed only in read fields (left, right, source, x1, y1, x2, y2).")]
public sealed class ElementDefinition
{
    [Description("Element type: contact, compare, math, store, inc, dec, linearize, call or parallel (group of parallel OR branches, only among series elements, field 'branches'); in the output field: coil or timer; in the outputs field: coil, timer, store, math, inc, dec, call (linearize only as the sole output).")]
    public string? Type { get; set; }

    [Description("Element variant. contact: no (default), nc, rising, falling. coil: direct (default), inverted, set, reset, toggle. compare (required): lt, gt, eq, le, ge, ne. math (required): add, sub, mul, div, mod. Other types do not use this field.")]
    public string? Kind { get; set; }

    [Description("Element operand. contact: bit MB, SB, I, O, T or C. coil: bit MB, SB or O. timer: T operand. inc and dec: numeric operand (not a bit).")]
    public string? Operand { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("compare, math: left argument; numeric operand (not a bit) or numeric constant.")]
    public string? Left { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("compare, math: right argument; numeric operand (not a bit) or numeric constant.")]
    public string? Right { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("store: source; numeric operand (not a bit) or numeric constant.")]
    public string? Source { get; set; }

    [Description("math, store, linearize: write target; numeric operand (not a bit), no constants.")]
    public string? Destination { get; set; }

    [Description("linearize: input X; numeric operand (not a bit), no constants.")]
    public string? Input { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: X1, numeric constant; must differ from x2.")]
    public string? X1 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: Y1, numeric constant.")]
    public string? Y1 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: X2, numeric constant; must differ from x1.")]
    public string? X2 { get; set; }

    [JsonConverter(typeof(FlexibleTextConverter))]
    [Description("linearize: Y2, numeric constant.")]
    public string? Y2 { get; set; }

    [Description("call: name of the called subroutine, 1..50 characters without control characters.")]
    public string? Name { get; set; }

    [Description("parallel: at least 2 parallel (OR) branches. The first branch lies in the main row, the following ones below. A branch may contain only contact and compare elements; nested branches are not supported.")]
    public List<BranchDefinition>? Branches { get; set; }
}

/// <summary>One branch of a parallel group: elements connected in series.</summary>
[Description("Branch of a parallel group: at least one contact or compare element, connected in series.")]
public sealed class BranchDefinition
{
    [Description("Branch elements (contact, compare), from left to right; at least one is required.")]
    public List<ElementDefinition>? Elements { get; set; }
}

/// <summary>A rung: comment, series elements (contacts, blocks, OR groups) and an output element or parallel outputs.</summary>
[Description("Ladder rung: comment, series elements before the coil (including parallel groups) and an output ('output') or several parallel outputs ('outputs').")]
public sealed class RungDefinition
{
    [Description("Rung comment, max. 255 characters.")]
    public string? Comment { get; set; }

    [Description("Series elements (contacts, blocks and parallel groups of type 'parallel') before the output; they must fit before the coil column (a group takes the width of its widest branch). May be empty.")]
    public List<ElementDefinition>? Elements { get; set; }

    [Description("Rung output element: type 'coil' or 'timer'. Specify exactly one of the fields 'output' and 'outputs'.")]
    public ElementDefinition? Output { get; set; }

    [Description("Parallel rung outputs (one below another in the coil column): coil, timer, store, math, inc, dec, call; linearize only as the sole output. Specify exactly one of the fields 'output' and 'outputs'; 'outputs' with one entry is equivalent to 'output'.")]
    public List<ElementDefinition>? Outputs { get; set; }
}

/// <summary>JSON input file of the .vlx subroutine generator.</summary>
[Description("Input file of the LAD subroutine (.vlx) generator: name, operand descriptions and rungs.")]
public sealed class SubroutineDefinition
{
    public const int MaxNameLength = 50;
    public const int MaxCommentLength = 255;
    public const int MaxDescriptionLength = OperandsCsvFormat.MaxDescriptionLength;

    [Description("Subroutine name (required), max. 50 characters, without control characters.")]
    public string? Name { get; set; }

    [Description("Descriptions of the operands used in the subroutine (optional); an address must not be repeated.")]
    public List<SubroutineOperandDefinition>? Operands { get; set; }

    [Description("Non-empty list of rungs (numbered from 1 in error messages).")]
    public List<RungDefinition>? Rungs { get; set; }

    public static SubroutineDefinition Load(string path) => DefinitionJson.Load<SubroutineDefinition>(path);

    public static SubroutineDefinition Parse(string json) => DefinitionJson.Parse<SubroutineDefinition>(json, "subroutine");

    /// <summary>Validates the definition (all errors at once, with rung and element numbers) and turns it into a model ready for layout.</summary>
    public VlxSubroutineSpec Resolve(string source = "subroutine")
    {
        var errors = new DefinitionErrors();
        var spec = new Resolver(errors).Build(this);
        errors.ThrowIfAny(source);
        return spec;
    }

    private enum Slot
    {
        ContactBit,
        CoilBit,
        NumericRead,
        NumericWrite,
        Timer,
    }

    private sealed class Resolver(DefinitionErrors errors)
    {
        private static readonly Dictionary<string, VlxOpcode> ContactKinds = new(StringComparer.Ordinal)
        {
            ["no"] = VlxOpcode.ContactNo,
            ["nc"] = VlxOpcode.ContactNc,
            ["rising"] = VlxOpcode.ContactRising,
            ["falling"] = VlxOpcode.ContactFalling,
        };

        private static readonly Dictionary<string, VlxOpcode> CoilKinds = new(StringComparer.Ordinal)
        {
            ["direct"] = VlxOpcode.CoilDirect,
            ["inverted"] = VlxOpcode.CoilInverted,
            ["set"] = VlxOpcode.CoilSet,
            ["reset"] = VlxOpcode.CoilReset,
            ["toggle"] = VlxOpcode.CoilToggle,
        };

        private static readonly Dictionary<string, VlxOpcode> CompareKinds = new(StringComparer.Ordinal)
        {
            ["lt"] = VlxOpcode.CompareLt,
            ["gt"] = VlxOpcode.CompareGt,
            ["eq"] = VlxOpcode.CompareEq,
            ["le"] = VlxOpcode.CompareLe,
            ["ge"] = VlxOpcode.CompareGe,
            ["ne"] = VlxOpcode.CompareNe,
        };

        private static readonly Dictionary<string, VlxOpcode> MathKinds = new(StringComparer.Ordinal)
        {
            ["sub"] = VlxOpcode.MathSub,
            ["div"] = VlxOpcode.MathDiv,
            ["add"] = VlxOpcode.MathAdd,
            ["mul"] = VlxOpcode.MathMul,
            ["mod"] = VlxOpcode.MathMod,
        };

        public VlxSubroutineSpec Build(SubroutineDefinition definition)
        {
            var name = ReadName(definition.Name);
            var info = ReadOperandInfo(definition.Operands);

            var rungs = new List<VlxRungSpec>();
            if (definition.Rungs is null || definition.Rungs.Count == 0)
            {
                errors.Add("rungs", CoreText.Subroutines_NoRungs);
            }
            else
            {
                for (var r = 0; r < definition.Rungs.Count; r++)
                {
                    var rung = BuildRung(definition.Rungs[r], r + 1);
                    if (rung is not null)
                    {
                        rungs.Add(rung);
                    }
                }
            }

            return new VlxSubroutineSpec(name, rungs, info);
        }

        private string ReadName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add("name", CoreText.Subroutines_NameMissing);
                return string.Empty;
            }

            var trimmed = name.Trim();
            if (trimmed.Length > MaxNameLength || trimmed.Any(char.IsControl))
            {
                errors.Add("name", Msg.Format(CoreText.Subroutines_NameInvalid, trimmed, MaxNameLength));
            }

            return trimmed;
        }

        private Dictionary<(int TypeCode, int Address), VlxOperandInfo> ReadOperandInfo(List<SubroutineOperandDefinition>? operands)
        {
            var info = new Dictionary<(int TypeCode, int Address), VlxOperandInfo>();
            for (var i = 0; i < (operands?.Count ?? 0); i++)
            {
                var location = Msg.Format(CoreText.Subroutines_LocationOperand, i + 1);
                var entry = operands![i];
                if (entry is null)
                {
                    errors.Add(location, CoreText.Subroutines_EntryEmpty);
                    continue;
                }

                var value = ParseAddress(entry.Address, location, "address");
                if (value is null)
                {
                    continue;
                }

                var description = entry.Description?.Trim() ?? string.Empty;
                if (description.Length > MaxDescriptionLength)
                {
                    errors.Add(location, Msg.Format(CoreText.Subroutines_DescriptionTooLong, MaxDescriptionLength));
                }

                var preset = 0m;
                if (!string.IsNullOrWhiteSpace(entry.Preset))
                {
                    if (value.TypeCode != 11)
                    {
                        errors.Add(location, CoreText.Subroutines_PresetTimerOnly);
                    }
                    else if (!TryParseNumber(entry.Preset, out preset) || preset < 0)
                    {
                        errors.Add(location, Msg.Format(CoreText.Subroutines_PresetInvalid, entry.Preset));
                    }
                }

                if (!info.TryAdd((value.TypeCode, value.Address), new VlxOperandInfo(description, preset)))
                {
                    errors.Add(location, Msg.Format(CoreText.Subroutines_OperandDuplicate, entry.Address));
                }
            }

            return info;
        }

        private VlxRungSpec? BuildRung(RungDefinition? rung, int number)
        {
            var location = Msg.Format(CoreText.Subroutines_LocationRung, number);
            if (rung is null)
            {
                errors.Add(location, CoreText.Subroutines_RungEmpty);
                return null;
            }

            var comment = rung.Comment?.Trim() ?? string.Empty;
            if (comment.Length > MaxCommentLength)
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_CommentTooLong, MaxCommentLength));
            }

            var items = new List<VlxSeriesItem>();
            for (var e = 0; e < (rung.Elements?.Count ?? 0); e++)
            {
                var item = BuildItem(rung.Elements![e], Msg.Format(CoreText.Subroutines_LocationElement, location, e + 1));
                if (item is not null)
                {
                    items.Add(item);
                }
            }

            var outputs = BuildOutputs(rung, location);
            if (outputs is null)
            {
                return null;
            }

            var fitError = VlxLayoutPlanner.CheckFit(items, outputs);
            if (fitError is not null)
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_DoesNotFit, fitError));
            }

            return new VlxRungSpec(comment, items, outputs);
        }

        // [INTENT AND RATIONALE]
        // A series position is a single element or a 'parallel' group; all other types follow the single element path.
        private VlxSeriesItem? BuildItem(ElementDefinition? definition, string location)
        {
            if (definition is not null && string.Equals(definition.Type?.Trim(), "parallel", StringComparison.OrdinalIgnoreCase))
            {
                return BuildParallel(definition, location);
            }

            var element = BuildElement(definition, location, isOutput: false);
            return element is null ? null : new VlxSingleItem(element);
        }

        private VlxParallelSpec? BuildParallel(ElementDefinition definition, string location)
        {
            var errorsBefore = errors.Count;
            var branches = new List<IReadOnlyList<VlxElementSpec>>();
            var count = definition.Branches?.Count ?? 0;
            if (count < 2)
            {
                errors.Add(location, CoreText.Subroutines_BranchTooFew);
            }

            for (var b = 0; b < count; b++)
            {
                var branchLocation = Msg.Format(CoreText.Subroutines_LocationBranch, location, b + 1);
                var branch = definition.Branches![b];
                if (branch?.Elements is not { Count: > 0 })
                {
                    errors.Add(branchLocation, CoreText.Subroutines_BranchEmpty);
                    continue;
                }

                var elements = new List<VlxElementSpec>(branch.Elements.Count);
                for (var k = 0; k < branch.Elements.Count; k++)
                {
                    var element = BuildBranchElement(branch.Elements[k], Msg.Format(CoreText.Subroutines_LocationElement, branchLocation, k + 1));
                    if (element is not null)
                    {
                        elements.Add(element);
                    }
                }

                branches.Add(elements);
            }

            return errors.Count == errorsBefore ? new VlxParallelSpec(branches) : null;
        }

        private VlxElementSpec? BuildBranchElement(ElementDefinition? definition, string location)
        {
            if (definition is null)
            {
                errors.Add(location, CoreText.Subroutines_ElementEmpty);
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            if (type == "parallel")
            {
                errors.Add(location, CoreText.Subroutines_BranchNested);
                return null;
            }

            if (type is not ("contact" or "compare"))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_BranchElementType, definition.Type));
                return null;
            }

            return BuildElement(definition, location, isOutput: false);
        }

        // [ARCHITECTURE AND ADR]
        // The 'output' field keeps the strict rule (coil/timer); 'outputs' additionally allows blocks. Linearization is
        // 17 columns wide with the height of a block, so it is not stacked with other outputs.
        private List<VlxElementSpec>? BuildOutputs(RungDefinition rung, string location)
        {
            if (rung.Output is not null && rung.Outputs is not null)
            {
                errors.Add(location, CoreText.Subroutines_OutputExclusive);
                return null;
            }

            if (rung.Outputs is null)
            {
                var output = BuildElement(rung.Output, Msg.Format(CoreText.Subroutines_LocationOutput, location), isOutput: true);
                return output is null ? null : new List<VlxElementSpec> { output };
            }

            if (rung.Outputs.Count == 0)
            {
                errors.Add(location, CoreText.Subroutines_OutputsEmpty);
                return null;
            }

            var errorsBefore = errors.Count;
            var outputs = new List<VlxElementSpec>(rung.Outputs.Count);
            for (var i = 0; i < rung.Outputs.Count; i++)
            {
                var outputLocation = Msg.Format(CoreText.Subroutines_LocationOutputNumber, location, i + 1);
                var output = BuildOutputElement(rung.Outputs[i], outputLocation, single: rung.Outputs.Count == 1);
                if (output is not null)
                {
                    outputs.Add(output);
                }
            }

            return errors.Count == errorsBefore ? outputs : null;
        }

        private VlxElementSpec? BuildOutputElement(ElementDefinition? definition, string location, bool single)
        {
            if (definition is null)
            {
                errors.Add(location, CoreText.Subroutines_OutputEntryEmpty);
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            var allowed = type is "coil" or "timer" or "store" or "math" or "inc" or "dec" or "call" || (single && type == "linearize");
            if (!allowed)
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_OutputTypeNotAllowed, definition.Type));
                return null;
            }

            return BuildElement(definition, location, isOutput: false);
        }

        private VlxElementSpec? BuildElement(ElementDefinition? definition, string location, bool isOutput)
        {
            if (definition is null)
            {
                errors.Add(location, isOutput ? CoreText.Subroutines_OutputMissing : CoreText.Subroutines_ElementEmpty);
                return null;
            }

            var type = definition.Type?.Trim().ToLowerInvariant();
            if (isOutput && type is not ("coil" or "timer"))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_OutputMustBeCoilOrTimer, definition.Type));
                return null;
            }

            return type switch
            {
                "contact" => BuildContact(definition, location),
                "coil" => BuildCoil(definition, location),
                "timer" => BuildTimer(definition, location),
                "compare" => BuildCompare(definition, location),
                "math" => BuildMath(definition, location),
                "store" => BuildStore(definition, location),
                "inc" => BuildIncDec(definition, location, VlxOpcode.Inc),
                "dec" => BuildIncDec(definition, location, VlxOpcode.Dec),
                "linearize" => BuildLinearize(definition, location),
                "call" => BuildCall(definition, location),
                "parallel" => Fail<VlxElementSpec>(location, CoreText.Subroutines_ParallelOnlySeries),
                _ => Fail<VlxElementSpec>(location, Msg.Format(CoreText.Subroutines_UnknownElementType, definition.Type)),
            };
        }

        private VlxElementSpec? BuildContact(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, ContactKinds, "no", location);
            var operand = ReadValue(d.Operand, Slot.ContactBit, location, "operand");
            return opcode is null || operand is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.ContactWidth, [new VlxBindingSpec(operand, 1, 0)]);
        }

        private VlxElementSpec? BuildCoil(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, CoilKinds, "direct", location);
            var operand = ReadValue(d.Operand, Slot.CoilBit, location, "operand");
            return opcode is null || operand is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.CoilWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        private VlxElementSpec? BuildTimer(ElementDefinition d, string location)
        {
            var operand = ReadValue(d.Operand, Slot.Timer, location, "operand");
            if (operand is null)
            {
                return null;
            }

            return new VlxElementSpec(VlxOpcode.CoilDirect, VlxGeometry.CoilWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        private VlxElementSpec? BuildCompare(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, CompareKinds, null, location);
            var left = ReadValue(d.Left, Slot.NumericRead, location, "left");
            var right = ReadValue(d.Right, Slot.NumericRead, location, "right");
            return opcode is null || left is null || right is null
                ? null
                : new VlxElementSpec(opcode.Value, VlxGeometry.BlockWidth, [new VlxBindingSpec(left, 1, 0), new VlxBindingSpec(right, 2, 0)]);
        }

        private VlxElementSpec? BuildMath(ElementDefinition d, string location)
        {
            var opcode = ReadKind(d.Kind, MathKinds, null, location);
            var left = ReadValue(d.Left, Slot.NumericRead, location, "left");
            var right = ReadValue(d.Right, Slot.NumericRead, location, "right");
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            return opcode is null || left is null || right is null || destination is null
                ? null
                : new VlxElementSpec(
                    opcode.Value,
                    VlxGeometry.BlockWidth,
                    [new VlxBindingSpec(left, 1, 0), new VlxBindingSpec(right, 2, 0), new VlxBindingSpec(destination, 0, 1)]);
        }

        private VlxElementSpec? BuildStore(ElementDefinition d, string location)
        {
            var source = ReadValue(d.Source, Slot.NumericRead, location, "source");
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            return source is null || destination is null
                ? null
                : new VlxElementSpec(VlxOpcode.Store, VlxGeometry.BlockWidth, [new VlxBindingSpec(source, 1, 0), new VlxBindingSpec(destination, 0, 1)]);
        }

        private VlxElementSpec? BuildIncDec(ElementDefinition d, string location, VlxOpcode opcode)
        {
            var operand = ReadValue(d.Operand, Slot.NumericWrite, location, "operand");
            return operand is null
                ? null
                : new VlxElementSpec(opcode, VlxGeometry.BlockWidth, [new VlxBindingSpec(operand, 0, 1)]);
        }

        // [ALGORITHM AND MATH]
        // Linearization: Y = Y1 + (X - X1) * (Y2 - Y1) / (X2 - X1). Inputs: X (index 5), X1..Y2 (indexes 1..4, constants), output Y (output index 1).
        private VlxElementSpec? BuildLinearize(ElementDefinition d, string location)
        {
            var input = ReadValue(d.Input, Slot.NumericRead, location, "input", allowConstant: false);
            var destination = ReadValue(d.Destination, Slot.NumericWrite, location, "destination");
            var x1 = ReadValue(d.X1, Slot.NumericRead, location, "x1", requireConstant: true);
            var y1 = ReadValue(d.Y1, Slot.NumericRead, location, "y1", requireConstant: true);
            var x2 = ReadValue(d.X2, Slot.NumericRead, location, "x2", requireConstant: true);
            var y2 = ReadValue(d.Y2, Slot.NumericRead, location, "y2", requireConstant: true);
            if (input is null || destination is null || x1 is null || y1 is null || x2 is null || y2 is null)
            {
                return null;
            }

            if (x1.Constant == x2.Constant)
            {
                errors.Add(location, CoreText.Subroutines_LinearizeX);
                return null;
            }

            return new VlxElementSpec(
                VlxOpcode.Linearize,
                VlxGeometry.LinearizeWidth,
                [
                    new VlxBindingSpec(input, 5, 0),
                    new VlxBindingSpec(x1, 1, 0),
                    new VlxBindingSpec(y1, 2, 0),
                    new VlxBindingSpec(x2, 3, 0),
                    new VlxBindingSpec(y2, 4, 0),
                    new VlxBindingSpec(destination, 0, 1),
                ]);
        }

        private VlxElementSpec? BuildCall(ElementDefinition d, string location)
        {
            var name = d.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength || name.Any(char.IsControl))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_CallName, MaxNameLength));
                return null;
            }

            var call = new VlxValue(VlxOperandTypes.SubroutineCall, VlxOperandTypes.SubroutineCallAddress);
            return new VlxElementSpec(VlxOpcode.CallSub, VlxGeometry.CallWidth, [new VlxBindingSpec(call, 0, 1)], name);
        }

        private VlxOpcode? ReadKind(string? kind, Dictionary<string, VlxOpcode> map, string? defaultKind, string location)
        {
            var key = string.IsNullOrWhiteSpace(kind) ? defaultKind : kind.Trim().ToLowerInvariant();
            if (key is not null && map.TryGetValue(key, out var opcode))
            {
                return opcode;
            }

            errors.Add(location, Msg.Format(CoreText.Subroutines_KindInvalid, kind, string.Join(", ", map.Keys)));
            return null;
        }

        private VlxValue? ReadValue(string? text, Slot slot, string location, string field, bool allowConstant = true, bool requireConstant = false)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_FieldMissing, field));
                return null;
            }

            var trimmed = text.Trim();
            var startsWithLetter = char.IsAsciiLetter(trimmed[0]);
            if (!startsWithLetter)
            {
                return ReadConstant(trimmed, slot, location, field, allowConstant);
            }

            if (requireConstant)
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_FieldMustBeConstant, field, trimmed));
                return null;
            }

            var value = ParseAddress(trimmed, location, field);
            if (value is null)
            {
                return null;
            }

            var type = TypeName(value.TypeCode);
            var isBit = VlxOperandTypes.IsBit(type);
            var valid = slot switch
            {
                Slot.ContactBit => type is "MB" or "SB" or "I" or "O" or "T" or "C",
                Slot.CoilBit => type is "MB" or "SB" or "O",
                Slot.Timer => type is "T",
                _ => !isBit,
            };

            if (!valid)
            {
                errors.Add(
                    location,
                    slot == Slot.Timer
                        ? CoreText.Subroutines_TimerNeedsT
                        : Msg.Format(CoreText.Subroutines_OperandTypeMismatch, field, type));
                return null;
            }

            return value;
        }

        private VlxValue? ReadConstant(string text, Slot slot, string location, string field, bool allowConstant)
        {
            if (!allowConstant || slot is not (Slot.NumericRead))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_ConstantNotAllowed, field, text));
                return null;
            }

            if (!TryParseNumber(text, out var number))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_NotAddressOrNumber, field, text));
                return null;
            }

            return VlxValue.ForConstant(number);
        }

        private VlxValue? ParseAddress(string? text, string location, string field)
        {
            if (!OperandAddress.TryParse(text, out var address, out var error))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_FieldError, field, error));
                return null;
            }

            if (!VlxOperandTypes.TryGetCode(address.Type, out var code))
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_FieldUnsupportedType, field, address.Type, string.Join(", ", VlxOperandTypes.KnownTypes)));
                return null;
            }

            if (address.Index >= OperandsCsvFormat.AddressCount)
            {
                errors.Add(location, Msg.Format(CoreText.Subroutines_FieldRange, field, address, OperandsCsvFormat.AddressCount - 1));
                return null;
            }

            return new VlxValue(code, address.Index);
        }

        private static string TypeName(int code) =>
            VlxOperandTypes.KnownTypes.First(t => VlxOperandTypes.TryGetCode(t, out var c) && c == code);

        private static bool TryParseNumber(string text, out decimal value) =>
            decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

        private T? Fail<T>(string location, string message)
            where T : class
        {
            errors.Add(location, message);
            return null;
        }
    }
}
