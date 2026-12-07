using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>
/// La radio (2026.12.01.0): su lista con la de repuesto, los formatos de audio, sus propios
/// favoritos, los textos de «emisoras», atras que vuelve a la tele y el reproductor que sigue sonando.
/// </summary>
[Collection(nameof(LocCollection))]
public sealed class RadioTests : IDisposable
{
    private const string RadioList = "ftp://tests.invalid/radio.json";

    /// <summary>Formato de TDTChannels: una emisora con aac, mp3, «stream», una web y YouTube.</summary>
    private const string TdtChannelsRadio = """
        {"countries":[{"name":"Spain","ambits":[{"name":"Populares","channels":[
          {"name":"Emisora A","logo":"https://l/a.png","epg_id":"A.Radio","options":[
            {"format":"aac","url":"https://s/a.aac"},
            {"format":"mp3","url":"https://s/a.mp3"},
            {"format":"stream","url":"https://s/a-icecast"},
            {"format":"m3u8","url":"https://s/a.m3u8"},
            {"format":"web","url":"https://s/escuchar"},
            {"format":"youtube","url":"https://www.youtube.com/x"}
          ]},
          {"name":"Solo web","options":[{"format":"web","url":"https://s/w"}]}
        ]}]}]}
        """;

    private const string OwnRadio = """
        {"categories":[
          {"name":"Populares","channels":[
            {"name":"La 1","epg_id":"La1.TV","logo":"https://l/r1.png","urls":["https://s/r1.mp3"]},
            {"name":"Emisora B","urls":["https://s/b.aac"]}
          ]}
        ]}
        """;

    private readonly string _override = Loc.Override;
    private readonly TempDir _dir = new();
    private readonly MemoryPreferenceStore _store = new();

    public RadioTests() => Loc.Override = "en";

    public void Dispose()
    {
        Loc.Override = _override;
        _dir.Dispose();
    }

    private ChannelCatalog RadioCatalog(string json = OwnRadio)
    {
        File.WriteAllText(ScreenData.CachePath(_dir.Path, RadioList), json);
        return ChannelCatalog.ForRadio(_dir.Path, RadioList, fallbackUrl: null);
    }

    // ---------- Lista ----------

    [Fact]
    public void TdtChannels_TheRadioTakesTheAudioFormatsAndTheTvDoesNot()
    {
        var radio = ChannelCatalog.Parse(TdtChannelsRadio, MediaKind.Radio);
        var urls = radio.Single().Channels.Single(c => c.Name == "Emisora A").Urls;
        Assert.Equal(["https://s/a.aac", "https://s/a.mp3", "https://s/a-icecast", "https://s/a.m3u8"], urls);

        var tv = ChannelCatalog.Parse(TdtChannelsRadio);
        Assert.Equal(["https://s/a.m3u8"], tv.Single().Channels.Single(c => c.Name == "Emisora A").Urls);

        // La que solo tiene web no entra: no hay nada que reproducir.
        var finished = ChannelCatalog.Finish(radio, null);
        Assert.Equal(["Emisora A"], finished.Single().Channels.Select(c => c.Name));
    }

    [Fact]
    public async Task ForRadio_ReadsItsOwnList()
    {
        var catalog = RadioCatalog();

        var categories = await catalog.LoadAsync();

        Assert.Equal(MediaKind.Radio, catalog.Kind);
        Assert.Equal(["La 1", "Emisora B"], categories.Single().Channels.Select(c => c.Name));
        Assert.Empty(catalog.FailedLists);
    }

    [Fact]
    public async Task ForRadio_WithoutItsListUsesTheFallbackAndDoesNotComplain()
    {
        using var server = new LoopbackServer(TdtChannelsRadio);
        var catalog = ChannelCatalog.ForRadio(_dir.Path, "ftp://tests.invalid/no-esta.json", server.Url);

        var categories = await catalog.LoadAsync();

        Assert.Equal(["Emisora A"], categories.Single().Channels.Select(c => c.Name));
        Assert.Equal(4, categories.Single().Channels.Single().StreamUrls.Count);
        Assert.Empty(catalog.FailedLists);
    }

