using TdtOnline.Localization;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>El reproductor sin ExoPlayer (<see cref="PlayerPresenter"/>).</summary>
[Collection(nameof(LocCollection))]
public sealed class PlayerPresenterTests : IDisposable
{
    private readonly string _override = Loc.Override;
    private readonly TempDir _dir = new();
    private readonly FakePlayerView _view = new();
    private readonly UserPreferences _prefs = ScreenData.Prefs();
    private DateTime _now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    public PlayerPresenterTests() => Loc.Override = "en";

    public void Dispose()
    {
        Loc.Override = _override;
        _dir.Dispose();
    }

    private PlayerPresenter Presenter(string? name, string[]? urls, string? epgId = null, string? resolver = null,
        Func<string, CancellationToken, Task<string[]>>? resolve = null) =>
        new(_view, _prefs, ScreenData.Epg(_dir), name, urls, epgId, resolver, resolve, () => _now);

    [Fact]
    public async Task Create_TitleFavoriteGuideAndLastChannel()
    {
        await Presenter("La 1", ["u1"], "La1.TV").CreateAsync();

        Assert.Equal("La 1", _view.Title);
        Assert.Equal([false], _view.Favorite);
        Assert.Equal("La 1", _prefs.LastChannel);
        var (info, description) = Assert.Single(_view.Programs);
        Assert.EndsWith(" · Telediario", info);
        Assert.Equal("Noticias", description);
    }

    [Fact]
    public async Task Create_ProgramWithoutDescriptionNoGuideAndNoName()
    {
        await Presenter("Antena 3", [], "A3.TV").CreateAsync();
        Assert.Null(Assert.Single(_view.Programs).Description);

        _view.Programs.Clear();
        await Presenter("Otro", [], "NoEsta.TV").CreateAsync();
        await Presenter("Otro", [], " ").CreateAsync();
        Assert.Empty(_view.Programs);

        _prefs.LastChannel = "La 1";
        await Presenter(null, null).CreateAsync();
        Assert.Equal(string.Empty, _view.Title);
        Assert.Equal("La 1", _prefs.LastChannel);
    }

    [Fact]
    public void ToggleFavorite_ByButtonOrTheYellowKey()
    {
        var presenter = Presenter("La 1", ["u1"]);

        Assert.True(presenter.KeyDown(KeyCodes.ProgYellow));
        Assert.Equal([true], _view.Favorite);
        Assert.Equal([Loc.Format("FavoriteAdded", "La 1")], _view.Messages);

        Assert.True(presenter.KeyDown(KeyCodes.ButtonY));
        presenter.ToggleFavorite();
        Assert.Equal([true, false, true], _view.Favorite);

        Assert.False(presenter.KeyDown(KeyCodes.DpadUp));
        Assert.Equal(3, _view.Messages.Count);
    }

    [Fact]
    public async Task Start_PlaysTheFirstAndOnFailureTheNextUntilTheyRunOut()
    {
        var presenter = Presenter("La 1", ["u1", "u2"]);

        await presenter.StartAsync();
        Assert.Equal(["u1"], _view.Played);
        Assert.Equal([null], _view.Errors);

        await presenter.PlaybackFailedAsync();
        Assert.Equal(["u1", "u2"], _view.Played);
        Assert.Equal([null, Loc.Get("Trying"), null], _view.Errors);

        await presenter.PlaybackFailedAsync();
        Assert.Equal(2, _view.Played.Count);
        Assert.Equal(Loc.Get("PlayFailed"), _view.Errors[^1]);
    }

    [Fact]
    public async Task Start_WithoutPlayerOrAddressesSaysItCannotPlay()
    {
        await Presenter("La 1", []).StartAsync();
        Assert.Equal([Loc.Get("PlayFailed")], _view.Errors);

        _view.HasPlayer = false;
        await Presenter("La 1", ["u1"]).StartAsync();
        Assert.Empty(_view.Played);
        Assert.Equal(Loc.Get("PlayFailed"), _view.Errors[^1]);
    }

    [Fact]
    public async Task Resolver_AsksForTheAddressAndAsksAgainWhenItExpires()
    {
        var asked = new List<string>();
        var presenter = Presenter("DMAX", null, resolver: "sonic:es:1", resolve: (spec, _) =>
        {
            asked.Add(spec);
            return Task.FromResult(new[] { $"r{asked.Count}" });
        });

        await presenter.StartAsync();
        Assert.Equal(["sonic:es:1"], asked);
        Assert.Equal(["r1"], _view.Played);
        Assert.Equal([Loc.Get("Trying"), null], _view.Errors);

        // Falla enseguida: no se vuelve a pedir (sin bucle) y no quedan mas direcciones.
        await presenter.PlaybackFailedAsync();
        Assert.Single(asked);
        Assert.Equal(Loc.Get("PlayFailed"), _view.Errors[^1]);

        // Pasado el tiempo, la direccion caduca: se pide otra.
        _now += StreamFailover.ResolveCooldown + TimeSpan.FromSeconds(1);
        await presenter.PlaybackFailedAsync();
        Assert.Equal(2, asked.Count);
        Assert.Equal(["r1", "r2"], _view.Played);
    }

    [Fact]
    public async Task Resolver_StoppedOrWithoutPlayerMeanwhileDoesNotPlay()
    {
        var gate = new TaskCompletionSource<string[]>();
        var presenter = Presenter("DMAX", null, resolver: "sonic:es:1", resolve: (_, _) => gate.Task);

        var start = presenter.StartAsync();
        presenter.Stop();
        presenter.Stop();
        gate.SetResult(["r1"]);
        await start;
        Assert.Empty(_view.Played);

        _view.HasPlayer = false;
        await Presenter("DMAX", null, resolver: "sonic:es:1", resolve: (_, _) => Task.FromResult(new[] { "r1" })).StartAsync();
        Assert.Empty(_view.Played);
    }

    [Fact]
    public async Task Resolver_ByDefaultIsSonicLive()
    {
        // Especificacion mala: SonicLive no sale a la red y no da direccion.
        await Presenter("DMAX", null, resolver: "sonic:es").StartAsync();

        Assert.Equal([Loc.Get("Trying"), Loc.Get("PlayFailed")], _view.Errors);
    }
}
