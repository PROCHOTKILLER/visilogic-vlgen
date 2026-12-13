using VisiLogicGenerators.Core.Projects.Scaffold;

namespace VisiLogicGenerators.Tests;

public sealed class JetDatabaseBuilderOrderViewsTests
{
    [Fact]
    public void OrderViews_WithoutDependencies_KeepsInputOrder()
    {
        ModelPackView[] views =
        [
            new("B", "SELECT * FROM TabelaB"),
            new("A", "SELECT * FROM TabelaA"),
        ];

        var ordered = JetDatabaseBuilder.OrderViews(views);

        Assert.Equal(new[] { "B", "A" }, ordered.Select(v => v.Name));
    }

    [Fact]
    public void OrderViews_PlacesReferencedViewBeforeDependent()
    {
        ModelPackView[] views =
        [
            new("Widok2", "SELECT * FROM Widok1 WHERE x = 1"),
            new("Widok1", "SELECT * FROM Tabela"),
        ];

        var ordered = JetDatabaseBuilder.OrderViews(views);

        Assert.Equal(new[] { "Widok1", "Widok2" }, ordered.Select(v => v.Name));
    }

    [Fact]
    public void OrderViews_HandlesChainAndIgnoresCaseAndPartialNames()
    {
        ModelPackView[] views =
        [
            new("C", "SELECT * FROM [b]"),
            new("B", "SELECT * FROM a"),
            new("A", "SELECT * FROM Tabela"),
            new("Ab", "SELECT * FROM Tabela"),
        ];

        var ordered = JetDatabaseBuilder.OrderViews(views).Select(v => v.Name).ToList();

        Assert.True(ordered.IndexOf("A") < ordered.IndexOf("B"));
        Assert.True(ordered.IndexOf("B") < ordered.IndexOf("C"));
        Assert.Equal(4, ordered.Count);
    }

    [Fact]
    public void OrderViews_Cycle_ThrowsInvalidDataException()
    {
        ModelPackView[] views =
        [
            new("A", "SELECT * FROM B"),
            new("B", "SELECT * FROM A"),
        ];

        Assert.Throws<InvalidDataException>(() => JetDatabaseBuilder.OrderViews(views));
    }

    [Fact]
    public void OrderViews_Empty_ReturnsEmpty()
    {
        Assert.Empty(JetDatabaseBuilder.OrderViews([]));
    }
}