    [Fact]
    public async Task ForRadio_IfNeitherLoadsItSaysWhichOneFailed()
    {
        var catalog = ChannelCatalog.ForRadio(_dir.Path, "ftp://tests.invalid/no-esta.json", "ftp://tests.invalid/tampoco.json");

        var categories = await catalog.LoadAsync();

        Assert.Empty(categories);
        Assert.Equal(["ftp://tests.invalid/no-esta.json"], catalog.FailedLists);
    }

    [Fact]
    public async Task ForRadio_TheFallbackIsNotUsedWhenTheListArrives()
    {
        using var server = new LoopbackServer(TdtChannelsRadio);
        File.WriteAllText(ScreenData.CachePath(_dir.Path, RadioList), OwnRadio);
        var catalog = ChannelCatalog.ForRadio(_dir.Path, RadioList, server.Url);

        await catalog.LoadAsync();

        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public void ForRadio_DefaultAddresses()
    {
        Assert.EndsWith("/tdt-canales/main/radio.json", ChannelCatalog.RadioListUrl);
        Assert.Equal("https://www.tdtchannels.com/lists/radio.json", ChannelCatalog.RadioFallbackUrl);
        Assert.Equal(MediaKind.Radio, ChannelCatalog.ForRadio(_dir.Path).Kind);
        Assert.Equal(MediaKind.Tv, new ChannelCatalog(_dir.Path, ScreenData.Prefs()).Kind);
    }

    // ---------- Guia ----------

    [Fact]
    public void Epg_TheRadioHasItsOwnSharedGuide()
    {
        var radio = EpgService.Shared(_dir.Path, MediaKind.Radio);
        Assert.Same(radio, EpgService.Shared(_dir.Path, MediaKind.Radio));
        Assert.NotSame(radio, EpgService.Shared(_dir.Path));
        Assert.Equal("https://www.tdtchannels.com/epg/RADIO.json", EpgService.RadioEpgUrl);
    }

    [Fact]
    public async Task Epg_TheRadioGuideIsSavedInItsOwnFile()
    {
        using var server = new LoopbackServer("""[{"name":"A.Radio","events":[{"t":"Magazine","hi":1,"hf":9999999999}]}]""");
        var epg = new EpgService(_dir.Path, server.Url, "epg-radio.json");

        await epg.LoadAsync();

        Assert.True(File.Exists(_dir.File("epg-radio.json")));
        Assert.False(File.Exists(_dir.File("epg.json")));
        Assert.Equal("Magazine", epg.GetCurrentProgram("A.Radio")?.Title);
    }

    // ---------- Preferencias ----------

    [Fact]
    public void Prefs_TheRadioHasItsOwnFavoritesAndLastStation()
    {
        var tv = UserPreferences.For(_store, MediaKind.Tv);
        var radio = UserPreferences.For(_store, MediaKind.Radio);

        tv.ToggleFavorite("La 1");
        radio.ToggleFavorite("Emisora B");
        tv.LastChannel = "La 1";
        radio.LastChannel = "Emisora B";
        tv.Language = "es";

        Assert.Equal(["La 1"], tv.GetFavorites());
        Assert.Equal(["Emisora B"], radio.GetFavorites());
        Assert.False(radio.IsFavorite("La 1"));
        Assert.Equal("La 1", tv.LastChannel);
        Assert.Equal("Emisora B", radio.LastChannel);
        // El idioma (y las listas de Ajustes) son de toda la aplicacion.
        Assert.Equal("es", radio.Language);

        // Las de siempre de la tele no cambian de clave: los favoritos de antes siguen ahi.
        Assert.Equal(["La 1"], new UserPreferences(_store).GetFavorites());

        radio.LastChannel = null;
        Assert.Null(radio.LastChannel);
        Assert.Equal("La 1", tv.LastChannel);
    }

    [Fact]
    public void Prefs_TheRadioTipIsRemembered()
    {
        var prefs = new UserPreferences(_store);
        Assert.False(prefs.RadioTipShown);
        prefs.RadioTipShown = true;
        Assert.True(new UserPreferences(_store, UserPreferences.RadioScope).RadioTipShown);
        prefs.RadioTipShown = false;
        Assert.False(prefs.RadioTipShown);
    }

    // ---------- Textos ----------

    [Fact]
    public void Loc_TheRadioTextWhenThereIsOne()
    {
        Assert.Equal("ChannelsCountRadio", Loc.For("ChannelsCount", MediaKind.Radio));
        Assert.Equal("ChannelsCount", Loc.For("ChannelsCount", MediaKind.Tv));
        Assert.Equal("Favorites", Loc.For("Favorites", MediaKind.Radio)); // sin variante: la comun

        Assert.Equal("911 stations", HomeLogic.ChannelsCountText(
            [new Category("x", Enumerable.Range(0, 911).Select(i => new Channel { Name = $"e{i}" }).ToList())], MediaKind.Radio));
        Assert.Equal(Loc.Format("LastChannelRadio", "SER"), HomeLogic.LastChannelText("SER", MediaKind.Radio));
        Assert.Equal(Loc.Format("NoResultsRadio", "zz"), HomeLogic.Search([], "zz", MediaKind.Radio).EmptyHint);
        Assert.Equal(Loc.Get("FavoriteTipRadio"),
            HomeLogic.ShowCategory([new Category("F", [], IsFavorites: true)], 0, MediaKind.Radio).EmptyHint);
        Assert.Equal(Loc.Get("GuideEmptyRadio"), GuideLogic.EmptyText(true, MediaKind.Radio));
        Assert.Equal(Loc.Get("GuideLoading"), GuideLogic.EmptyText(false, MediaKind.Radio));
        Assert.Equal("Radio guide", GuideLogic.Title(MediaKind.Radio));
        Assert.Equal(Loc.Get("Guide"), GuideLogic.Title(MediaKind.Tv));
    }

    [Fact]
    public void Back_InTheRadioNothingOpenGoesBackToTheTv()
    {
        Assert.Equal(HomeBack.CloseScreen, HomeLogic.Back("", false, MediaKind.Radio));
        Assert.Equal(HomeBack.HideApp, HomeLogic.Back("", false));
        Assert.Equal(HomeBack.ClearSearch, HomeLogic.Back("ser", true, MediaKind.Radio));
        Assert.Equal(HomeBack.LeaveSearch, HomeLogic.Back("", true, MediaKind.Radio));
    }

    // ---------- Pantalla principal ----------

    [Fact]
    public async Task Home_TheRadioScreenSpeaksOfStations()
    {
        var view = new FakeHomeView();
        var prefs = UserPreferences.For(_store, MediaKind.Radio);
        prefs.Language = "en";
        var presenter = new HomePresenter(view, RadioCatalog(), prefs, ScreenData.Epg(_dir));

        await presenter.StartAsync();

        Assert.Equal("Radio", view.Title);
        Assert.Equal(Loc.Get("SearchHintRadio"), view.SearchHint);
        Assert.Equal([Loc.Get("LoadingRadio"), "2 stations"], view.Statuses);
        Assert.Equal(Loc.Get("FavoriteTipRadio"), view.Hint);

        presenter.Play(presenter.DisplayCategories[2].Channels[1]);
        Assert.Equal("Emisora B", prefs.LastChannel);
        Assert.Equal(Loc.Format("LastChannelRadio", "Emisora B"), view.LastChannel);
        Assert.Null(UserPreferences.For(_store, MediaKind.Tv).LastChannel);
    }

    [Fact]
    public void Home_TheRadioButtonOpensTheRadioAndBackFromItCloses()
    {
        var tvView = new FakeHomeView();
        var tv = new HomePresenter(tvView, ScreenData.Catalog(_dir, ScreenData.Prefs()), ScreenData.Prefs(), ScreenData.Epg(_dir));
        tv.SwitchMedia();
        Assert.Equal(["radio"], tvView.Opened);
        tv.Back();
        Assert.Equal(1, tvView.Hidden);
        Assert.Equal(0, tvView.Closed);

        var radioView = new FakeHomeView();
        var radio = new HomePresenter(radioView, RadioCatalog(), UserPreferences.For(_store, MediaKind.Radio), ScreenData.Epg(_dir));
        radio.SwitchMedia();
        radio.Back();
        Assert.Equal(2, radioView.Closed);
        Assert.Equal(0, radioView.Hidden);
        Assert.Empty(radioView.Opened);
    }

    [Fact]
    public async Task Home_TheRadioDoesNotReloadWhenTheTvListsChange()
    {
        var view = new FakeHomeView();
        var prefs = UserPreferences.For(_store, MediaKind.Radio);
        var presenter = new HomePresenter(view, RadioCatalog(), prefs, ScreenData.Epg(_dir));
        await presenter.StartAsync();
        var statuses = view.Statuses.Count;

        prefs.BumpListsVersion();
        await presenter.ResumeAsync();

        // Solo vuelve a poner el recuento; no vuelve a cargar («Cargando emisoras…»).
        Assert.DoesNotContain(Loc.Get("LoadingRadio"), view.Statuses.Skip(statuses));
    }

    // ---------- Reproductor ----------

    [Fact]
    public async Task Player_TheRadioShowsTheLogoKeepsPlayingAndExplainsItOnce()
    {
        var prefs = UserPreferences.For(_store, MediaKind.Radio);
        var view = new FakePlayerView();
        var presenter = new PlayerPresenter(view, prefs, ScreenData.Epg(_dir), "Emisora B", ["https://s/b.aac"], null, null,
            kind: MediaKind.Radio, logoUrl: "https://l/b.png");

        await presenter.CreateAsync();
        await presenter.StartAsync();

        Assert.True(presenter.PlaysInBackground);
        Assert.Equal(["https://l/b.png"], view.Artwork);
        Assert.Equal([Loc.Get("RadioBackground")], view.Messages);
        Assert.Equal(["https://s/b.aac"], view.Played);
        Assert.Equal("Emisora B", prefs.LastChannel);

        // La segunda vez ya no se explica.
        var again = new FakePlayerView();
        await new PlayerPresenter(again, prefs, ScreenData.Epg(_dir), "Emisora B", [], null, null, kind: MediaKind.Radio).CreateAsync();
        Assert.Empty(again.Messages);
        Assert.Equal([null], again.Artwork);
    }

    [Fact]
    public async Task Player_TheRadioThatCannotBePlayedSaysStation()
    {
        var view = new FakePlayerView();
        var presenter = new PlayerPresenter(view, UserPreferences.For(_store, MediaKind.Radio), ScreenData.Epg(_dir),
            "Muda", [], null, null, kind: MediaKind.Radio);

        await presenter.StartAsync();

        Assert.Equal([Loc.Get("PlayFailedRadio")], view.Errors);
    }

    [Fact]
    public async Task Player_TheTvNeitherShowsALogoNorKeepsPlaying()
    {
        var view = new FakePlayerView();
        var presenter = new PlayerPresenter(view, ScreenData.Prefs(), ScreenData.Epg(_dir), "La 1", ["u"], null, null);

        await presenter.CreateAsync();

        Assert.False(presenter.PlaysInBackground);
        Assert.Empty(view.Artwork);
        Assert.Empty(view.Messages);
    }

    // ---------- Parrilla ----------

    [Fact]
    public async Task Guide_TheRadioGuideHasItsTitleAndTheFocusedProgramIsDescribed()
    {
        var view = new FakeGuideView();
        var prefs = UserPreferences.For(_store, MediaKind.Radio);
        prefs.Language = "en";
        var presenter = new GuidePresenter(view, RadioCatalog(), prefs, ScreenData.Epg(_dir));

        await presenter.StartAsync();

        Assert.Equal("Radio guide", view.Title);
        Assert.Equal(["La 1"], presenter.Rows.Select(c => c.Name));

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var program = new EpgProgram("Magazine", "De todo un poco ", now - 60, now + 60);
        presenter.Focus(presenter.Rows[0], program, now);
        Assert.Equal($"La 1 · {Loc.Get("NowLabel")} · {program.TimeRange} · Magazine\nDe todo un poco", view.Detail);

        presenter.ClearFocus();
        Assert.Null(view.Detail);

        presenter.Play(presenter.Rows[0]);
        Assert.Equal("La 1", prefs.LastChannel);
    }

    // ---------- Guia de varios dias ----------

    [Fact]
    public void ProgramCell_AnotherDayCarriesTheDay()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var tomorrow = DateTimeOffset.Now.Date.AddDays(1).AddHours(21);
        var start = new DateTimeOffset(tomorrow).ToUnixTimeSeconds();
        var p = new EpgProgram("Cine", "", start, start + 7200);

        var (time, current, _) = GuideLogic.ProgramCell(p, now);

        Assert.False(current);
        var expected = tomorrow.ToString("ddd d", System.Globalization.CultureInfo.GetCultureInfo("en-GB")) + " · " + p.TimeRange;
        Assert.Equal(expected, time);

        Loc.Override = "es";
        Assert.StartsWith(tomorrow.ToString("ddd d", System.Globalization.CultureInfo.GetCultureInfo("es-ES")), GuideLogic.ProgramCell(p, now).Time);
    }

