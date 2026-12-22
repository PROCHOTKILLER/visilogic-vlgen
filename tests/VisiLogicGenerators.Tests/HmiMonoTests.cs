using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Projects;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

// [INTENT AND RATIONALE]
// Tests of the monochrome screens of Compact and legacy projects: property bags, legacy fonts, panels, screen
// definitions, manifest targeting, planning and the label check of the verifier.
public sealed class HmiMonoTests
{
    private const int CompactFont = 335357123;
    private const int LegacyFont = 1;

    private const string CompactNumericHex =
        "93B200008006000008000F00A46DAD733C000000640072006100770069006E00670074006500780074005F00740078007400060000002D003900390039003900390000000300160042EA9C7E3C000000640072006100770069006E00670074006500780074005F0066006F006E0074006E0075006D00620065007200C324FD1303001500517841583C000000640072006100770069006E00670074006500780074005F0063006F006C006F00720066006F007200650005000000000003000B000B1AC4CE280000006C0065006100640069006E006700740079007000650000000000000003000A002CF981F32400000066006F006E0074006E0075006D00620065007200C324FD1303000900B91035C32400000063006F006C006F00720066006F007200650005000000000008000600B919FCB22800000066006F0072006D00610074000500000039003900390039003900000003000A00BA38A52624000000620061007300650066006F0072006D00610074000000000008000700A71A219F2000000070006F00730074006600690078000000000000000B0014001A5707F73800000073007400610072007400770069007400680063006C006500610072006600690065006C0064007300000000000B000E00BAE9720F2C00000075007300650065006E007400720079006C0069006D00690074007300000000000B000F0026A493E72C00000064006F006C0069006E0065006100720069007A006100740069006F006E0000000B000A00004806362400000069007300700061007300730077006F0072006400000000000B001000501FFC6A300000006900730075006E007300690067006E006500640066006F0072006D0061007400000000000300140077E5CA1F380000006100720072006F007700730069006E006300720065006D0065006E007400760061006C00750065000000000003001300861996EB3800000065006E007400720079006C0069006D00690074006D0069006E006F007000740079007000650000000000000003001600BDE8475E3C00000065006E007400720079006C0069006D00690074006D0069006E006F00700061006400640072006500730073000000000003001300869993AB3800000065006E007400720079006C0069006D00690074006D00610078006F0070007400790070006500000000000000030016009DE8875C3C00000065006E007400720079006C0069006D00690074006D00610078006F00700061006400640072006500730073000000000003001100431FE0AD340000006C0069006E006500610072006D0069006D0069006E006F0070007400790070006500000000000000030014001E8A4465380000006C0069006E006500610072006D0069006D0069006E006F00700061006400640072006500730073000000000003001100439FE5ED340000006C0069006E006500610072006D0069006D00610078006F0070007400790070006500000000000000030014003E8A8467380000006C0069006E006500610072006D0069006D00610078006F007000610064006400720065007300730000000000030010001789E5ED300000006C0069006E0065006100720064006D0069006E006F007000740079007000650000000000030013003EA08F67380000006C0069006E0065006100720064006D0069006E006F0070006100640064007200650073007300000000000000030010001709E0AD300000006C0069006E0065006100720064006D00610078006F007000740079007000650000000000030013001EA04F65380000006C0069006E0065006100720064006D00610078006F007000610064006400720065007300730000000000000008000B005E6CE075280000007400780074005F00730074006F007200610067006500000000000000030011004DA0F04F3400000063006F006C006F00720066006F00720065005F00730074006F00720061006700650005000000000003000F00009B99E230000000730074006F00720061006700650073007400720069006E00670069006400FFFFFFFF0000030011008968847734000000730074006F00720061006700650073007400720069006E006700740079007000650000000000000003000B0074DDC52428000000730074006F00720061006700650066006F006E007400C324FD13000003000B007414C70C28000000730074006F007200610067006500740065007800740000000000000003000D000CB1FDB8B4F9FFFF730074006F0072006100670065006C00690062006E0075006D00000000000000";

