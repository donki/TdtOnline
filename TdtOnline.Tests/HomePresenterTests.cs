using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>Datos de las pruebas de los presentadores: listas y guia guardadas en disco, sin red.</summary>
internal static class ScreenData
{
    /// <summary>Lista que no se baja nunca (ftp://): se lee la copia guardada.</summary>
    public const string ListA = "ftp://tests.invalid/pantallas-a.json";

    /// <summary>Lista sin copia: falla siempre.</summary>
    public const string Missing = "ftp://tests.invalid/no-esta.json";

    public const string Json = """
        {"categories":[
          {"name":"Generalistas","channels":[
            {"name":"La 1","epg_id":"La1.TV","urls":["https://a/la1.m3u8"]},
            {"name":"Antena 3","epg_id":"A3.TV","urls":["https://a/a3.m3u8"]},
            {"name":"Cuatro","urls":["https://a/cuatro.m3u8"]}
          ]},
          {"name":"Noticias","channels":[
            {"name":"24h","epg_id":"24h.TV","urls":["https://a/24h.m3u8"]}
          ]}
        ]}
        """;

    public static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public static string CachePath(string dir, string url) =>
        Path.Combine(dir, $"lista-{Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..16].ToLowerInvariant()}.txt");

    public static UserPreferences Prefs(params string[] lists) =>
        new(new MemoryPreferenceStore()) { ListUrls = lists.Length == 0 ? [ListA] : lists };

    public static ChannelCatalog Catalog(TempDir dir, UserPreferences prefs, string json = Json)
    {
        File.WriteAllText(CachePath(dir.Path, ListA), json);
        return new ChannelCatalog(dir.Path, prefs);
    }

    /// <summary>Guia guardada y reciente (no se baja): La 1 con un programa en curso, 24h solo con uno que viene.</summary>
    public static EpgService Epg(TempDir dir, string? json = null)
    {
        json ??= JsonSerializer.Serialize(new object[]
        {
            new { name = "La1.TV", events = new object[] { new { t = "Telediario", d = "Noticias", hi = Now - 600, hf = Now + 600 } } },
            new { name = "A3.TV", events = new object[] { new { t = "Sin descripcion", hi = Now - 600, hf = Now + 600 } } },
            new { name = "24h.TV", events = new object[] { new { t = "Luego", hi = Now + 3600, hf = Now + 7200 } } },
        });
        File.WriteAllText(dir.File("epg.json"), json);
        return new EpgService(dir.Path, "ftp://tests.invalid/epg.json");
    }

    public static async Task WaitUntil(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
                throw new TimeoutException("No llego");
            await Task.Delay(10);
        }
    }
}

/// <summary>La pantalla principal sin Android (<see cref="HomePresenter"/>).</summary>
[Collection(nameof(LocCollection))]
public sealed class HomePresenterTests : IDisposable
{
    private readonly string _override = Loc.Override;
    private readonly TempDir _dir = new();
    private readonly FakeHomeView _view = new();
    private readonly UserPreferences _prefs = ScreenData.Prefs();

    public HomePresenterTests() => _prefs.Language = "en";

    public void Dispose()
    {
        Loc.Override = _override;
        _dir.Dispose();
    }

    private HomePresenter Presenter(UserPreferences? prefs = null, string json = ScreenData.Json) =>
        new(_view, ScreenData.Catalog(_dir, prefs ?? _prefs, json), prefs ?? _prefs, ScreenData.Epg(_dir));

    private async Task<HomePresenter> Started()
    {
        var presenter = Presenter();
        await presenter.StartAsync();
        return presenter;
    }

    [Fact]
    public async Task Start_PutsTextsLoadsAndOpensFavoritesWithItsTip()
    {
        var presenter = await Started();

        Assert.Equal("en", Loc.Override);
        Assert.Equal(Loc.Get("AppTitle"), _view.Title);
        Assert.Equal(Loc.Get("SearchHint"), _view.SearchHint);
        Assert.Equal([Loc.Get("Loading"), Loc.Format("ChannelsCount", 4)], _view.Statuses);
        Assert.Equal([Loc.Get("Favorites"), Loc.Get("AllChannels"), "Generalistas", "Noticias"], _view.Categories.Select(c => c.Name));
        Assert.Equal(0, presenter.SelectedCategory);
        Assert.Equal([0], _view.Marked);
        Assert.Empty(_view.Channels);
        Assert.Equal(Loc.Get("FavoriteTip"), _view.Hint);
        Assert.Empty(_view.Messages);
        // La guia ha llegado (de la copia) y las tarjetas se repintan.
        Assert.Equal(1, _view.Refreshes);
    }

