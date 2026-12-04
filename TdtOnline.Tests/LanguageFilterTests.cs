using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>El filtro de idioma: la lista con idiomas, la logica y la pantalla principal.</summary>
[Collection(nameof(LocCollection))]
public sealed class LanguageFilterTests : IDisposable
{
    private const string Json = """
        {"languages":{"spa":{"es":"Español","en":"Spanish"},"cat":{"es":"Catalán","en":"Catalan"},"eng":{"es":"Inglés","en":"English"}},
         "categories":[
          {"name":"Generalistas","channels":[
            {"name":"La 1","urls":["https://a/la1.m3u8"],"languages":["spa"]},
            {"name":"TV3","urls":["https://a/tv3.m3u8"],"languages":["cat"]},
            {"name":"Sin idioma","urls":["https://a/x.m3u8"]}
          ]},
          {"name":"Mundo · Noticias","channels":[
            {"name":"World News","urls":["https://a/wn.m3u8"],"languages":["eng"]},
            {"name":"Bilingue","urls":["https://a/bi.m3u8"],"languages":["eng","spa"]}
          ]}
        ]}
        """;

    private readonly string _override = Loc.Override;
    private readonly TempDir _dir = new();
    private readonly FakeHomeView _view = new();
    private readonly UserPreferences _prefs = ScreenData.Prefs();

    public LanguageFilterTests() => _prefs.Language = "es";

    public void Dispose()
    {
        Loc.Override = _override;
        _dir.Dispose();
    }

    private async Task<(HomePresenter Presenter, ChannelCatalog Catalog)> Started()
    {
        var catalog = ScreenData.Catalog(_dir, _prefs, Json);
        var presenter = new HomePresenter(_view, catalog, _prefs, ScreenData.Epg(_dir));
        await presenter.StartAsync();
        return (presenter, catalog);
    }

    [Fact]
    public async Task La_lista_trae_los_idiomas_de_cada_canal_y_sus_nombres()
    {
        var (_, catalog) = await Started();
        var channels = (await catalog.LoadAsync()).SelectMany(c => c.Channels).ToList();
        Assert.Equal(["spa"], channels.Single(c => c.Name == "La 1").Languages);
        Assert.Equal(["eng", "spa"], channels.Single(c => c.Name == "Bilingue").Languages);
        Assert.Empty(channels.Single(c => c.Name == "Sin idioma").Languages);
        Assert.Equal(new LanguageName("Catalán", "Catalan"), catalog.LanguageNames["cat"]);
        Assert.Equal(new LanguageName("Catalán", "Catalan"), catalog.LanguageNames["CAT"]);   // sin distinguir mayusculas
    }

    [Fact]
    public void M3U_lee_tvg_language_y_una_lista_que_no_lo_dice_coge_el_de_otra()
    {
        var m3u = "#EXTM3U\n#EXTINF:-1 tvg-language=\"Spanish;Catalan\" group-title=\"G\",Canal\nhttps://a/c.m3u8\n";
        var parsed = ChannelCatalog.Parse(m3u);
        Assert.Equal(["Spanish", "Catalan"], parsed[0].Channels[0].Languages);

        var first = ChannelCatalog.Parse("""{"categories":[{"name":"G","channels":[{"name":"Canal","urls":["https://a/1.m3u8"]}]}]}""");
        ChannelCatalog.Merge(first, parsed);
        Assert.Equal(["Spanish", "Catalan"], first[0].Channels[0].Languages);
    }

    [Fact]
    public void Apply_deja_solo_ese_idioma_quita_categorias_vacias_y_sin_idioma_no_filtra()
    {
        var raw = ChannelCatalog.Finish(ChannelCatalog.Parse(Json), null);
        Assert.Same(raw, LanguageFilter.Apply(raw, null));
        Assert.Same(raw, LanguageFilter.Apply(raw, ""));
        Assert.Same(raw, LanguageFilter.Apply(raw, "jpn"));   // nadie lo habla: como si no filtrara
        Assert.False(LanguageFilter.IsActive(raw, "jpn"));

        var spanish = LanguageFilter.Apply(raw, "spa");
        Assert.Equal(["Generalistas", "Mundo · Noticias"], spanish.Select(c => c.Name));
        Assert.Equal(["La 1", "Bilingue"], spanish.SelectMany(c => c.Channels).Select(c => c.Name));

        var catalan = LanguageFilter.Apply(raw, "CAT");
        Assert.Equal(["Generalistas"], catalan.Select(c => c.Name));
    }