    private const string CompactBinaryHex =
        "93B20000AC02000008000F00A46DAD733C000000640072006100770069006E00670074006500780074005F007400780074000700000063006F0073002000740061006D000300160042EA9C7E3C000000640072006100770069006E00670074006500780074005F0066006F006E0074006E0075006D00620065007200C324FD1303001500517841583C000000640072006100770069006E00670074006500780074005F0063006F006C006F00720066006F007200650005000000000003000B007414C70C28000000730074006F007200610067006500740065007800740000000000000003000D000CB1FDB82C000000730074006F0072006100670065006C00690062006E0075006D00000000000000030009001E5B219A240000006C0069007300740063006F0075006E0074000200000000000800050030DC4BD7280000007400780074005F0031000700000063006F0073002000740061006D0003000B00733407E72800000063006F006C006F00720066006F00720065005F003100050000000000030011005D86810334000000730074006F00720061006700650073007400720069006E006700690064005F003100FFFFFFFF00000300130093F1D52538000000730074006F00720061006700650073007400720069006E00670074007900700065005F0031000000000000000800050033DC4BD7280000007400780074005F0032000700000063006F0073002000740061006D0003000B00703407E72800000063006F006C006F00720066006F00720065005F003200050000000000030011005E86810334000000730074006F00720061006700650073007400720069006E006700690064005F003200FFFFFFFF00000300130090F1D52594FDFFFF730074006F00720061006700650073007400720069006E00670074007900700065005F003200000000000000";

    private const string LegacyNumericHex =
        "93B20000C004000008000F00A46DAD733C000000640072006100770069006E00670074006500780074005F00740078007400070000002D003900390039003900390020000300160042EA9C7E3C000000640072006100770069006E00670074006500780074005F0066006F006E0074006E0075006D006200650072000100000003000B000B1AC4CE280000006C0065006100640069006E006700740079007000650000000000000003000A002CF981F32400000066006F006E0074006E0075006D006200650072000100000008000600B919FCB22800000066006F0072006D00610074000500000039003900390039003900000008000700A71A219F2000000070006F00730074006600690078000000000000000B0014001A5707F73800000073007400610072007400770069007400680063006C006500610072006600690065006C0064007300000000000B000E00BAE9720F2C00000075007300650065006E007400720079006C0069006D00690074007300000000000B000F0026A493E72C00000064006F006C0069006E0065006100720069007A006100740069006F006E0000000B000A00004806362400000069007300700061007300730077006F0072006400000000000B001000501FFC6A300000006900730075006E007300690067006E006500640066006F0072006D0061007400000000000300140077E5CA1F380000006100720072006F007700730069006E006300720065006D0065006E007400760061006C00750065000000000003001300861996EB3800000065006E007400720079006C0069006D00690074006D0069006E006F007000740079007000650000000000000003001600BDE8475E3C00000065006E007400720079006C0069006D00690074006D0069006E006F00700061006400640072006500730073000000000003001300869993AB3800000065006E007400720079006C0069006D00690074006D00610078006F0070007400790070006500000000000000030016009DE8875C3C00000065006E007400720079006C0069006D00690074006D00610078006F00700061006400640072006500730073000000000003001100431FE0AD340000006C0069006E006500610072006D0069006D0069006E006F0070007400790070006500000000000000030014001E8A4465380000006C0069006E006500610072006D0069006D0069006E006F00700061006400640072006500730073000000000003001100439FE5ED340000006C0069006E006500610072006D0069006D00610078006F0070007400790070006500000000000000030014003E8A8467380000006C0069006E006500610072006D0069006D00610078006F007000610064006400720065007300730000000000030010001789E5ED300000006C0069006E0065006100720064006D0069006E006F007000740079007000650000000000030013003EA08F67380000006C0069006E0065006100720064006D0069006E006F0070006100640064007200650073007300000000000000030010001709E0AD300000006C0069006E0065006100720064006D00610078006F007000740079007000650000000000030013001EA04F6580FBFFFF6C0069006E0065006100720064006D00610078006F0070006100640064007200650073007300000000000000";

