using VisiLogicGenerators.Core.Projects.Scaffold;

namespace VisiLogicGenerators.Tests;

// [INTENCJA I POWÓD DZIAŁANIA]
// Wspólne budowniczy paczek modelu dla testów scaffoldingu. Testy nie używają Jet ani COM: operują wyłącznie na rekordach paczki.
internal static class ScaffoldTestData
{
    public const int TypeSmallInt = 2;
    public const int TypeInteger = 3;
    public const int TypeSingle = 4;
    public const int TypeDouble = 5;
    public const int TypeCurrency = 6;
    public const int TypeDate = 7;
    public const int TypeBoolean = 11;
    public const int TypeUnsignedTinyInt = 17;
    public const int TypeBigInt = 20;
    public const int TypeGuid = 72;
    public const int TypeNumeric = 131;
    public const int TypeVarWChar = 202;
    public const int TypeLongVarWChar = 203;
    public const int TypeLongVarBinary = 205;

    public static ModelPackColumn Column(string name, int type, bool nullable = true, bool autoincrement = false, long seed = 0, long increment = 0) =>
        new(name, type, 0, 0, 0, nullable, autoincrement, seed, increment, null, null, false, false, false);

    public static ModelPackTable Table(string name, params string[] columnNames) =>
        new(name, columnNames.Select(n => Column(n, TypeInteger)).ToList(), [], []);

    public static ModelPackSchema Schema(params ModelPackTable[] tables) => new(tables, []);

    public static ModelPack Pack(
        string id = "V350-35-R34",
        string? cpu = "V350-35",
        string? io = "V350-35-R34",
        ModelPackSchema? schema = null,
        ModelPackData? data = null) =>
        new(
            ModelPackSerializer.CurrentFormatVersion,
            id,
            cpu,
            io,
            cpu ?? io ?? id,
            DatabaseVersion: 42,
            "pusty.vlp",
            new string('A', 64),
            new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc),
            "test",
            "Current_OPLC.udb",
            schema ?? Schema(),
            data ?? new ModelPackData([]));

    /// <summary>Schemat spełniający wszystkie wymagania zapisu manifestu (tabele i kolumny z <see cref="ProjectSchemaRequirements"/>).</summary>
    public static ModelPackSchema FullRequirementsSchema()
    {
        var tables = ProjectSchemaRequirements.All()
            .Select(pair => pair.Split('.', 2))
            .GroupBy(parts => parts[0], StringComparer.Ordinal)
            .Select(g => Table(g.Key, g.Select(parts => parts[1]).ToArray()))
            .ToArray();
        return Schema(tables);
    }
}
