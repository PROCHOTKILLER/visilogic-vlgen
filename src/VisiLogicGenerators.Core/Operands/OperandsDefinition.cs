using System.ComponentModel;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Input entry: operand address and its description.</summary>
[Description("Description of one operand: address and description text.")]
public sealed class OperandDefinitionEntry
{
    [Description("Operand address: type (MB, MI, MF, ML, MDW, I, O, T, C, XB, XI, XL, XDW) and number 0..8191, e.g. 'MB 22' or 'MB22'. The system types SB, SI, SL, SDW are rejected.")]
    public string? Address { get; set; }

    [Description("Operand description (required, not empty); longer than 50 characters is truncated, a comma is replaced with '|'.")]
    public string? Description { get; set; }
}

/// <summary>JSON input file: <c>{"operands":[{"address":"MB 22","description":"Pompa 1 praca"}]}</c>.</summary>
[Description("Input file of the operand generator: list of operand descriptions of the project.")]
public sealed class OperandsDefinition
{
    [Description("Non-empty list of operand descriptions; an address must not be repeated.")]
    public List<OperandDefinitionEntry>? Operands { get; set; }

    /// <summary>Types the user may describe; the system columns (SB/SI/SL/SDW) come from the template only.</summary>
    public static IReadOnlySet<string> UserTypes { get; } = OperandsCsvFormat.Columns
        .Skip(1)
        .Where(column => !OperandsCsvFormat.SystemColumns.Contains(column))
        .ToHashSet(StringComparer.Ordinal);

    public static OperandsDefinition Load(string path) => Normalize(DefinitionJson.Load<OperandsDefinition>(path), Path.GetFileName(path));

    public static OperandsDefinition Parse(string json) => Normalize(DefinitionJson.Parse<OperandsDefinition>(json, "operands"), "operands");

    // [INTENT AND RATIONALE]
    // Validation collects all errors at once (with the 1-based entry number) so the user can fix the file in one pass.
    private static OperandsDefinition Normalize(OperandsDefinition definition, string source)
    {
        var errors = Validate(definition);
        errors.ThrowIfAny(source);
        return definition;
    }

    public static DefinitionErrors Validate(OperandsDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new DefinitionErrors();
        if (definition.Operands is null || definition.Operands.Count == 0)
        {
            errors.Add("operands", CoreText.Operands_NoEntries);
            return errors;
        }

        var seen = new HashSet<OperandAddress>();
        for (var i = 0; i < definition.Operands.Count; i++)
        {
            var location = Msg.Format(CoreText.Operands_Position, i + 1);
            var entry = definition.Operands[i];
            if (entry is null)
            {
                errors.Add(location, CoreText.Operands_EntryEmpty);
                continue;
            }

            if (!OperandAddress.TryParse(entry.Address, out var address, out var parseError))
            {
                errors.Add(location, parseError);
                continue;
            }

            if (!UserTypes.Contains(address.Type))
            {
                errors.Add(location, OperandsCsvFormat.SystemColumns.Contains(address.Type)
                    ? Msg.Format(CoreText.Operands_SystemType, address.Type)
                    : Msg.Format(CoreText.Operands_UnsupportedType, address.Type, string.Join(", ", UserTypes)));
                continue;
            }

            if (address.Index >= OperandsCsvFormat.AddressCount)
            {
                errors.Add(location, Msg.Format(CoreText.Operands_NumberRange, address, OperandsCsvFormat.AddressCount - 1));
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Description))
            {
                errors.Add(location, Msg.Format(CoreText.Operands_DescriptionMissing, address));
            }

            if (!seen.Add(address))
            {
                errors.Add(location, Msg.Format(CoreText.Operands_AddressDuplicate, address));
            }
        }

        return errors;
    }

    /// <summary>Writes the descriptions into the sheet; returns the number of entries written. Requires prior validation (<see cref="Load"/> / <see cref="Parse"/>).</summary>
    public int ApplyTo(OperandsSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var applied = 0;
        foreach (var entry in Operands ?? [])
        {
            if (entry is null || !OperandAddress.TryParse(entry.Address, out var address, out _))
            {
                continue;
            }

            sheet.Set(address.Type, address.Index, entry.Description);
            applied++;
        }

        return applied;
    }
}
