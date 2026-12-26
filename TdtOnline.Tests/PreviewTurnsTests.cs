using TdtOnline.Services;

namespace TdtOnline.Tests;

public sealed class PreviewTurnsTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
    private readonly PreviewTurns _turns = new();

    [Theory]
    [InlineData(PreviewMode.Off, false, 0)]
    [InlineData(PreviewMode.Focused, false, 0)]
    [InlineData(PreviewMode.All, true, 2)]
    [InlineData(PreviewMode.All, false, 3)]
    public void CuantosSeRenuevanALaVez_SegunElModoYLaMemoria(PreviewMode mode, bool lowMemory, int expected) =>
        Assert.Equal(expected, PreviewTurns.Rotating(mode, lowMemory));

    [Fact]
    public void Primero_LosQueNoHanEnseñadoNada_YLuegoElMasAntiguo()
    {
        Assert.Equal("A", _turns.Next(["A", "B", "C"], [], Now));
        _turns.Shown("A", Now);
        Assert.Equal("C", _turns.Next(["A", "B", "C"], ["B"], Now));
        _turns.Shown("B", Now.AddSeconds(1));
        _turns.Shown("C", Now.AddSeconds(2));
        Assert.Equal("A", _turns.Next(["C", "B", "A"], [], Now.AddSeconds(20)));
        Assert.Null(_turns.Next(["A"], ["A"], Now.AddSeconds(20)));
        Assert.Null(_turns.Next(["A"], [], Now.AddSeconds(5))); // recien renovado
        _turns.Clear();
        Assert.Equal("C", _turns.Next(["C", "B", "A"], [], Now));
    }

    [Fact]
    public void ElQueFalla_NoSeReintentaHastaPasadoUnRato()
    {
        _turns.Failed("A", Now);
        Assert.Null(_turns.Next(["A"], [], Now.AddMinutes(4)));
        Assert.Equal("A", _turns.Next(["A"], [], Now.AddMinutes(6)));
    }

    [Fact]
    public void DejaElSitio_ConImagenEnSeguida_SinImagenTrasUnRato()
    {
        Assert.False(PreviewTurns.GivesWay(Now, null, Now.AddSeconds(5)));
        Assert.True(PreviewTurns.GivesWay(Now, null, Now.AddSeconds(11)));
        Assert.False(PreviewTurns.GivesWay(Now, Now, Now.AddMilliseconds(100)));
        Assert.True(PreviewTurns.GivesWay(Now, Now, Now.AddSeconds(1)));
    }
}