    private const string LegacyBinaryHex =
        "93B200007C01000008000F00A46DAD7350000000640072006100770069006E00670074006500780074005F007400780074001000000063006F0073002000740061006D002000700072007A0079006300690073006B0000000300160042EA9C7E3C000000640072006100770069006E00670074006500780074005F0066006F006E0074006E0075006D0062006500720001000000030009001E5B219A240000006C0069007300740063006F0075006E0074000200000000000800050030DC4BD7380000007400780074005F0031000E00000063006F007300740061006D0020007000720079006300690073006B00000003000C00D5E7C5B32800000066006F006E0074006E0075006D006200650072005F003100010000000800050033DC4BD73C0000007400780074005F0032001000000063006F0073002000740061006D002000700072007A0079006300690073006B00000003000C00D6E7C5B3B4FEFFFF66006F006E0074006E0075006D006200650072005F00320001000000";

    // Legacy font: height byte, then 224 entries of 5 bytes for the codes 32..255; 0xB9 is the CP1250 code of U+0105.
    private static byte[] LegacyFontBytes(int height, int width)
    {
        var data = new byte[HmiFontMetrics.LegacyMinimumLength];
        data[0] = (byte)height;
        for (var code = 32; code < 256; code++)
        {
            data[1 + (5 * (code - 32)) + 4] = (byte)(code == 0xB9 ? width + 1 : width);
        }

        return data;
    }

    private static Dictionary<int, HmiFontMetrics> Fonts(int id) =>
        new() { [id] = HmiFontMetrics.ParseLegacy(LegacyFontBytes(10, 6))! };

    private static HmiPanel Panel(HmiFlavor flavor, string model) =>
        HmiPanel.TryCreate(flavor, model, Fonts(flavor == HmiFlavor.Compact ? CompactFont : LegacyFont))!;

    private static HmiPanel V130() => Panel(HmiFlavor.Compact, "V130-33-RA22");

    private static HmiPanel V280() => Panel(HmiFlavor.Legacy, "V280-18-B20");

    private static IReadOnlyList<HmiDisplaySpec> ResolveElements(HmiPanel panel, string elements, string jumps = "") =>
        HmiPanelResolver.Resolve(
            HmiDisplayDefinition.Parse($$$"""{"displays":[{"name":"E1","elements":[{{{elements}}}],"jumps":[{{{jumps}}}]}]}"""),
            panel,
            "test");

    // ------------------------------------------------------------ Property bags

    [Fact]
    public void Bag_CompactNumeric_MatchesReference()
    {
        var bag = HmiPropertyBag.BuildMonoNumeric(HmiFlavor.Compact, CompactFont, "99999", string.Empty, false, "-99999");

        Assert.Equal(Convert.FromHexString(CompactNumericHex), bag);
        Assert.Equal(34, HmiPropertyBag.Parse(bag).Count);
    }

    [Fact]
    public void Bag_CompactBinaryText_MatchesReference()
    {
        var bag = HmiPropertyBag.BuildMonoBinaryText(HmiFlavor.Compact, CompactFont, "cos tam", "cos tam");

        Assert.Equal(Convert.FromHexString(CompactBinaryHex), bag);
        Assert.Equal(14, HmiPropertyBag.Parse(bag).Count);
    }

    [Fact]
    public void Bag_LegacyNumeric_MatchesReference()
    {
        var bag = HmiPropertyBag.BuildMonoNumeric(HmiFlavor.Legacy, LegacyFont, "99999", string.Empty, false, "-99999 ");

        Assert.Equal(Convert.FromHexString(LegacyNumericHex), bag);
        Assert.Equal(24, HmiPropertyBag.Parse(bag).Count);
    }

    [Fact]
    public void Bag_LegacyBinaryText_MatchesReference()
    {
        var bag = HmiPropertyBag.BuildMonoBinaryText(
            HmiFlavor.Legacy, LegacyFont, "costam prycisk", "cos tam przycisk", "cos tam przycisk");

        Assert.Equal(Convert.FromHexString(LegacyBinaryHex), bag);
        Assert.Equal(7, HmiPropertyBag.Parse(bag).Count);
    }

