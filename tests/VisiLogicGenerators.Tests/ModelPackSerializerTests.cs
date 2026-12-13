using System.IO.Compression;
using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

public sealed class ModelPackSerializerTests
{
    private static readonly Guid SampleGuid = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");

    private static ModelPack RoundTrip(ModelPack pack)
    {
        using var stream = new MemoryStream();
        ModelPackSerializer.Write(pack, stream);
        stream.Position = 0;
        return ModelPackSerializer.Read(stream);
    }

    private static ModelPack PackWithAllTypes()
    {
        var table = new ModelPackTable(
            "Wszystko",
            [
                Column("Id", TypeInteger, nullable: false, autoincrement: true, seed: 1, increment: 1),
                Column("Krotka", TypeSmallInt),
                Column("Duza", TypeBigInt),
                Column("Bajt", TypeUnsignedTinyInt),
                Column("Flaga", TypeBoolean),
                Column("Pojedyncza", TypeSingle),
                Column("Podwojna", TypeDouble),
                Column("Data", TypeDate),
                Column("Waluta", TypeCurrency),
                Column("Liczba", TypeNumeric),
                Column("Guid", TypeGuid),
                Column("Tekst", TypeVarWChar),
                Column("Memo", TypeLongVarWChar),
                Column("Binaria", TypeLongVarBinary),
            ],
            [new ModelPackIndex("PrimaryKey", true, true, 0, [new ModelPackIndexColumn("Id", false)])],
            []);

        var columns = table.Columns.Select(c => c.Name).ToList();
        object?[] full =
        [
            1, (short)-32768, long.MinValue, (byte)255, true, 1.1f, 0.1 + 0.2, new DateTime(2024, 5, 17, 13, 45, 12, DateTimeKind.Unspecified),
            12345.6789m, -0.000123m, SampleGuid, "Zażółć gęślą jaźń \"cudzysłów\" \\ / <>", "Wiersz 1\r\nWiersz 2\ttab", new byte[] { 0, 1, 2, 254, 255 },
        ];
        object?[] extremes =
        [
            2, short.MaxValue, long.MaxValue, (byte)0, false, float.MaxValue, double.MaxValue, new DateTime(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified),
            -922337203685477.5808m, 0m, Guid.Empty, string.Empty, string.Empty, Array.Empty<byte>(),
        ];
        object?[] nulls = [3, null, null, null, null, null, null, null, null, null, null, null, null, null];
        object?[] small =
        [
            4, (short)0, 0L, (byte)1, true, float.Epsilon, double.Epsilon, new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), 0.0001m, 1m, SampleGuid, "x", "y", new byte[] { 7 },
        ];

        return Pack(
            schema: Schema(table),
            data: new ModelPackData([new ModelPackTableData("Wszystko", columns, [full, extremes, nulls, small])]));
    }

    [Fact]
    public void RoundTrip_PreservesHeaderAndSchema()
    {
        var pack = PackWithAllTypes();

        var read = RoundTrip(pack);

        Assert.Equal(pack.Id, read.Id);
        Assert.Equal(pack.Cpu, read.Cpu);
        Assert.Equal(pack.Io, read.Io);
        Assert.Equal(pack.PlcModel, read.PlcModel);
        Assert.Equal(pack.DatabaseVersion, read.DatabaseVersion);
        Assert.Equal(pack.SourceFileName, read.SourceFileName);
        Assert.Equal(pack.SourceSha256, read.SourceSha256);
        Assert.Equal(pack.ImportedAtUtc, read.ImportedAtUtc);
        Assert.Equal(pack.ZipEntryName, read.ZipEntryName);
        Assert.Equal(pack.Schema.Tables[0].Columns, read.Schema.Tables[0].Columns);
        Assert.Equal("PrimaryKey", read.Schema.Tables[0].Indexes[0].Name);
        Assert.Empty(ModelPackComparer.Compare(pack, read));
    }

    [Fact]
    public void RoundTrip_PreservesEveryValueKindIncludingNullsAndBinaries()
    {
        var pack = PackWithAllTypes();

        var read = RoundTrip(pack);

        var expectedRows = pack.Data.Tables[0].Rows;
        var actualRows = read.Data.Tables[0].Rows;
        Assert.Equal(expectedRows.Count, actualRows.Count);
        for (var r = 0; r < expectedRows.Count; r++)
        {
            for (var c = 0; c < expectedRows[r].Length; c++)
            {
                Assert.True(
                    ModelPackValues.AreEqual(expectedRows[r][c], actualRows[r][c]),
                    $"Wiersz {r}, kolumna {pack.Data.Tables[0].Columns[c]}: oczekiwano '{expectedRows[r][c]}', odczytano '{actualRows[r][c]}'.");
            }
        }
    }

    [Fact]
    public void RoundTrip_KeepsTrickyFloatingPointValuesBitExact()
    {
        var pack = PackWithAllTypes();

        var read = RoundTrip(pack);

        var row = read.Data.Tables[0].Rows[0];
        Assert.Equal(0.1 + 0.2, (double)row[6]!);
        Assert.Equal(1.1f, (float)row[5]!);
        Assert.Equal(double.MaxValue, (double)read.Data.Tables[0].Rows[1][6]!);
        Assert.Equal(double.Epsilon, (double)read.Data.Tables[0].Rows[3][6]!);
    }

    [Fact]
    public void RoundTrip_KeepsPolishCharactersInTextAndTableNames()
    {
        var pack = PackWithAllTypes();

        var read = RoundTrip(pack);

        Assert.Equal("Zażółć gęślą jaźń \"cudzysłów\" \\ / <>", (string)read.Data.Tables[0].Rows[0][11]!);
    }

    [Fact]
    public void Write_ProducesGZipStreamWithJsonText()
    {
        using var stream = new MemoryStream();
        ModelPackSerializer.Write(PackWithAllTypes(), stream);
        stream.Position = 0;

        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var text = reader.ReadToEnd();

        Assert.StartsWith("{", text, StringComparison.Ordinal);
        Assert.Contains("\"formatVersion\":1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveAndLoad_RoundTripThroughFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "vlgen_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, ModelPackId.ToFileName("V350-35-R34"));

            ModelPackSerializer.Save(PackWithAllTypes(), path);
            var read = ModelPackSerializer.Load(path);

            Assert.EndsWith(".vlmodel.json.gz", path, StringComparison.Ordinal);
            Assert.Equal("V350-35-R34", read.Id);
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Read_InvalidContent_ThrowsInvalidDataException()
    {
        using var stream = new MemoryStream([1, 2, 3, 4, 5]);

        Assert.Throws<InvalidDataException>(() => ModelPackSerializer.Read(stream));
    }
}
