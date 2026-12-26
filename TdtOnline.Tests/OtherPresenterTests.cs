using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>La parrilla, Ajustes y «Acerca de» sin Android.</summary>
[Collection(nameof(LocCollection))]
public sealed class OtherPresenterTests : IDisposable
{
    private readonly string _override = Loc.Override;
    private readonly TempDir _dir = new();
    private readonly UserPreferences _prefs = ScreenData.Prefs();

    public OtherPresenterTests() => _prefs.Language = "en";

    public void Dispose()
    {
        Loc.Override = _override;
        _dir.Dispose();
    }

    // ---------- Parrilla ----------

    [Fact]
    public async Task Guide_OnlyChannelsWithGuideFavoritesFirst()
    {
        var view = new FakeGuideView();
        _prefs.ToggleFavorite("24h");
        var presenter = new GuidePresenter(view, ScreenData.Catalog(_dir, _prefs), _prefs, ScreenData.Epg(_dir));
        Assert.Equal("en", Loc.Override);

        await presenter.StartAsync();

        Assert.Equal(["24h", "La 1", "Antena 3"], presenter.Rows.Select(c => c.Name));
        Assert.Null(view.Empty);
        // Una vez con la lista y otra al llegar la guia.
        Assert.Equal(2, view.Rows.Count);

        presenter.Resume(new DateTime(2026, 11, 27, 21, 5, 0));
        Assert.Equal("21:05", view.Clock);
        Assert.Equal(3, view.Rows.Count);

        presenter.Play(presenter.Rows[1]);
        Assert.Equal("La 1", _prefs.LastChannel);
        Assert.Equal(["La 1"], view.Opened);
        // CANAL+ / CANAL- se moveran por los canales de la parrilla.
        Assert.Equal(["24h", "La 1", "Antena 3"], view.Playlists.Single().Select(c => c.Name));
    }

    [Fact]
    public async Task Guide_EmptySaysWhetherItIsStillLoading()
    {
        var view = new FakeGuideView();
        var presenter = new GuidePresenter(view, ScreenData.Catalog(_dir, _prefs), _prefs, ScreenData.Epg(_dir, "[]"));

        presenter.Resume(DateTime.Now);
        Assert.Empty(view.Rows); // sin categorias aun no se pinta nada

        await presenter.StartAsync();

        Assert.Empty(presenter.Rows);
        Assert.Equal(Loc.Get("GuideEmpty"), view.Empty);
    }

    [Fact]
    public async Task Guide_ChannelsThatArriveLaterAreAdded()
    {
        const string withResolver = """{"categories":[{"name":"G","channels":[{"name":"X","epg_id":"La1.TV","resolver":"otro:9"},{"name":"Y","epg_id":"A3.TV","urls":["u"]}]}]}""";
        var view = new FakeGuideView();
        var presenter = new GuidePresenter(view, ScreenData.Catalog(_dir, _prefs, withResolver), _prefs, ScreenData.Epg(_dir));

        await presenter.StartAsync();
        await ScreenData.WaitUntil(() => view.Rows.Count >= 3);

        Assert.Equal(["Y"], presenter.Rows.Select(c => c.Name));
    }

    [Fact]
    public async Task Guide_ListThatCannotBeReadLeavesItEmpty()
    {
        var store = new MemoryPreferenceStore();
        var prefs = new UserPreferences(store);
        store.Values["list_urls"] = 5; // preferencia estropeada: leer las listas lanza
        var view = new FakeGuideView();
        var presenter = new GuidePresenter(view, new ChannelCatalog(_dir.Path, prefs), prefs, ScreenData.Epg(_dir));

        await presenter.StartAsync();

        Assert.Empty(presenter.Rows);
        Assert.Equal(Loc.Get("GuideEmpty"), view.Empty);
    }

    // ---------- Ajustes ----------