    // ------------------------------------------------------------ Fonts and panels

    [Fact]
    public void ParseLegacy_ReadsHeightAndWidths()
    {
        var metrics = HmiFontMetrics.ParseLegacy(LegacyFontBytes(9, 6));

        Assert.NotNull(metrics);
        Assert.Equal(9, metrics.Height);
        Assert.Equal(6, metrics.WidthOf((byte)'A'));
        Assert.Equal(0, metrics.WidthOf(31));
        Assert.Equal(13, metrics.Measure("A\u0105"));
    }

    [Fact]
    public void ParseLegacy_TooShort_ReturnsNull()
    {
        Assert.Null(HmiFontMetrics.ParseLegacy(new byte[HmiFontMetrics.LegacyMinimumLength - 1]));
    }

    [Theory]
    [InlineData("V120-22-R2C", false, 128, 64, false)]
    [InlineData("V130-33-RA22", true, 128, 64, false)]
    [InlineData("V230-13-B20", false, 128, 64, false)]
    [InlineData("V260-18-B20", false, 240, 64, false)]
    [InlineData("V280-18-B20", false, 320, 240, true)]
    [InlineData("V290-19-B20", false, 320, 240, true)]
    [InlineData("V530-53-B20", false, 320, 240, true)]
    public void TryCreate_KnownPanel(string model, bool compact, int width, int height, bool touch)
    {
        var panel = HmiPanel.TryCreate(compact ? HmiFlavor.Compact : HmiFlavor.Legacy, model, Fonts(LegacyFont));

        Assert.NotNull(panel);
        Assert.Equal(new HmiScreen(width, height), panel.Screen);
        Assert.Equal(touch, panel.HasTouch);
    }

    [Theory]
    [InlineData("V290-19-C30B", false)]
    [InlineData("V130-33-RA22", false)]
    [InlineData("V280-18-B20", true)]
    [InlineData("V350-35-R34", false)]
    public void TryCreate_UnsupportedPanelOrFamily_ReturnsNull(string model, bool compact)
    {
        Assert.Null(HmiPanel.TryCreate(compact ? HmiFlavor.Compact : HmiFlavor.Legacy, model, Fonts(LegacyFont)));
    }

    // ------------------------------------------------------------ Screen definitions

    [Fact]
    public void Resolve_CompactScreen_UsesDefaultOperandTypes()
    {
        var specs = ResolveElements(
            V130(),
            """
            {"type":"label","x":0,"y":0,"width":40,"height":12,"text":"AB"},
            {"type":"numeric","x":0,"y":14,"width":60,"height":12,"operand":10,"keypad":true},
            {"type":"binarytext","x":0,"y":28,"width":40,"height":12,"operand":22,"textOff":"OFF","textOn":"ON"}
            """);

        var elements = Assert.Single(specs).Elements;
        Assert.Equal(3, elements.Count);
        Assert.Equal(HmiCodes.OperandMi, elements[1].VarOprndType);
        Assert.Equal(-1, elements[1].TouchOprndAddr);
        Assert.Equal(HmiCodes.OperandMb, elements[2].VarOprndType);
        Assert.NotNull(elements[1].Binary);
        Assert.NotNull(elements[2].Binary);
    }

    [Fact]
    public void Resolve_TouchPanel_ButtonAndKeypad()
    {
        var specs = ResolveElements(
            V280(),
            """
            {"type":"numeric","x":0,"y":0,"width":60,"height":12,"operand":10,"keypad":true},
            {"type":"button","x":0,"y":20,"width":40,"height":20,"text":"GO","operand":1}
            """,
            """{"touch":57,"operandType":"SB","target":1}""");

        var screen = Assert.Single(specs);
        Assert.Equal(-2, screen.Elements[0].TouchOprndAddr);
        Assert.Equal(1, screen.Elements[1].TouchOprndAddr);
        Assert.Equal(HmiCodes.OperandSb, Assert.Single(screen.Jumps).OperandType);
    }