    [Fact]
    public async Task Load_ListThatFailsIsToldAndEmptyListSaysSo()
    {
        var prefs = ScreenData.Prefs(ScreenData.Missing);
        prefs.Language = "en";
        var presenter = Presenter(prefs);

        await presenter.LoadAsync(forceRefresh: false);

        Assert.Equal([(Loc.Format("ListsFailed", ChannelLists.ShortUrl(ScreenData.Missing)), true)], _view.Messages);
        Assert.Equal(Loc.Get("LoadFailed"), _view.Statuses[^1]);
    }

    [Fact]
    public async Task Load_AnErrorPaintingLeavesTheFailedText()
    {
        var presenter = Presenter();
        _view.ThrowOnShowCategories = true;

        await presenter.LoadAsync(forceRefresh: true);

        Assert.Equal([Loc.Get("Loading"), Loc.Get("LoadFailed")], _view.Statuses);
    }

    [Fact]
    public async Task ShowCategory_OutOfRangeIsIgnoredAndDuringLayoutWaits()
    {
        var presenter = await Started();

        presenter.ShowCategory(-1);
        presenter.ShowCategory(99);
        Assert.Equal(0, presenter.SelectedCategory);

        _view.IsComputingLayout = true;
        presenter.ShowCategory(2);
        Assert.Equal(0, presenter.SelectedCategory);
        Assert.Single(_view.Posted);

        _view.IsComputingLayout = false;
        _view.Posted[0]();
        Assert.Equal(2, presenter.SelectedCategory);
        Assert.Equal(["La 1", "Antena 3", "Cuatro"], _view.Channels.Select(c => c.Name));
        Assert.Equal(["La 1", "Antena 3", "Cuatro"], presenter.Visible.Select(c => c.Name));
        Assert.Null(_view.Hint);
    }

    [Fact]
    public async Task Search_FiltersAllAndWithoutTextGoesBackToTheCategory()
    {
        var presenter = await Started();
        presenter.ShowCategory(3);

        _view.SearchText = "  la ";
        presenter.ApplySearch();
        Assert.Equal(["La 1"], _view.Channels.Select(c => c.Name));
        Assert.Null(_view.Hint);

        // Con texto, abrir otra categoria la marca pero manda la busqueda.
        presenter.ShowCategory(2);
        Assert.Equal(2, presenter.SelectedCategory);
        Assert.Equal(["La 1"], _view.Channels.Select(c => c.Name));

        _view.SearchText = "zzz";
        presenter.ApplySearch();
        Assert.Empty(_view.Channels);
        Assert.Equal(Loc.Format("NoResults", "zzz"), _view.Hint);

        _view.SearchText = " ";
        presenter.ApplySearch();
        Assert.Equal(3, _view.Channels.Count);
    }

    [Fact]
    public async Task Back_ClearsTheSearchThenLeavesItThenHidesTheApp()
    {
        var presenter = await Started();

        _view.SearchText = "la";
        presenter.Back();
        Assert.Equal((1, 1, 0), (_view.Cleared, _view.Left, _view.Hidden));

        _view.SearchHasFocus = true;
        presenter.Back();
        Assert.Equal((1, 2, 0), (_view.Cleared, _view.Left, _view.Hidden));

        _view.SearchHasFocus = false;
        presenter.Back();
        Assert.Equal((1, 2, 1), (_view.Cleared, _view.Left, _view.Hidden));
    }

