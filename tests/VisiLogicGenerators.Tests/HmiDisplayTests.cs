using System.Buffers.Binary;
using System.Text;
using VisiLogicGenerators.Core.Common;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Verification;

namespace VisiLogicGenerators.Tests;

public sealed class HmiDisplayTests
{
    private const string TwoScreens = """
        {"displays":[
          {"name":"1_Przeglad","startup":true,
           "elements":[
             {"type":"label","x":10,"y":3,"width":300,"height":18,"text":"Pompa 1","color":"White","background":"Black"},
             {"type":"numeric","x":10,"y":30,"width":100,"height":22,"operand":10},
             {"type":"button","x":5,"y":210,"width":100,"height":26,"text":"Dalej","operand":1}],
           "jumps":[{"touch":1,"target":2}]},
          {"name":"2_Ustawienia","elements":[{"type":"bargraph","x":0,"y":0,"width":50,"height":50,"operand":11,"text":"Poziom"}]}
        ]}
        """;

    [Fact]
    public void Palette_UsesVisiLogicIndices()
    {
        Assert.Equal(0, HmiColors.Red);
        Assert.Equal(5, HmiColors.Cyan);
        Assert.Equal(6, HmiColors.White);
        Assert.Equal(7, HmiColors.Black);
        Assert.Equal(74, HmiColors.DefaultPageBackground);
        Assert.True(HmiColors.TryParse("white", out var white));
        Assert.Equal(6, white);
        Assert.False(HmiColors.TryParse("ButtonGray", out _));
    }

