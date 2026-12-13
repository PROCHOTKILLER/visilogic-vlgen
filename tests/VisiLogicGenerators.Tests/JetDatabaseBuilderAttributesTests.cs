using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

// [INTENCJA I POWÓD DZIAŁANIA]
// Atrybuty ADOX przed Tables.Append muszą odtwarzać stan pustych projektów VisiLogic, a nie właściwości kolumny:
// BIT z Nullable = True i BINARY(n) z Fixed Length = True z flagą przy Append dają błąd OLE DB.
public sealed class JetDatabaseBuilderAttributesTests
{
    private const int TypeBinary = 204;

    [Theory]
    [InlineData(TypeInteger, true, true, 3)]
    [InlineData(TypeInteger, true, false, 1)]
    [InlineData(TypeVarWChar, false, true, 2)]
    [InlineData(TypeVarWChar, false, false, 0)]
    [InlineData(TypeLongVarBinary, false, true, 2)]
    [InlineData(TypeBoolean, true, true, 1)]
    [InlineData(TypeBoolean, true, false, 1)]
    [InlineData(TypeBinary, true, true, 2)]
    public void AttributesOf_MatchesEmptyVisiLogicProjects(int type, bool fixedLength, bool nullable, int expected)
    {
        var column = Column("Kolumna", type, nullable) with { FixedLength = fixedLength };

        Assert.Equal(expected, JetDatabaseBuilder.AttributesOf(column));
    }
}