    [Fact]
    public async Task ToggleFavorite_TellsItAndKeepsTheCategory()
    {
        var presenter = await Started();
        presenter.ShowCategory(3);
        var channel = _view.Channels[0];

        presenter.ToggleFavorite(channel);

        Assert.Equal((Loc.Format("FavoriteAdded", "24h"), false), _view.Messages[^1]);
        Assert.Equal(3, presenter.SelectedCategory);
        Assert.Equal(["24h"], presenter.DisplayCategories[0].Channels.Select(c => c.Name));
        Assert.True(presenter.Card(channel).IsFavorite);

        presenter.ToggleFavorite(channel);
        Assert.Equal((Loc.Format("FavoriteRemoved", "24h"), false), _view.Messages[^1]);
        Assert.False(presenter.Card(channel).IsFavorite);
    }

    [Fact]
    public async Task Card_ShowsTheProgramOnAirOrNothing()
    {
        var presenter = await Started();
        var all = presenter.DisplayCategories[1].Channels;

        var (_, la1, _) = presenter.Card(all.Single(c => c.Name == "La 1"));
        Assert.Equal(HomeLogic.ProgramText(new EpgProgram("Telediario", "", ScreenData.Now - 600, 0)), la1);
        Assert.EndsWith(" Telediario", la1);
        Assert.Null(presenter.Card(all.Single(c => c.Name == "Cuatro")).Program);
        // Sin programa en curso, el siguiente.
        Assert.EndsWith(" Luego", presenter.Card(all.Single(c => c.Name == "24h")).Program);
    }

    [Fact]
    public async Task Play_RemembersItAndOpensThePlayer()
    {
        var presenter = await Started();
        presenter.ShowCategory(2);

        presenter.Play(_view.Channels[1]);

        Assert.Equal("Antena 3", _prefs.LastChannel);
        Assert.Equal(Loc.Format("LastChannel", "Antena 3"), _view.LastChannel);
        Assert.Equal(["player:Antena 3"], _view.Opened);
        // CANAL+ / CANAL- se moveran por la categoria que se estaba viendo.
        Assert.Equal(["La 1", "Antena 3", "Cuatro"], _view.Playlists.Single().Select(c => c.Name));
    }

    [Fact]
    public async Task PlayLastChannel_OnlyIfThereIsOneAndItIsInTheList()
    {
        var presenter = await Started();

        presenter.PlayLastChannel();
        _prefs.LastChannel = "No existe";
        presenter.PlayLastChannel();
        Assert.Empty(_view.Opened);

        _prefs.LastChannel = "cuatro";
        presenter.PlayLastChannel();
        Assert.Equal(["player:Cuatro"], _view.Opened);
        // Favoritos (vacio) no lo tiene: la lista del reproductor es la de todos los canales.
        Assert.Equal(["La 1", "Antena 3", "Cuatro", "24h"], _view.Playlists.Single().Select(c => c.Name));
    }

    [Fact]
    public async Task Resume_RebuildsAndGivesTheFocusBackToTheChannelJustSeen()
    {
        var presenter = await Started();
        presenter.ShowCategory(2);
        presenter.Play(_view.Channels[2]);
        _view.FocusedCards.Clear();

        await presenter.ResumeAsync();

        Assert.Equal(2, presenter.SelectedCategory);
        Assert.Equal([2], _view.FocusedCards);
        Assert.Equal(Loc.Format("LastChannel", "Cuatro"), _view.LastChannel);
        Assert.Equal(Loc.Format("ChannelsCount", 4), _view.Statuses[^1]);

        // Si el canal ya no esta en la rejilla, no se mueve el foco.
        presenter.ShowCategory(3);
        await presenter.ResumeAsync();
        Assert.Equal([2], _view.FocusedCards);
    }

    [Fact]
    public async Task Resume_LanguageChangedRepaintsTheTexts()
    {
        var presenter = await Started();
        _prefs.Language = "es";

        await presenter.ResumeAsync();

        Assert.Equal("es", Loc.Override);
        Assert.Equal(Loc.Get("SearchHint"), _view.SearchHint);
        Assert.Null(_view.LastChannel);
    }

    [Fact]
    public async Task Resume_BeforeLoadingAndWithoutLastPlayedOnlyPaintsTexts()
    {
        var presenter = Presenter();

        await presenter.ResumeAsync();

        Assert.Equal(Loc.Get("AppTitle"), _view.Title);
        Assert.Empty(_view.Statuses);
        Assert.Empty(_view.Categories);
        Assert.Empty(_view.FocusedCards);
    }

