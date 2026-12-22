using VisiLogicGenerators.Core.Projects.Scaffold;
using static VisiLogicGenerators.Tests.ScaffoldTestData;

namespace VisiLogicGenerators.Tests;

// [INTENT AND RATIONALE]
// ADOX attributes before Tables.Append must reproduce the state of empty VisiLogic projects, not the column properties:
// BIT with Nullable = True and BINARY(n) with Fixed Length = True set as a flag at Append cause an OLE DB error.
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