    [Fact]
    public void BinaryTextBag_HasSignatureTotalLengthAndVisiLogicLastRecord()
    {
        var bag = HmiPropertyBag.BuildBinaryText("STOP", HmiColors.Black, HmiColors.Silver, "PRACA", HmiColors.White, HmiColors.ButtonGreen);

        Assert.Equal(0x93, bag[0]);
        Assert.Equal(0xB2, bag[1]);
        Assert.Equal(0, bag.Length % 4);
        Assert.Equal(bag.Length, BinaryPrimitives.ReadInt32LittleEndian(bag.AsSpan(4)));
        Assert.Contains("drawingtext_txt", Encoding.Unicode.GetString(bag), StringComparison.Ordinal);

        var properties = HmiPropertyBag.Parse(bag);
        Assert.Equal(18, properties.Count);
        Assert.Equal("storagelibnum", properties[^1].Name);
        Assert.Equal("STOP", properties[0].TextValue);
        Assert.Equal<int?>(HmiColors.Black, properties.Single(p => p.Name == "colorfore_1").IntValue);

        var lastStart = bag.Length - (12 + (2 * "storagelibnum".Length) + 4);
        lastStart -= lastStart % 4;
        Assert.Equal(8 - lastStart, BinaryPrimitives.ReadInt32LittleEndian(bag.AsSpan(lastStart + 8)));
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Wartości natywnego binarytext z projektu VisiLogic (124 pola): CRC czcionki zamiast 0, Flat3D 0,
    // ColorForeTouch 98, kolory kolumn i drawingtext_* = stan 0. FontNumber 0 / Flat3D 3 dawały niewidoczny napis.
    [Fact]
    public void BinaryText_WritesNativeFontFlat3DTouchColorsAndState0()
    {
        const string json = """
            {"displays":[{"name":"1_Stan","elements":[
              {"type":"binarytext","x":10,"y":10,"width":150,"height":20,"operand":598,
               "textOff":"Tylko alarm","textOn":"Pauza","colorOn":"Black","backgroundOn":"ButtonGreen","font":"Medium"}]}]}
            """;

        var spec = HmiDisplayDefinition.Parse(json).Resolve().Single().Elements.Single();

        Assert.Equal(HmiFonts.Medium, spec.FontNumber);
        Assert.Equal(0, spec.Flat3D);
        Assert.Equal(HmiColors.Navy, spec.ColorFore);
        Assert.Equal(HmiColors.LightSteelBlue, spec.ColorBack);
        Assert.Equal(HmiColors.Navy, spec.ColorForeTouch);
        Assert.Equal(HmiColors.LightSteelBlue, spec.ColorBackTouch);

        var bag = HmiPropertyBag.Parse(spec.Binary!).ToDictionary(p => p.Name);
        Assert.Equal("Tylko alarm", bag["drawingtext_txt"].TextValue);
        Assert.Equal<int?>(HmiFonts.Medium, bag["drawingtext_fontnumber"].IntValue);
        Assert.Equal<int?>(HmiColors.Navy, bag["drawingtext_colorfore"].IntValue);
        Assert.Equal<int?>(HmiColors.LightSteelBlue, bag["drawingtext_colorback"].IntValue);
        Assert.Equal<int?>(HmiColors.Black, bag["colorfore_2"].IntValue);
        Assert.Equal<int?>(HmiColors.ButtonGreen, bag["colorback_2"].IntValue);
    }

    [Fact]
    public void BinaryText_DefaultFontIsSmallAndFrameColorsAreRejected()
    {
        const string ok = """
            {"displays":[{"name":"1_Stan","elements":[{"type":"binarytext","x":0,"y":0,"width":100,"height":20,"operand":1,"textOff":"A","textOn":"B"}]}]}
            """;
        const string frame = """
            {"displays":[{"name":"1_Stan","elements":[{"type":"binarytext","x":0,"y":0,"width":100,"height":20,"operand":1,"color":"Black"}]}]}
            """;

        var spec = HmiDisplayDefinition.Parse(ok).Resolve().Single().Elements.Single();

        Assert.Equal(HmiFonts.Small, spec.FontNumber);
        Assert.Throws<DefinitionException>(() => HmiDisplayDefinition.Parse(frame).Resolve());
    }

    [Fact]
    public void Rewrite_SameValue_ReproducesTemplateBytes()
    {
        var template = File.ReadAllBytes(TemplatePath("numeric_propertybag.bin"));

        var rewritten = HmiPropertyBag.Rewrite(template, new Dictionary<string, int> { ["leadingtype"] = 0 }, null);

        Assert.Equal(template, rewritten);
    }

    [Fact]
    public void NumericBag_ReplacesFontColorFormatAndStorageFont()
    {
        var template = File.ReadAllBytes(TemplatePath("numeric_propertybag.bin"));
        var spec = HmiElements.Numeric(0, 0, 80, 20, 10, keypad: false, null, HmiColors.White, HmiColors.Black, HmiFonts.Medium, "999.9", " C");

        var bag = HmiPropertyBag.Rewrite(template, spec.BagInts, spec.BagTexts);
        var properties = HmiPropertyBag.Parse(bag).ToDictionary(p => p.Name);

        Assert.Equal(HmiPropertyBag.Parse(template).Select(p => p.Name), HmiPropertyBag.Parse(bag).Select(p => p.Name));
        Assert.Equal<int?>(HmiFonts.Medium, properties["fontnumber"].IntValue);
        Assert.Equal<int?>(HmiCodes.StorageFont, properties["storagefont"].IntValue);
        Assert.Equal<int?>(HmiColors.White, properties["colorfore"].IntValue);
        Assert.Equal("999.9", properties["format"].TextValue);
        Assert.Equal(" C", properties["postfix"].TextValue);
        Assert.DoesNotContain(properties.Values, p => p.IntValue == -1006582454);
        Assert.Equal(HmiCodes.VariableHatch, spec.HatchStyle);
        Assert.Equal(1, spec.DefaultDisplay);
    }

    [Fact]
    public void Rewrite_UnknownKey_Throws()
    {
        var bag = HmiPropertyBag.BuildBinaryText("A", 7, 6, "B", 6, 7);

        Assert.Throws<InvalidDataException>(() => HmiPropertyBag.Rewrite(bag, new Dictionary<string, int> { ["nieistnieje"] = 1 }, null));
    }

    [Fact]
    public void Rectangle_UsesVisiLogicFrameAttributes()
    {
        var frame = HmiElements.Rectangle(0, 0, 100, 50, HmiColors.Black, HmiColors.Transparent);

        Assert.Equal(HmiCodes.HatchNone, frame.HatchStyle);
        Assert.Equal(1, frame.PenWidth);
        Assert.Equal(HmiCodes.FrameHatchColor, frame.ColorHatch);
        Assert.Equal(HmiColors.Transparent, frame.ColorBack);
    }

    [Fact]
    public void Plan_AssignsIdsGuidsAndJumps()
    {
        var plan = HmiPlanner.Plan(HmiDisplayDefinition.Parse(TwoScreens).Resolve());

        Assert.Equal(new[] { 1, 2 }, plan.Displays.Select(d => d.Id).ToArray());
        Assert.Equal(new[] { 1, 2 }, plan.Displays.Select(d => d.ModuleId).ToArray());
        Assert.Equal(new[] { 10, 20 }, plan.Displays.Select(d => d.Guid).ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4 }, plan.Elements.Select(e => e.Id).ToArray());
        Assert.Equal(new[] { 101, 102, 103, 201 }, plan.Elements.Select(e => e.Guid).ToArray());

        var jump = Assert.Single(plan.Jumps);
        Assert.Equal(new PlannedJump(1, 1, HmiCodes.OperandMb, 1, HmiCodes.JumpDisplayType, 2), jump);
        Assert.Contains(plan.Operands, o => o.ElementId == 3 && o.Purpose == 2 && o.Address == 1);
        Assert.Contains(plan.Operands, o => o.ElementId == 2 && o.Type == HmiCodes.OperandMi && o.Purpose == 1);
    }

    [Fact]
    public void ExampleFile_LoadsResolvesAndPlansWithoutErrors()
    {
        var displays = HmiDisplayDefinition.Load(ExampleFiles.Path("display.json")).Resolve();

        var plan = HmiPlanner.Plan(displays);

        Assert.Equal(2, plan.Displays.Count);
        Assert.Equal(4, plan.Jumps.Count);
    }