    [Fact]
    public async Task Resume_ListsChangedInSettingsReloads()
    {
        var presenter = await Started();
        _prefs.BumpListsVersion();

        await presenter.ResumeAsync();
        Assert.Equal(Loc.Get("Loading"), _view.Statuses[^2]);
        Assert.Equal(Loc.Format("ChannelsCount", 4), _view.Statuses[^1]);

        var count = _view.Statuses.Count;
        await presenter.ResumeAsync();
        Assert.Equal(count + 1, _view.Statuses.Count); // solo el recuento, sin recargar
    }

    [Fact]
    public async Task CatalogUpdated_ShowsTheChannelsThatWereMissing()
    {
        // Un resolvedor sin comprobar: sale despues, cuando termina la comprobacion (aqui, sin el canal).
        const string withResolver = """{"categories":[{"name":"G","channels":[{"name":"X","resolver":"otro:9"},{"name":"Y","urls":["u"]}]}]}""";
        var presenter = Presenter(json: withResolver);

        await presenter.StartAsync();
        await ScreenData.WaitUntil(() => _view.Statuses.Count >= 3);

        Assert.Equal(Loc.Format("ChannelsCount", 1), _view.Statuses[^1]);
        Assert.Equal([Loc.Get("Favorites"), Loc.Get("AllChannels"), "G"], _view.Categories.Select(c => c.Name));

        presenter.ShowCategory(2);
        presenter.OnCatalogUpdated([new Category("G", [new Channel { Name = "X" }, new Channel { Name = "Y" }])]);
        Assert.Equal(2, presenter.SelectedCategory);
        Assert.Equal(["X", "Y"], _view.Channels.Select(c => c.Name));
        Assert.Equal(Loc.Format("ChannelsCount", 2), _view.Statuses[^1]);
    }

    [Fact]
    public async Task CardKey_TheEdgesOfTheGrid()
    {
        var presenter = await Started();
        presenter.ShowCategory(2); // tres canales

        Assert.Equal(CardKeyAction.Stay, presenter.CardKey(0, 4, KeyCodes.DpadLeft));
        Assert.Equal(CardKeyAction.Stay, presenter.CardKey(2, 4, KeyCodes.DpadRight)); // el ultimo
        Assert.Equal(CardKeyAction.Pass, presenter.CardKey(1, 4, KeyCodes.DpadRight));
        Assert.Equal(CardKeyAction.FocusCategory, presenter.CardKey(1, 4, KeyCodes.DpadUp));
        Assert.Equal(CardKeyAction.Pass, presenter.CardKey(1, 4, KeyCodes.DpadDown));
        Assert.Equal(CardKeyAction.Pass, presenter.CardKey(1, 4, 66));
    }

    [Theory]
    [InlineData(KeyCodes.DpadLeft, DpadKey.Left)]
    [InlineData(KeyCodes.DpadRight, DpadKey.Right)]
    [InlineData(KeyCodes.DpadUp, DpadKey.Up)]
    [InlineData(KeyCodes.DpadDown, DpadKey.Down)]
    [InlineData(23, DpadKey.Other)]
    public void Dpad_MapsTheAndroidKeyCodes(int keyCode, DpadKey expected)
    {
        Assert.Equal(expected, KeyCodes.Dpad(keyCode));
    }

    [Fact]
    public async Task KeyDown_InfoRedAndRefresh()
    {
        var presenter = await Started();

        Assert.True(presenter.KeyDown(KeyCodes.Info, 28));
        Assert.True(presenter.KeyDown(KeyCodes.ProgRed, 28));
        Assert.Equal(["about", "guide"], _view.Opened);

        Assert.False(presenter.KeyDown(KeyCodes.Refresh, 27)); // la tecla no existe antes de Android 9
        Assert.False(presenter.KeyDown(66, 36));

        var before = _view.Statuses.Count;
        Assert.True(presenter.KeyDown(KeyCodes.Menu, 24));
        Assert.True(presenter.KeyDown(KeyCodes.Refresh, 28));
        await ScreenData.WaitUntil(() => _view.Statuses.Count >= before + 4);
        Assert.Equal(Loc.Format("ChannelsCount", 4), _view.Statuses[^1]);
    }
}
