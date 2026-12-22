using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.Inspection;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class PlcDbBlockTests
{
    private const int HeaderLength = 98;
    private const int RawRowBytes = 7;
    private const int RawRows = 4;

    // [INTENT AND RATIONALE]
    // Header and records of a block with one table (4 rows; Integer with string length 10, Long, Boolean; no flags),
    // the reference vector of the format. Texts are not covered by the CRC.
    private const string RawHeaderHex =
        "01620028 00D066DD34 00 0E005400 0300 0100 04000000" +
        "0200 0200 0100 0100 0A00 00 00 0100 0000 0080FFFF FF7F0000 0000" +
        "0300 0400 0100 0200 0000 00 00 0100 0000 00000080 FFFFFF7F 0000" +
        "0100 0100 0100 0300 0000 00 00 0100 0000 0080FFFF FF7F0000";

    private static readonly string[] RawTexts = ["Table", "A", "", "B", "", "C", ""];

    static PlcDbBlockTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static byte[] RawHeader() => Convert.FromHexString(RawHeaderHex.Replace(" ", string.Empty, StringComparison.Ordinal));

    private static byte[] Store(byte[] data)
    {
        using var output = new MemoryStream();
        output.WriteByte(0);
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data, 0, data.Length);
        }

        output.Write(BitConverter.GetBytes(PlcDbBlock.ComputeAdler32(data)));
        if (output.Length % 2 != 0)
        {
            output.WriteByte(0);
        }

        return output.ToArray();
    }

    private static PlcDbImage RawImage(bool ansi = true, byte[]? header = null)
    {
        header ??= RawHeader();
        var encoding = ansi ? Encoding.GetEncoding(1250) : Encoding.Unicode;
        var texts = RawTexts.SelectMany(t => encoding.GetBytes(t + "\0")).ToArray();
        byte[] marker = ansi ? [1] : [];
        byte[] data = [.. header, .. marker, .. texts];
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(3), (ushort)texts.Length);
        var crc = PlcDbBlock.ComputeCrc(data, header.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5), crc);
        var layout = new byte[8 + (2 * 3)];
        var cells = Enumerable.Range(0, RawRows * RawRowBytes).Select(i => (byte)i).ToArray();
        return new PlcDbImage(Store(data), unchecked((int)crc), layout, cells, []);
    }

    private static DataTableSpec Table(
        string name = "New",
        bool partOfProject = false,
        int rows = 2,
        params DataTableColumnSpec[] columns) =>
        new(name, rows, partOfProject, partOfProject, columns.Length > 0 ? columns : [new("Value", DataTableType.Integer, 1)], [["5"]]);

    [Fact]
    public void Empty_HasReferenceCrc()
    {
        var design = PlcDbBlock.Read(PlcDbImage.Empty.Design);

        Assert.Empty(design.Tables);
        Assert.True(design.AnsiTexts);
        Assert.Equal(10, design.HeaderLength);
        Assert.Equal(0xE38A6876u, design.ComputedCrc);
        Assert.Equal(design.ComputedCrc, design.StoredCrc);
        Assert.Equal(unchecked((int)0xE38A6876u), PlcDbImage.Empty.DesignCrc);
    }

    [Fact]
    public void Read_EmptyBlockWrittenByVisiLogic_IsAccepted()
    {
        var design = PlcDbBlock.Read(Convert.FromHexString("0063E062606028CBE87ACCC0080057020D0A"));

        Assert.Empty(design.Tables);
        Assert.Equal(design.ComputedCrc, design.StoredCrc);
        Assert.Equal(0x0A0D0257u, PlcDbBlock.ComputeAdler32(Convert.FromHexString("000A00000076688AE30001")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Append_StoredBlock_EndsWithAdlerAndHasEvenLength(int nameLength)
    {
        var stored = PlcDbBlock.Append(PlcDbImage.Empty, [Table("RecipeTable"[..nameLength])]).Design;

        Assert.Equal(0, stored.Length % 2);
        Assert.Single(PlcDbBlock.Read(stored).Tables);

        byte[] damaged = [.. stored];
        damaged[^3] ^= 0xFF;
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read(damaged));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read(stored[..^4]));
    }

    [Fact]
    public void Append_RecipeTable_MatchesReferenceVector()
    {
        var table = new DataTableSpec(
            "Recipes",
            15,
            PartOfProject: false,
            ReadOnly: false,
            [
                new("Name", DataTableType.String, 20),
                new("F1", DataTableType.Float, 1),
                new("F2", DataTableType.Float, 1),
                new("F3", DataTableType.Float, 1),
                new("T1", DataTableType.Timer, 1),
                new("T2", DataTableType.Timer, 1),
                new("T3", DataTableType.Timer, 1),
            ],
            []);

        var image = PlcDbBlock.Append(PlcDbImage.Empty, [table]);
        var design = PlcDbBlock.Read(image.Design);

        Assert.Equal(202, design.HeaderLength);
        Assert.Equal(0x86AC0DE5u, design.ComputedCrc);
        Assert.Equal(design.ComputedCrc, design.StoredCrc);
        Assert.Equal(68, Assert.Single(design.Tables).RowByteSize);
        Assert.Equal(15 * 68, image.Cells.Length);
        Assert.Empty(image.ProjectCells);
        Assert.Empty(image.Layout);
    }

    [Fact]
    public void Read_RawReferenceBlock_MatchesVector()
    {
        var design = PlcDbBlock.Read(RawImage().Design);

        Assert.Equal(HeaderLength, design.HeaderLength);
        Assert.Equal(0x34DD66D0u, design.ComputedCrc);
        var table = Assert.Single(design.Tables);
        Assert.Equal(1, table.TableId);
        Assert.Equal(RawRows, table.RowCount);
        Assert.Equal(RawRowBytes, table.RowByteSize);
        Assert.Equal(10, table.Columns[0].StringLength);
        Assert.Equal(new[] { "A", "B", "C" }, table.Columns.Select(c => c.Name).ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Append_ExistingBlock_KeepsExistingBytesAndTextVariant(bool ansi)
    {
        var image = RawImage(ansi);
        var before = PlcDbBlock.Read(image.Design);

        var result = PlcDbBlock.Append(image, [Table()]);
        var after = PlcDbBlock.Read(result.Design);

        Assert.Equal(ansi, after.AnsiTexts);
        Assert.Equal(new[] { 1, 2 }, after.Tables.Select(t => t.TableId).ToArray());
        Assert.Equal("New", after.Tables[1].Name);
        Assert.Equal(after.ComputedCrc, after.StoredCrc);
        Assert.Equal(unchecked((int)after.ComputedCrc), result.DesignCrc);

        // Existing records move by one 4 B table entry and are otherwise unchanged, as are the texts.
        Assert.Equal(before.Data[14..HeaderLength], after.Data[18..(HeaderLength + 4)]);
        var oldTexts = before.Data[^before.TextLength..];
        var newTexts = after.Data[^after.TextLength..];
        Assert.Equal(oldTexts, newTexts[..oldTexts.Length]);
        Assert.Equal(image.Cells, result.Cells[..image.Cells.Length]);
        Assert.Equal(image.Cells.Length + 4, result.Cells.Length);

        // Layout of the expected length gets one E8 03 entry per new column.
        Assert.Equal(image.Layout.Length + 2, result.Layout.Length);
        Assert.Equal(new byte[] { 0xE8, 0x03 }, result.Layout[^2..]);
    }

    [Fact]
    public void Append_ForeignFieldType_IsPreserved()
    {
        var header = RawHeader();
        header[0x16] = 7;

        var result = PlcDbBlock.Append(RawImage(header: header), [Table()]);

        Assert.Equal(7, PlcDbBlock.Read(result.Design).Tables[0].Columns[0].FieldType);
    }

    [Fact]
    public void Append_PartOfProject_WritesProjectCells()
    {
        var result = PlcDbBlock.Append(PlcDbImage.Empty, [Table("In", partOfProject: true), Table("Out")]);
        var design = PlcDbBlock.Read(result.Design);

        Assert.All(design.Tables[0].Columns, c => Assert.True(c.PartOfProject && c.ReadOnly));
        Assert.Equal(new byte[] { 5, 0, 0, 0, 5, 0, 0, 0 }, result.Cells);
        Assert.Equal(new byte[] { 5, 0, 0, 0 }, result.ProjectCells);
    }

    [Fact]
    public void Append_LayoutOfOtherLength_IsUnchanged()
    {
        var image = RawImage() with { Layout = new byte[5] };

        var result = PlcDbBlock.Append(image, [Table()]);

        Assert.Equal(new byte[5], result.Layout);
    }

    [Fact]
    public void Append_LimitsAreEnforced()
    {
        var tooMany = Enumerable.Range(0, 256).Select(i => Table($"T{i}")).ToList();
        var tooWide = Table(columns: [new DataTableColumnSpec("Wide", DataTableType.String, 70_000)]);

        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Append(PlcDbImage.Empty, tooMany));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Append(PlcDbImage.Empty, [tooWide]));
    }

    [Fact]
    public void Append_DamagedImage_IsRejected()
    {
        var image = RawImage();

        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Append(image with { DesignCrc = 1 }, [Table()]));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Append(image with { Cells = new byte[3] }, [Table()]));
    }

    [Fact]
    public void Verify_DataTables_ReportsOnlyInconsistentImages()
    {
        var good = PlcDbBlock.Append(PlcDbImage.Empty, [Table()]);

        Assert.False(ProjectVerifier.Verify(new ProjectVerifySnapshot { DataTables = good }).Has(ProjectIssueCodes.VerifyDataTables));
        Assert.True(ProjectVerifier.Verify(new ProjectVerifySnapshot { DataTables = good with { DesignCrc = 1 } })
            .Has(ProjectIssueCodes.VerifyDataTables));
        Assert.True(ProjectVerifier.Verify(new ProjectVerifySnapshot { DataTables = good with { Cells = new byte[1] } })
            .Has(ProjectIssueCodes.VerifyDataTables));
        Assert.True(ProjectVerifier.Verify(new ProjectVerifySnapshot { DataTablesProblem = "unreadable" })
            .Has(ProjectIssueCodes.VerifyDataTables));
    }

    [Fact]
    public void Inspect_TablesSection_ListsDataTables()
    {
        var image = PlcDbBlock.Append(PlcDbImage.Empty, [Table("Recipes", partOfProject: true)]);
        var snapshot = new InspectionSnapshot { DataTables = PlcDbBlock.Read(image.Design).Tables };

        var result = InspectionBuilder.Build(
            "p.vlp",
            new ExtractedDatabase("x.udb", VisiLogicFileKind.Database, null),
            snapshot,
            InspectSections.Tables);

        var table = Assert.Single(result.Report.DataTables!);
        Assert.Equal("Recipes", table.Name);
        Assert.Equal(2, table.Rows);
        Assert.True(table.PartOfProject);
        Assert.Equal("Integer", Assert.Single(table.Columns).Type);
    }

    [Fact]
    public void Read_DamagedBlocks_AreRejected()
    {
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read([]));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read([1, 2, 3]));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read([0, 0xFF, 0xFF, 0xFF]));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read(Store(new byte[5])));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read(Store(RawHeader())));
        Assert.Throws<InvalidDataException>(() => PlcDbBlock.Read(Store(new byte[(1024 * 1024) + 1])));
    }
}