    [Fact]
    public void Resolve_CollectsErrorsFromManyElements()
    {
        const string json = """
            {"displays":[{"name":"Ekran","elements":[
              {"type":"label","x":0,"y":0,"width":10,"height":10,"color":"Fioletowy"},
              {"type":"hologram","x":0,"y":0,"width":10,"height":10},
              {"type":"label","x":300,"y":0,"width":50,"height":10}]}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => HmiDisplayDefinition.Parse(json).Resolve());

        Assert.Contains("Fioletowy", ex.Message, StringComparison.Ordinal);
        Assert.Contains("hologram", ex.Message, StringComparison.Ordinal);
        Assert.Contains("poza ekranem", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RejectsElementsThatVisiLogicWouldNotCompile()
    {
        const string json = """
            {"displays":[{"name":"Ekran","elements":[
              {"type":"label","x":0,"y":0,"width":60,"height":12,"text":"SEK 1"},
              {"type":"label","x":0,"y":20,"width":100,"height":16,"text":"KOMORA 9 | SUSZARNIA ELEKTRYCZNA"},
              {"type":"button","x":0,"y":40,"width":80,"height":26,"text":"PROCES"},
              {"type":"label","x":0,"y":70,"width":80,"height":18,"text":"X","font":"Komiks"},
              {"type":"numeric","x":0,"y":90,"width":80,"height":20,"operand":5,"format":"99,9"}],
             "jumps":[{"touch":7,"target":1}]}]}
            """;

        var ex = Assert.Throws<DefinitionException>(() => HmiDisplayDefinition.Parse(json).Resolve());

        Assert.Contains("wysokość 12 px", ex.Message, StringComparison.Ordinal);
        Assert.Contains("wymaga ok.", ex.Message, StringComparison.Ordinal);
        Assert.Contains("wymagane pole 'operand'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Komiks", ex.Message, StringComparison.Ordinal);
        Assert.Contains("99,9", ex.Message, StringComparison.Ordinal);
        Assert.Contains("bitu MB 7", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_RejectsMoreThanFourJumpsAndUnknownTargets()
    {
        var jumps = Enumerable.Range(0, 5).Select(i => new HmiJumpSpec(i, 1)).ToList();
        HmiDisplaySpec[] displays = [new HmiDisplaySpec("A", true, [], jumps), new HmiDisplaySpec("B", false, [], [new HmiJumpSpec(1, 9)])];

        var ex = Assert.Throws<DefinitionException>(() => HmiPlanner.Plan(displays));

        Assert.Contains("maksymalnie", ex.Message, StringComparison.Ordinal);
        Assert.Contains("nieistniejącego ekranu 9", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifier_FlagsJumpOverflowAndPageMismatch()
    {
        var snapshot = new HmiSnapshot(
            [1],
            PagesAllCount: 2,
            NotesCount: 1,
            [new HmiElementRow(1, 1, HmiCodes.Variable, 0, 0, 400, 10, HasBinary: false)],
            Enumerable.Range(0, 5).Select(_ => new HmiJumpRow(1, 1)).ToList(),
            [new HmiOperandRow(99)]);

        var report = HmiDisplayVerifier.Verify(snapshot);

        Assert.False(report.IsValid);
        Assert.True(report.Has("VLD011"));
        Assert.True(report.Has("VLD021"));
        Assert.True(report.Has("VLD033"));
        Assert.True(report.Has("VLD034"));
        Assert.True(report.Has("VLD035"));
    }

    [Fact]
    public void Verifier_FlagsTextThatDoesNotFitHatchedFrameAndUnknownFont()
    {
        var snapshot = new HmiSnapshot(
            [1],
            PagesAllCount: 1,
            NotesCount: 1,
            [
                new HmiElementRow(1, 1, HmiCodes.Label, 0, 0, 185, 16, false, HmiFonts.Small, "KOMORA 9 | SUSZARNIA ELEKTRYCZNA"),
                new HmiElementRow(2, 1, HmiCodes.Rectangle, 0, 20, 100, 50, false, HatchStyle: 0, PenWidth: 0),
                new HmiElementRow(3, 1, HmiCodes.Label, 0, 80, 100, 20, false, -1006582454, "OK"),
            ],
            [],
            []);

        var report = HmiDisplayVerifier.Verify(snapshot);

        Assert.True(report.Has("VLD036"));
        Assert.True(report.Has("VLD037"));
        Assert.True(report.Has("VLD038"));
    }

    [Fact]
    public void Verifier_RaisedLimitProducesWarningInsteadOfError()
    {
        var snapshot = new HmiSnapshot(
            [1],
            PagesAllCount: 1,
            NotesCount: 1,
            [],
            Enumerable.Range(0, 5).Select(_ => new HmiJumpRow(1, 1)).ToList(),
            []);

        var report = HmiDisplayVerifier.Verify(snapshot, options: new HmiVerifyOptions(MaxJumpsPerDisplay: 8));

        Assert.True(report.IsValid);
        Assert.True(report.Has("VLD020"));
        Assert.True(report.Has("VLD022"));
    }

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Szablony .bin leżą w projekcie Cli; szukamy ich w górę drzewa katalogów, tak jak plików przykładów.
    internal static string TemplatePath(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "VisiLogicGenerators.Cli", "templates", fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Nie znaleziono szablonu {fileName} w drzewie katalogów.", fileName);
    }
}