    [Fact]
    public void Options_todos_primero_y_luego_por_numero_de_canales_con_nombre_en_el_idioma_de_la_app()
    {
        var raw = ChannelCatalog.Finish(ChannelCatalog.Parse(Json), null);
        var names = new Dictionary<string, LanguageName>(StringComparer.OrdinalIgnoreCase)
        {
            ["spa"] = new("Español", "Spanish"),
            ["eng"] = new("Inglés", "English"),
        };

        Loc.Override = "es";
        var options = LanguageFilter.Options(raw, names);
        Assert.Equal(["Todos los idiomas (5)", "Español (2)", "Inglés (2)", "cat (1)"], options.Select(LanguageFilter.Line));
        Assert.Null(options[0].Code);
        Assert.Equal(2, LanguageFilter.IndexOf(options, "ENG"));
        Assert.Equal(0, LanguageFilter.IndexOf(options, null));
        Assert.Equal(0, LanguageFilter.IndexOf(options, "jpn"));

        Loc.Override = "en";
        Assert.Equal("English", LanguageFilter.Name("eng", names));
        Assert.Equal("All languages", LanguageFilter.Options(raw, names)[0].Label);
    }

    [Fact]
    public async Task El_filtro_cambia_lo_que_se_ve_el_recuento_y_la_busqueda_y_se_guarda()
    {
        var (presenter, _) = await Started();
        Assert.Equal(Loc.Format("ChannelsCount", 5), _view.Statuses[^1]);
        Assert.False(_view.FilterMarks[^1]);

        presenter.OpenFilter();
        var (kind, languages, selected) = _view.Filter!.Value;
        Assert.Equal(MediaKind.Tv, kind);
        Assert.Equal(0, selected);
        Assert.Equal([null, "spa", "eng", "cat"], languages.Select(l => l.Code));   // a igualdad, por nombre (Español antes que Inglés)

        presenter.ChooseFilter(MediaKind.Tv, "cat");
        Assert.Equal("cat", _prefs.ChannelLanguage);
        Assert.True(_view.FilterMarks[^1]);
        Assert.Equal($"{Loc.Format("ChannelsCount", 1)} · Catalán", _view.Statuses[^1]);
        Assert.Equal([Loc.Get("Favorites"), Loc.Get("AllChannels"), "Generalistas"], _view.Categories.Select(c => c.Name));

        presenter.OpenFilter();
        Assert.Equal(3, _view.Filter!.Value.Selected);

        // La busqueda tambien va dentro del idioma elegido.
        _view.SearchText = "La 1";
        presenter.ApplySearch();
        Assert.Empty(_view.Channels);

        presenter.ChooseFilter(MediaKind.Tv, null);
        Assert.Equal(string.Empty, _prefs.ChannelLanguage);
        presenter.ApplySearch();
        Assert.Equal(["La 1"], _view.Channels.Select(c => c.Name));
        Assert.False(_view.FilterMarks[^1]);
    }

    [Fact]
    public async Task Elegir_la_radio_en_el_filtro_abre_la_radio_con_el_idioma()
    {
        var (presenter, _) = await Started();
        presenter.ChooseFilter(MediaKind.Radio, "spa");
        Assert.Equal("spa", _prefs.ChannelLanguage);
        Assert.Contains("radio", _view.Opened);
    }

    [Fact]
    public async Task Al_volver_se_aplica_el_idioma_elegido_en_la_otra_pantalla()
    {
        var (presenter, _) = await Started();
        _prefs.ChannelLanguage = "eng";   // elegido en la radio
        await presenter.ResumeAsync();
        Assert.Equal($"{Loc.Format("ChannelsCount", 2)} · Inglés", _view.Statuses[^1]);
        Assert.Equal([Loc.Get("Favorites"), Loc.Get("AllChannels"), "Mundo · Noticias"], _view.Categories.Select(c => c.Name));
    }
}
