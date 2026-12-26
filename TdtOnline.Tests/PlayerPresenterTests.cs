using TdtOnline.Localization;
using TdtOnline.Models;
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

        Assert.False(presenter.KeyDown(KeyCodes.DpadLeft));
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

    // ---------- CANAL+ / CANAL- ----------

    private static Channel Ch(string name, string? epg = null) =>
        new() { Name = name, EpgId = epg, StreamUrls = ["https://a/" + name + ".m3u8"] };

    private static readonly Channel[] Generalistas = [Ch("La 1", "La1.TV"), Ch("Antena 3", "A3.TV"), Ch("Cuatro")];

    private PlayerPresenter Zapping(string name, IReadOnlyList<Channel>? playlist, Func<Task<IReadOnlyList<Channel>>>? loadAll = null) =>
        new(_view, _prefs, ScreenData.Epg(_dir), name, ["https://a/" + name + ".m3u8"], null, null, utcNow: () => _now,
            playlist: playlist, loadAll: loadAll);

    [Fact]
    public async Task ChannelUp_GoesToTheNextOfTheListAndShowsItsNameGuideAndStream()
    {
        var presenter = Zapping("La 1", Generalistas);
        await presenter.CreateAsync();
        await presenter.StartAsync();

        await presenter.ChangeChannelAsync(1);

        Assert.Equal("Antena 3", presenter.ChannelName);
        Assert.Equal("Antena 3", _view.Title);
        Assert.Equal("Antena 3", _prefs.LastChannel);
        Assert.Equal(1, _view.Banners);
        Assert.Equal(1, _view.ProgramsCleared);
        Assert.Equal(["https://a/La 1.m3u8", "https://a/Antena 3.m3u8"], _view.Played);
        await ScreenData.WaitUntil(() => _view.Programs.Count == 1);
        Assert.EndsWith(" · Sin descripcion", _view.Programs.Single().Info);
    }

    [Fact]
    public async Task ChannelKeys_WrapAroundAtBothEnds()
    {
        var presenter = Zapping("Cuatro", Generalistas);

        Assert.True(presenter.KeyDown(KeyCodes.ChannelUp));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "La 1");

        Assert.True(presenter.KeyDown(KeyCodes.ChannelDown));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "Cuatro");

        Assert.True(presenter.KeyDown(KeyCodes.PageDown));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "Antena 3");

        Assert.True(presenter.KeyDown(KeyCodes.PageUp));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "Cuatro");

        Assert.Equal(["La 1", "Cuatro", "Antena 3", "Cuatro"], _view.Played.Select(u => u["https://a/".Length..^".m3u8".Length]));
        Assert.Equal("Cuatro", _prefs.LastChannel);
    }

    [Fact]
    public async Task UpAndDown_ChangeChannel_ForRemotesWithoutChannelButtons()
    {
        var presenter = Zapping("La 1", Generalistas);

        Assert.True(presenter.KeyDown(KeyCodes.DpadUp));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "Antena 3");

        Assert.True(presenter.KeyDown(KeyCodes.DpadDown));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "La 1");
    }

    [Fact]
    public async Task UpAndDown_WrapAroundAtBothEnds()
    {
        var presenter = Zapping("Cuatro", Generalistas);

        Assert.True(presenter.KeyDown(KeyCodes.DpadUp));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "La 1");

        Assert.True(presenter.KeyDown(KeyCodes.DpadDown));
        await ScreenData.WaitUntil(() => presenter.ChannelName == "Cuatro");
    }

    [Fact]
    public async Task ChangeChannel_ShowsTheNumberOfAllChannelsBeforeTheName()
    {
        // En la lista abierta es el segundo, pero su numero es el de «Todos», como en su tarjeta.
        IReadOnlyList<Channel> all = [Ch("X"), Ch("La 1"), Ch("Y"), Ch("Antena 3")];
        var presenter = Zapping("La 1", Generalistas, () => Task.FromResult(all));

        await presenter.ChangeChannelAsync(1);
        await ScreenData.WaitUntil(() => _view.Title == "4  Antena 3");
        Assert.Equal("Antena 3", presenter.ChannelName);
        Assert.Equal("Antena 3", _prefs.LastChannel);

        // Uno que no esta en «Todos» (otro idioma): solo el nombre.
        await presenter.ChangeChannelAsync(1);
        Assert.Equal("Cuatro", _view.Title);
    }

    [Fact]
    public async Task ChangeChannel_ALateNumberDoesNotReplaceTheNextChannel()
    {
        var all = new TaskCompletionSource<IReadOnlyList<Channel>>();
        var presenter = Zapping("La 1", Generalistas, () => all.Task);

        await presenter.ChangeChannelAsync(1);
        Assert.Equal("Antena 3", _view.Title);   // el nombre no espera al numero
        await presenter.ChangeChannelAsync(1);
        all.SetResult([Ch("Antena 3"), Ch("Cuatro")]);

        await ScreenData.WaitUntil(() => _view.Title == "2  Cuatro");
        await Task.Delay(100);
        Assert.Equal("2  Cuatro", _view.Title);
    }

    [Fact]
    public void OkSidesVolumeAndBack_AreLeftToTheSystemAndTheControls()
    {
        var presenter = Zapping("La 1", Generalistas);

        // OK, izquierda, derecha, volumen +, volumen -, silencio, atras, inicio.
        foreach (var key in new[] { 23, 21, 22, 24, 25, 164, 4, 3 })
        {
            Assert.False(PlayerPresenter.IsChannelKey(key));
            Assert.False(PlayerPresenter.IsZapKey(key, MediaKind.Tv, controlsVisible: false));
            Assert.False(presenter.KeyDown(key));
        }

        Assert.Equal("La 1", presenter.ChannelName);
        Assert.Equal(0, _view.Banners);
    }

    [Fact]
    public void UpAndDown_OnlyInTvAndWithTheControlsHidden()
    {
        Assert.True(PlayerPresenter.IsZapKey(KeyCodes.DpadUp, MediaKind.Tv, controlsVisible: false));
        Assert.True(PlayerPresenter.IsZapKey(KeyCodes.DpadDown, MediaKind.Tv, controlsVisible: false));
        Assert.False(PlayerPresenter.IsZapKey(KeyCodes.DpadUp, MediaKind.Tv, controlsVisible: true));
        Assert.False(PlayerPresenter.IsZapKey(KeyCodes.DpadDown, MediaKind.Radio, controlsVisible: false));
        Assert.False(PlayerPresenter.IsZapKey(KeyCodes.DpadLeft, MediaKind.Tv, controlsVisible: false));
    }

    [Theory]
    [InlineData(0, 24)]     // no se sabe: el minimo
    [InlineData(96, 24)]
    [InlineData(192, 48)]
    [InlineData(512, 64)]
    public void Buffer_IsAQuarterOfTheAppMemory_WithinLimits(int memoryClassMb, int expectedMb) =>
        Assert.Equal(expectedMb * 1024 * 1024, PlayerBuffer.TargetBytes(memoryClassMb));

    [Fact]
    public void ChannelKeys_AreTheChannelAndPageButtons()
    {
        Assert.True(PlayerPresenter.IsChannelKey(166));
        Assert.True(PlayerPresenter.IsChannelKey(167));
        Assert.True(PlayerPresenter.IsChannelKey(92));
        Assert.True(PlayerPresenter.IsChannelKey(93));
        Assert.False(PlayerPresenter.IsChannelKey(KeyCodes.DpadUp));
        Assert.False(PlayerPresenter.IsChannelKey(KeyCodes.ProgYellow));
    }

    [Fact]
    public async Task ChangeChannel_WithoutListUsesAllChannelsLoadedOnce()
    {
        var loads = 0;
        IReadOnlyList<Channel> all = [Ch("A"), Ch("B"), Ch("C")];
        var presenter = Zapping("B", null, () => { loads++; return Task.FromResult(all); });

        await presenter.ChangeChannelAsync(1);
        await presenter.ChangeChannelAsync(1);
        await presenter.ChangeChannelAsync(-1);

        Assert.Equal("C", presenter.ChannelName);
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task ChangeChannel_IfTheChannelIsNotInTheListUsesAllChannels()
    {
        IReadOnlyList<Channel> all = [Ch("X"), Ch("Y"), Ch("Otro")];
        var presenter = Zapping("Otro", Generalistas, () => Task.FromResult(all));

        await presenter.ChangeChannelAsync(-1);

        Assert.Equal("Y", presenter.ChannelName);
    }

    [Fact]
    public async Task ChangeChannel_WithNothingToChangeToDoesNothing()
    {
        // Sin lista ni forma de cargarla.
        await Zapping("La 1", null).ChangeChannelAsync(1);

        // La carga que falla se reintenta en la siguiente pulsacion.
        var attempts = 0;
        var failing = Zapping("La 1", null, () =>
        {
            attempts++;
            return Task.FromException<IReadOnlyList<Channel>>(new HttpRequestException("sin red"));
        });
        await failing.ChangeChannelAsync(1);
        await failing.ChangeChannelAsync(1);
        Assert.Equal(2, attempts);

        // Una lista con solo el canal que se ve.
        await Zapping("La 1", [Ch("La 1")]).ChangeChannelAsync(1);

        Assert.Null(_view.Title);
        Assert.Empty(_view.Played);
        Assert.Equal(0, _view.Banners);
    }

    [Fact]
    public async Task ChangeChannel_ARadioStationShowsItsLogoAndAResolverIsAskedFor()
    {
        IReadOnlyList<Channel> stations = [Ch("Emisora A"), new Channel { Name = "Emisora B", LogoUrl = "https://l/b.png", StreamUrls = ["https://s/b.aac"] }];
        var radio = new PlayerPresenter(_view, _prefs, ScreenData.Epg(_dir), "Emisora A", ["https://s/a.aac"], null, null,
            utcNow: () => _now, kind: MediaKind.Radio, playlist: stations);
        await radio.ChangeChannelAsync(1);
        Assert.Equal(["https://l/b.png"], _view.Artwork);
        Assert.Equal(["https://s/b.aac"], _view.Played);

        _view.Played.Clear();
        IReadOnlyList<Channel> tv = [Ch("La 1"), new Channel { Name = "DMAX", Resolver = "sonic:es:1" }];
        var withResolver = new PlayerPresenter(_view, _prefs, ScreenData.Epg(_dir), "La 1", ["u"], null, null,
            resolve: (_, _) => Task.FromResult(new[] { "https://r/dmax.m3u8" }), utcNow: () => _now, playlist: tv);
        await withResolver.ChangeChannelAsync(1);
        await ScreenData.WaitUntil(() => _view.Played.Count == 1);
        Assert.Equal(["https://r/dmax.m3u8"], _view.Played);
        Assert.Single(_view.Artwork);
    }

    [Fact]
    public async Task ChangeChannel_WithoutPlayerOnlyUpdatesTheScreen()
    {
        _view.HasPlayer = false;
        var presenter = Zapping("La 1", Generalistas);

        await presenter.ChangeChannelAsync(-1);

        Assert.Equal("Cuatro", _view.Title);
        Assert.Empty(_view.Played);
    }

    [Fact]
    public async Task ChangeChannel_TheProgramIsOnlyShownIfItIsStillTheChannelOnScreen()
    {
        // La guia llega (RunOnUi) cuando ya se ha vuelto a cambiar: ese programa ya no toca.
        var deferred = new DeferredPlayerView();
        var presenter = new PlayerPresenter(deferred, _prefs, ScreenData.Epg(_dir), "Cuatro", ["u"], null, null,
            utcNow: () => _now, playlist: Generalistas);

        var toLa1 = presenter.ChangeChannelAsync(1);
        deferred.RunPending();
        await toLa1;
        await ScreenData.WaitUntil(() => deferred.Pending > 0);

        // La guia de La 1 espera; mientras tanto, a Antena 3 (el cambio va antes que esa guia).
        var toA3 = presenter.ChangeChannelAsync(1);
        await ScreenData.WaitUntil(() => deferred.Pending == 2);
        deferred.RunAt(1);
        await toA3;
        await ScreenData.WaitUntil(() =>
        {
            deferred.RunPending();
            return deferred.Programs.Count > 0;
        });
        deferred.RunPending();

        Assert.Equal("Antena 3", presenter.ChannelName);
        Assert.Equal(["A3"], deferred.Programs.Select(p => p.Info.Contains("Sin descripcion") ? "A3" : p.Info));
    }

    [Fact]
    public void Step_WrapsAndStartsAtTheEndsWhenTheChannelIsNotThere()
    {
        Assert.Equal("Antena 3", PlayerLogic.Step(Generalistas, "la 1", 1)?.Name);
        Assert.Equal("Cuatro", PlayerLogic.Step(Generalistas, "La 1", -1)?.Name);
        Assert.Equal("La 1", PlayerLogic.Step(Generalistas, "Cuatro", 1)?.Name);
        Assert.Equal("La 1", PlayerLogic.Step(Generalistas, "Otro", 1)?.Name);
        Assert.Equal("Cuatro", PlayerLogic.Step(Generalistas, "Otro", -1)?.Name);
        Assert.Null(PlayerLogic.Step(Generalistas, "La 1", 0));
        Assert.Null(PlayerLogic.Step([], "La 1", 1));
        Assert.Null(PlayerLogic.Step([Ch("La 1")], "La 1", 1));
    }

    [Fact]
    public void Playlist_KeepsACopyPerKind()
    {
        var channels = new List<Channel>(Generalistas);
        PlayerPlaylist.Set(MediaKind.Radio, channels);
        channels.Clear();

        Assert.Equal(3, PlayerPlaylist.Get(MediaKind.Radio)!.Count);
        Assert.NotSame(PlayerPlaylist.Get(MediaKind.Radio), PlayerPlaylist.Get(MediaKind.Tv));
    }

    [Fact]
    public async Task For_TakesTheListOfItsKind()
    {
        PlayerPlaylist.Set(MediaKind.Radio, [Ch("Emisora A"), Ch("Emisora B")]);
        var presenter = PlayerPresenter.For(_view, new MemoryPreferenceStore(), _dir.Path,
            new PlayerRequest("Emisora A", ["u"], null, null, MediaKind.Radio, null));

        await presenter.ChangeChannelAsync(1);

        Assert.Equal("Emisora B", presenter.ChannelName);
    }

    /// <summary>Un reproductor cuyo hilo de interfaz va cuando la prueba quiere.</summary>
    private sealed class DeferredPlayerView : IPlayerView
    {
        private readonly List<Action> _pending = [];

        public void ShowNumberEntry(string? typed) { }
        public void ScheduleNumberTimeout(TimeSpan after) { }
        public void ScheduleSleep(TimeSpan? after) { }
        public void ShowSleepStatus(string? text) { }
        public void SleepFinished() { }
        public bool HasPlayer => false;
        public List<(string Info, string? Description)> Programs { get; } = [];

        public int Pending
        {
            get
            {
                lock (_pending)
                    return _pending.Count;
            }
        }

        public void RunPending()
        {
            List<Action> actions;
            lock (_pending)
            {
                actions = [.. _pending];
                _pending.Clear();
            }

            foreach (var action in actions)
                action();
        }

        public void RunAt(int index)
        {
            Action action;
            lock (_pending)
            {
                action = _pending[index];
                _pending.RemoveAt(index);
            }

            action();
        }

        public void RunOnUi(Action action)
        {
            lock (_pending)
                _pending.Add(action);
        }

        public void SetTitle(string name) { }
        public void SetFavorite(bool isFavorite) { }
        public void ShowMessage(string text) { }
        public void ShowProgram(string info, string? description) => Programs.Add((info, description));
        public void ClearProgram() { }
        public void ShowChannelBanner() { }
        public void ShowError(string? text) { }
        public void PlayUrl(string url) { }
        public void ShowArtwork(string? logoUrl) { }
    }
}
