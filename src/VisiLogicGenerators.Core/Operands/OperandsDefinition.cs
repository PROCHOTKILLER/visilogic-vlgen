using System.ComponentModel;
using VisiLogicGenerators.Core.Common;

namespace VisiLogicGenerators.Core.Operands;

/// <summary>Pozycja wejściowa: adres operandu i jego opis.</summary>
[Description("Opis jednego operandu: adres i tekst opisu.")]
public sealed class OperandDefinitionEntry
{
    [Description("Adres operandu: typ (MB, MI, MF, ML, MDW, I, O, T, C, XB, XI, XL, XDW) i numer 0..8191, np. 'MB 22' lub 'MB22'. Typy systemowe SB, SI, SL, SDW są odrzucane.")]
    public string? Address { get; set; }

    [Description("Opis operandu (wymagany, niepusty); dłuższy niż 50 znaków jest przycinany, przecinek zamieniany na '|'.")]
    public string? Description { get; set; }
}

/// <summary>Plik wejściowy JSON: <c>{"operands":[{"address":"MB 22","description":"Pompa 1 praca"}]}</c>.</summary>
[Description("Plik wejściowy generatora operandów: lista opisów operandów projektu.")]
public sealed class OperandsDefinition
{
    [Description("Niepusta lista opisów operandów; adres nie może się powtarzać.")]
    public List<OperandDefinitionEntry>? Operands { get; set; }

    /// <summary>Typy, które użytkownik może opisywać; kolumny systemowe (SB/SI/SL/SDW) pochodzą wyłącznie z szablonu.</summary>
    public static IReadOnlySet<string> UserTypes { get; } = OperandsCsvFormat.Columns
        .Skip(1)
        .Where(column => !OperandsCsvFormat.SystemColumns.Contains(column))
        .ToHashSet(StringComparer.Ordinal);

    public static OperandsDefinition Load(string path) => Normalize(DefinitionJson.Load<OperandsDefinition>(path), Path.GetFileName(path));

    public static OperandsDefinition Parse(string json) => Normalize(DefinitionJson.Parse<OperandsDefinition>(json, "operands"), "operands");

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Walidacja zbiera wszystkie błędy naraz (z numerem pozycji od 1), by użytkownik poprawił plik jednym przebiegiem.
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
            errors.Add("operands", "brak pozycji (oczekiwano niepustej tablicy 'operands')");
            return errors;
        }

        var seen = new HashSet<OperandAddress>();
        for (var i = 0; i < definition.Operands.Count; i++)
        {
            var location = $"pozycja {i + 1}";
            var entry = definition.Operands[i];
            if (entry is null)
            {
                errors.Add(location, "pusta pozycja");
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
                    ? $"typ {address.Type} jest systemowy (opisy fabryczne z szablonu) i nie podlega edycji"
                    : $"nieobsługiwany typ '{address.Type}' (dozwolone: {string.Join(", ", UserTypes)})");
                continue;
            }

            if (address.Index >= OperandsCsvFormat.AddressCount)
            {
                errors.Add(location, $"{address}: dozwolony zakres numerów 0..{OperandsCsvFormat.AddressCount - 1}");
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Description))
            {
                errors.Add(location, $"{address}: brak opisu");
            }

            if (!seen.Add(address))
            {
                errors.Add(location, $"{address}: adres podany więcej niż raz");
            }
        }

        return errors;
    }

    /// <summary>Zapisuje opisy do arkusza; zwraca liczbę zapisanych pozycji. Wymaga uprzedniej walidacji (<see cref="Load"/> / <see cref="Parse"/>).</summary>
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