    [Theory]
    [InlineData("""{"type":"label","x":0,"y":0,"width":40,"height":12,"text":"A","color":"Red"}""")]
    [InlineData("""{"type":"bargraph","x":0,"y":0,"width":40,"height":12,"operand":1}""")]
    [InlineData("""{"type":"button","x":0,"y":0,"width":40,"height":12,"text":"A","operand":1}""")]
    [InlineData("""{"type":"label","x":0,"y":0,"width":40,"height":12,"text":"A","font":"Small"}""")]
    [InlineData("""{"type":"label","x":0,"y":0,"width":5,"height":12,"text":"A"}""")]
    public void Resolve_InvalidCompactElement_IsOneError(string element)
    {
        var ex = Assert.Throws<DefinitionException>(() => ResolveElements(V130(), element));

        Assert.Single(ex.Issues);
    }

    [Fact]
    public void Resolve_SystemBitJumpOutOfRange_Throws()
    {
        Assert.Throws<DefinitionException>(
            () => ResolveElements(V130(), string.Empty, """{"touch":512,"operandType":"SB","target":1}"""));
    }

    [Fact]
    public void Resolve_ElevenJumps_Throws()
    {
        var jumps = string.Join(",", Enumerable.Range(1, 11).Select(i => $$"""{"touch":{{i}},"target":1}"""));

        Assert.Throws<DefinitionException>(() => ResolveElements(V130(), string.Empty, jumps));
    }

    [Fact]
    public void ColorPanel_SystemBitJump_Throws()
    {
        var definition = HmiDisplayDefinition.Parse(
            """{"displays":[{"name":"E1","jumps":[{"touch":57,"operandType":"SB","target":1}]}]}""");

        Assert.Throws<DefinitionException>(() => definition.Resolve());
    }

    // ------------------------------------------------------------ Manifest and planner

    private const string MonoManifest = """
        {"displays":{"definition":{"displays":[{"name":"E1",
          "elements":[{"type":"numeric","x":0,"y":0,"width":60,"height":12,"operand":10}],
          "jumps":[{"touch":57,"operandType":"SB","target":1}]}]}}}
        """;

    private static readonly (string Table, string Column)[] LegacyColumns =
    [
        ("LdrFunctions", "FuncID"),
        ("LdrStrips", "StripID"),
        ("Pages", "Id"),
        ("HMI_Elements", "ID"),
    ];

    private static ProjectSnapshot Snapshot(ProjectSchemaProfile? schema, int fontId = 0, byte[]? font = null) => new()
    {
        WrittenOperands = new HashSet<(int Type, int Address)>(),
        MaxStripId = 100,
        MaxElementId = 500,
        MaxRiseFallId = 10,
        MaxFuncId = 7,
        MaxHmiElementId = 300,
        MaxPageId = 4,
        MaxTrendId = 2,
        MaxGuid = 1000,
        Functions = [new SnapshotFunction(3, "Istniejaca", 3)],
        Operands = [],
        Pt58Length = 24,
        Schema = schema,
        HmiFonts = font is null ? new Dictionary<int, byte[]>() : new Dictionary<int, byte[]> { [fontId] = font },
    };

    [Fact]
    public void Manifest_DeferredDisplayError_IsKeptOrThrownWithTheSameMessage()
    {
        // The operand keeps the manifest non-empty when the screens are rejected.
        var parsed = ProjectManifest.Parse(
            MonoManifest.Replace("{\"displays\":{\"definition\"", "{\"operands\":[{\"address\":\"MI 10\",\"description\":\"Level\"}],\"displays\":{\"definition\"", StringComparison.Ordinal));

        var direct = Assert.Throws<DefinitionException>(() => parsed.Resolve(AppContext.BaseDirectory));
        var deferred = parsed.Resolve(AppContext.BaseDirectory, "manifest", deferDisplayErrors: true);
        var applied = Assert.Throws<DefinitionException>(
            () => ProjectDisplayTargeting.Apply(deferred, Snapshot(null), "V350-35-R34", "manifest"));

        Assert.NotNull(deferred.Displays?.Deferred);
        Assert.Equal(direct.Message, applied.Message);
    }