    [Fact]
    public void Ajustes_LaEmisionEnLosBotones_SoloEnLaTeleYDeFabricaDondeSeEsta()
    {
        var view = new FakeSettingsView();
        var catalog = ScreenData.Catalog(_dir, _prefs);
        new SettingsPresenter(view, catalog, _prefs).Show();
        Assert.Null(view.Preview);

        var presenter = new SettingsPresenter(view, catalog, _prefs, isTelevision: true);
        presenter.Show();
        Assert.Equal(PreviewMode.Focused, view.Preview);

        presenter.SetPreview(PreviewMode.All);
        presenter.Show();
        Assert.Equal(PreviewMode.All, view.Preview);
        Assert.Equal(PreviewMode.All, _prefs.Preview);
    }

    [Fact]
    public void Settings_AddRemoveRefreshAndRestore()
    {
        var view = new FakeSettingsView();
        var catalog = ScreenData.Catalog(_dir, _prefs);
        var presenter = new SettingsPresenter(view, catalog, _prefs);
        _prefs.ListUrls = [ChannelCatalog.DefaultListUrl];

        presenter.ShowLists();
        Assert.Equal([(ChannelCatalog.DefaultListUrl, Loc.Get("DefaultListLabel"))], view.Lists);

        presenter.Add("no es una direccion");
        Assert.Equal(Loc.Get("ListInvalid"), view.Messages[^1]);
        presenter.Add(ChannelCatalog.DefaultListUrl);
        Assert.Equal(Loc.Get("ListExists"), view.Messages[^1]);
        Assert.Equal(0, view.Cleared);

        presenter.Add("  https://otra/lista.m3u  ");
        Assert.Equal(Loc.Get("ListAdded"), view.Messages[^1]);
        Assert.Equal(1, view.Cleared);
        Assert.Equal([(ChannelCatalog.DefaultListUrl, Loc.Get("DefaultListLabel")), ("https://otra/lista.m3u", (string?)null)], view.Lists);

        presenter.Remove(ChannelCatalog.DefaultListUrl);
        Assert.Equal(Loc.Get("ListRemoved"), view.Messages[^1]);
        Assert.Equal(["https://otra/lista.m3u"], _prefs.ListUrls);

        var version = _prefs.ListsVersion;
        presenter.Refresh();
        Assert.Equal(Loc.Get("RefreshDone"), view.Messages[^1]);
        Assert.Equal(version + 1, _prefs.ListsVersion);
        Assert.False(File.Exists(ScreenData.CachePath(_dir.Path, ScreenData.ListA)));

        presenter.Restore();
        Assert.Equal(Loc.Get("ListsRestored"), view.Messages[^1]);
        Assert.Equal([ChannelCatalog.DefaultListUrl], _prefs.ListUrls);
        Assert.Single(view.Lists);
    }

    // ---------- Acerca de ----------

    [Fact]
    public void About_VersionMailAndLanguage()
    {
        Assert.Equal("v2026.11.16.0", AboutLogic.VersionText(() => "2026.11.16.0"));
        Assert.Equal("v?", AboutLogic.VersionText(() => null));
        Assert.Equal("v?", AboutLogic.VersionText(() => throw new InvalidOperationException()));
        Assert.Equal("mailto:" + AboutLogic.ContactEmail, AboutLogic.MailTo);

        Loc.Override = "en";
        Assert.False(AboutLogic.UseLanguage(_prefs, "en"));
        Assert.True(AboutLogic.UseLanguage(_prefs, "es"));
        Assert.Equal("es", _prefs.Language);
        Assert.Equal("es", Loc.Language);
    }

    // ---------- Piezas de la pantalla principal ----------

    [Fact]
    public void HomeLogic_IndexOfAndProgramText()
    {
        IReadOnlyList<Channel> channels = [new() { Name = "La 1" }, new() { Name = "Cuatro" }];
        Assert.Equal(1, HomeLogic.IndexOf(channels, "CUATRO"));
        Assert.Equal(-1, HomeLogic.IndexOf(channels, "Otro"));

        Assert.Null(HomeLogic.ProgramText(null));
        var start = new DateTimeOffset(2026, 11, 27, 21, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var program = new EpgProgram("Telediario", "", start, start + 1800);
        Assert.Equal($"{program.StartTime:HH:mm} Telediario", HomeLogic.ProgramText(program));
    }
}