    [Fact]
    public void ProgramCell_TodayHasNoDay()
    {
        var today = DateTimeOffset.Now.Date.AddHours(12);
        var start = new DateTimeOffset(today).ToUnixTimeSeconds();
        var p = new EpgProgram("Noticias", "", start + 3600, start + 7200);

        Assert.Equal(string.Empty, GuideLogic.DayPrefix(p, start));
        Assert.Equal(p.TimeRange, GuideLogic.ProgramCell(p, start).Time);
    }

    [Fact]
    public void DetailText_WithoutDescriptionIsOneLine()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var p = new EpgProgram("Noticias", "  ", now - 10, now + 10);

        Assert.DoesNotContain('\n', GuideLogic.DetailText("24h", p, now));
        Assert.StartsWith("24h · ", GuideLogic.DetailText("24h", p, now));
    }

    [Fact]
    public void Guide_ShowsTheWholeGuideNotOnlyNowAndNext()
    {
        Assert.True(GuideLogic.ProgramsPerChannel >= 100);
    }

    [Fact]
    public void FontScaled_OnlyFixedSizesAndOnlyAbove100()
    {
        Assert.Equal(133, GuideLogic.FontScaled(92, 1.45f));
        Assert.Equal(92, GuideLogic.FontScaled(92, 1f));
        Assert.Equal(92, GuideLogic.FontScaled(92, 0.85f));
        Assert.Equal(-1, GuideLogic.FontScaled(-1, 1.45f)); // match_parent
        Assert.Equal(0, GuideLogic.FontScaled(0, 1.45f));
    }

    // ---------- Lo que se le pasa al reproductor ----------

    [Fact]
    public void PlayerRequest_AStationGoesAndComesBack()
    {
        var channel = new Channel { Name = "Emisora B", StreamUrls = ["https://s/b.aac", "https://s/b.mp3"], EpgId = "B.Radio", LogoUrl = "https://l/b.png" };
        var request = PlayerRequest.For(channel, MediaKind.Radio);

        var extras = request.Texts().ToDictionary(t => t.Key, t => t.Value);
        Assert.Equal(["name", "epg_id", "kind", "logo"], extras.Keys);

        var back = PlayerRequest.Read(key => extras.GetValueOrDefault(key), key => key == PlayerRequest.ExtraUrls ? request.Urls : null);
        Assert.Equal(request.Name, back.Name);
        Assert.Equal(request.Urls, back.Urls);
        Assert.Equal(("B.Radio", MediaKind.Radio, "https://l/b.png", (string?)null), (back.EpgId, back.Kind, back.LogoUrl, back.Resolver));
    }

    [Fact]
    public void PlayerRequest_AChannelWithResolverAndWithoutGuideOrLogo()
    {
        var request = PlayerRequest.For(new Channel { Name = "DMAX", EpgId = " ", LogoUrl = "", Resolver = "sonic:es:1" }, MediaKind.Tv);

        Assert.Equal([("name", "DMAX"), ("resolver", "sonic:es:1")], request.Texts());
        Assert.Empty(request.Urls);

        var empty = PlayerRequest.Read(_ => null, _ => null);
        Assert.Equal((string.Empty, 0, MediaKind.Tv), (empty.Name, empty.Urls.Length, empty.Kind));
    }

    [Fact]
    public async Task PlayerPresenter_ForTheRequestUsesThePrefsOfItsKind()
    {
        var view = new FakePlayerView();
        var request = new PlayerRequest("Emisora B", ["https://s/b.aac"], null, null, MediaKind.Radio, null);
        var presenter = PlayerPresenter.For(view, _store, _dir.Path, request);

        await presenter.CreateAsync();

        Assert.True(presenter.PlaysInBackground);
        Assert.Equal("Emisora B", UserPreferences.For(_store, MediaKind.Radio).LastChannel);
        Assert.Null(new UserPreferences(_store).LastChannel);
    }

    [Fact]
    public void Catalog_ForEachKind()
    {
        Assert.Equal(MediaKind.Radio, ChannelCatalog.For(MediaKind.Radio, _dir.Path, ScreenData.Prefs()).Kind);
        Assert.Equal(MediaKind.Tv, ChannelCatalog.For(MediaKind.Tv, _dir.Path, ScreenData.Prefs()).Kind);
        Assert.Equal(string.Empty, UserPreferences.ScopeFor(MediaKind.Tv));
        Assert.Equal(UserPreferences.RadioScope, UserPreferences.ScopeFor(MediaKind.Radio));
    }

    // ---------- Logotipos decodificados en memoria ----------

    [Theory]
    [InlineData(64, 64, 1)]
    [InlineData(512, 300, 1)]
    [InlineData(513, 100, 2)]
    [InlineData(300, 1024, 2)]
    [InlineData(1100, 1100, 4)]
    [InlineData(6000, 6000, 16)] // el de 144 MB que cerraba la app: queda en 375 x 375
    [InlineData(0, 0, 1)]
    public void LogoStore_SampleSize_NingunLadoPasaDelMaximo(int width, int height, int expected)
    {
        var sample = LogoStore.SampleSize(width, height);

        Assert.Equal(expected, sample);
        Assert.True(Math.Max(width, height) / sample <= LogoStore.MaxSide);
        Assert.Equal(0, sample & (sample - 1)); // potencia de dos, como pide Android
    }

    [Fact]
    public async Task LogoStore_DecodesOnceAndKeepsItInMemory()
    {
        using var server = new LoopbackServer("PNG");
        var store = new LogoStore(_dir.Path);
        var decodes = 0;
        Task<string?> Decode(byte[] bytes)
        {
            decodes++;
            return Task.FromResult<string?>(System.Text.Encoding.UTF8.GetString(bytes));
        }

        Assert.False(store.TryGetDecoded<string>(server.Url, out _));
        Assert.Equal("PNG", await store.GetDecodedAsync(server.Url, Decode));
        Assert.Equal("PNG", await store.GetDecodedAsync(server.Url, Decode));
        Assert.True(store.TryGetDecoded<string>(server.Url, out var cached));
        Assert.Equal("PNG", cached);
        Assert.Equal(1, decodes);
        Assert.Equal(1, server.Requests);
    }

    [Fact]
    public async Task LogoStore_NoAddressNotDecodableOrNotDownloadedIsNull()
    {
        using var server = new LoopbackServer("x");
        var store = new LogoStore(_dir.Path);

        Assert.Null(await store.GetDecodedAsync<string>(null, _ => Task.FromResult<string?>("no")));
        Assert.Null(await store.GetDecodedAsync<string>(server.Url, _ => Task.FromResult<string?>(null)));
        Assert.False(store.TryGetDecoded<string>(server.Url, out _));
        Assert.Null(await store.GetDecodedAsync<string>("ftp://tests.invalid/logo.png", _ => Task.FromResult<string?>("no")));
    }
}