    [Fact]
    public void Manifest_DeferredDisplayErrorOnly_IsNotReportedAsEmptyManifest()
    {
        var deferred = ProjectManifest.Parse(MonoManifest).Resolve(AppContext.BaseDirectory, "manifest", deferDisplayErrors: true);
        var applied = Assert.Throws<DefinitionException>(
            () => ProjectDisplayTargeting.Apply(deferred, Snapshot(null), "V350-35-R34", "manifest"));

        Assert.NotEmpty(applied.Issues);
        Assert.All(applied.Issues, i => Assert.StartsWith(ProjectManifest.DisplaysLocation, i.Location, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Planner_MonochromeProject_PlansScreensWithoutPrj042(bool compact)
    {
        var snapshot = compact
            ? Snapshot(
                ProjectSchemaProfile.Create(313, LegacyColumns),
                CompactFont,
                HmiFontMetricsTests.Header(10, 6))
            : Snapshot(ProjectSchemaProfile.Create(28, LegacyColumns), LegacyFont, LegacyFontBytes(10, 6));
        var model = compact ? "V130-33-RA22" : "V280-18-B20";
        var manifest = ProjectDisplayTargeting.Apply(
            ProjectManifest.Parse(MonoManifest).Resolve(AppContext.BaseDirectory, "manifest", deferDisplayErrors: true),
            snapshot,
            model,
            "manifest");

        var plan = ProjectPlanner.Plan(
            manifest, snapshot, new ProjectPlanOptions(CanCreateFunctions: false, IsTemplateMode: false, PanelModel: model));

        Assert.DoesNotContain(plan.Issues, i => i.Code == ProjectIssueCodes.SchemaFeatureUnsupported);
        Assert.Equal(HmiCodes.OperandSb, Assert.Single(plan.Jumps).JumpOpType);
        Assert.NotEmpty(plan.HmiOperands);
    }

    [Fact]
    public void Planner_EditOperationsOnLegacyProject_IsPrj042()
    {
        var snapshot = Snapshot(ProjectSchemaProfile.Create(28, LegacyColumns), LegacyFont, LegacyFontBytes(10, 6));
        var manifest = ProjectManifest.Parse(
                """{"displays":{"operations":[{"op":"relabel","element":12,"expect":{"text":"A"},"text":"B"}]}}""")
            .Resolve(AppContext.BaseDirectory, "manifest", deferDisplayErrors: true);

        var plan = ProjectPlanner.Plan(
            ProjectDisplayTargeting.Apply(manifest, snapshot, "V280-18-B20", "manifest"),
            snapshot,
            new ProjectPlanOptions(CanCreateFunctions: false, IsTemplateMode: false, PanelModel: "V280-18-B20"));

        Assert.Contains(plan.Issues, i => i.Code == ProjectIssueCodes.SchemaFeatureUnsupported);
    }

    // ------------------------------------------------------------ Verifier

    [Theory]
    [InlineData(24, false)]
    [InlineData(23, true)]
    public void Verify_LegacyLabel_HasNoWidthMargin(int width, bool expected)
    {
        var snapshot = new ProjectVerifySnapshot
        {
            HmiLayout = [new VerifyHmiLayoutRow(1, 1, HmiCodes.Label, 0, 0, 0, width, 10, 0, LegacyFont, -1, -1, null, "ABCD")],
            HmiPurposes = [],
            Fonts = [new VerifyFontRow(LegacyFont, LegacyFontBytes(10, 6), IsLegacy: true)],
            Signature = ProjectSignatureState.Verified,
            Scope = ProjectVerifyScope.Full with { FlatTextMargin = 0 },
        };

        var report = ProjectVerifier.Verify(snapshot);

        Assert.Equal(expected, report.Has(ProjectIssueCodes.VerifyHmiTextOverflow));
    }
}
