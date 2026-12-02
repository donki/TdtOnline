using System.Text.Json;
using TdtOnline.Models;
using TdtOnline.Services;
using TdtOnline.Tests.Fakes;

namespace TdtOnline.Tests;

/// <summary>
/// Lo que sale a la red, contra el servidor local de las pruebas (127.0.0.1): logotipos, guia y el
/// servicio de DMAX. Va en una coleccion sin paralelo porque cambia la direccion de
/// <see cref="SonicLive"/>, que es estatica.
/// </summary>
[Collection(nameof(NetworkCollection))]
public sealed class NetworkTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly string _baseUrl = SonicLive.BaseUrl;

    public void Dispose()
    {
        SonicLive.BaseUrl = _baseUrl;
        _dir.Dispose();
    }

    // ---------- Logotipos ----------

    [Fact]
    public async Task Logo_DownloadsOnceAndThenReadsTheCopy()
    {
        using var server = new LoopbackServer("PNG");
        var store = new LogoStore(Path.Combine(_dir.Path, "cache"));

        Assert.Equal("PNG"u8.ToArray(), await store.GetBytesAsync(server.Url));
        Assert.Equal("PNG"u8.ToArray(), await new LogoStore(Path.Combine(_dir.Path, "cache")).GetBytesAsync(server.Url));

        Assert.Equal(1, server.Requests);
        Assert.True(File.Exists(store.PathFor(server.Url)));
        Assert.Equal(Path.Combine(_dir.Path, "cache", "logos"), store.Directory);
        Assert.Equal(24, Path.GetFileName(store.PathFor(server.Url)).Length);
        Assert.NotEqual(store.PathFor("a"), store.PathFor("b"));
    }

    [Fact]
    public async Task Logo_ThatDoesNotDownloadThrowsAndSavesNothing()
    {
        using var server = new LoopbackServer("no", 404);
        var store = new LogoStore(_dir.Path);

        await Assert.ThrowsAsync<HttpRequestException>(() => store.GetBytesAsync(server.Url));
        Assert.False(File.Exists(store.PathFor(server.Url)));
    }

    // ---------- Guia ----------

    private static string Guide(string title) => JsonSerializer.Serialize(new object[]
    {
        new { name = "La1.TV", events = new object[] { new { t = title, hi = ScreenData.Now - 60, hf = ScreenData.Now + 60 } } },
    });

    [Fact]
    public async Task Epg_DownloadsSavesAndThenUsesTheCopy()
    {
        using var server = new LoopbackServer(Guide("Bajado"));
        var cache = Path.Combine(_dir.Path, "nueva");
        var epg = new EpgService(cache, server.Url);
        var loaded = 0;
        epg.EpgLoaded += () => loaded++;

        await epg.LoadAsync();
        Assert.Equal("Bajado", epg.GetCurrentProgram("la1.tv")?.Title);
        Assert.True(File.Exists(Path.Combine(cache, "epg.json")));

        // En memoria y reciente: no se baja, pero se avisa igual.
        await epg.LoadAsync();
        Assert.Equal(1, server.Requests);
        Assert.Equal(2, loaded);

        // Otra guia del mismo proceso lee la copia guardada.
        await new EpgService(cache, server.Url).LoadAsync();
        Assert.Equal(1, server.Requests);

        await epg.LoadAsync(forceRefresh: true);
        Assert.Equal(2, server.Requests);
    }

    [Fact]
    public async Task Epg_WithoutNetworkUsesAnOldCopyOrStaysUnloaded()
    {
        using var server = new LoopbackServer("caido", 500);
        var path = _dir.File("epg.json");
        File.WriteAllText(path, Guide("Viejo"));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-1));

        var epg = new EpgService(_dir.Path, server.Url);
        await epg.LoadAsync();
        Assert.Equal(1, server.Requests);
        Assert.Equal("Viejo", epg.GetCurrentProgram("La1.TV")?.Title);
        Assert.Null(epg.LastSource);

        // Sin copia: no lanza (las pantallas la piden sin esperar) y la guia sigue sin cargar.
        using var empty = new TempDir();
        var none = new EpgService(empty.Path, server.Url);
        await none.LoadAsync();
        Assert.False(none.IsLoaded);
    }

    // ---------- Guia: fuentes de repuesto ----------

    [Fact]
    public void Epg_TheCopyOnGitHubPagesGoesFirst()
    {
        Assert.Equal(["https://donki.github.io/tdt-canales/epg/TV.json", EpgService.EpgUrl], EpgService.SourcesFor(MediaKind.Tv));
        Assert.Equal(["https://donki.github.io/tdt-canales/epg/RADIO.json", EpgService.RadioEpgUrl], EpgService.SourcesFor(MediaKind.Radio));
        Assert.True(EpgService.ConnectTimeout <= TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(500, "caido")]
    [InlineData(404, "no esta")]
    [InlineData(200, "esto no es json")]
    [InlineData(200, "[]")]
    [InlineData(200, "{\"name\":\"no es una lista\"}")]
    [InlineData(200, "")]
    public async Task Epg_IfTheFirstSourceFailsOrBringsNoGuideTheSecondIsUsed(int status, string body)
    {
        using var first = new LoopbackServer(body, status);
        using var second = new LoopbackServer(Guide("Repuesto"));
        var epg = new EpgService(_dir.Path, [first.Url, second.Url]);
        var loaded = 0;
        epg.EpgLoaded += () => loaded++;

        await epg.LoadAsync();

        Assert.Equal(1, first.Requests);
        Assert.Equal(1, second.Requests);
        Assert.Equal("Repuesto", epg.GetCurrentProgram("La1.TV")?.Title);
        Assert.Equal(second.Url, epg.LastSource);
        Assert.Equal(1, loaded);
        // Lo que se guarda es la guia buena, no la respuesta fallida.
        Assert.Contains("Repuesto", File.ReadAllText(_dir.File("epg.json")));
    }

    [Fact]
    public async Task Epg_TheSecondSourceIsNotAskedWhenTheFirstAnswers()
    {
        using var first = new LoopbackServer(Guide("Copia"));
        using var second = new LoopbackServer(Guide("Original"));
        var epg = new EpgService(_dir.Path, [first.Url, second.Url]);

        await epg.LoadAsync();

        Assert.Equal("Copia", epg.GetCurrentProgram("La1.TV")?.Title);
        Assert.Equal(first.Url, epg.LastSource);
        Assert.Equal(0, second.Requests);
    }

    [Fact]
    public async Task Epg_ASourceThatDoesNotAnswerIsAbandonedAfterTheConnectTimeout()
    {
        // Acepta la conexion (cola del sistema) pero no contesta nunca: como tdtchannels.com en
        // España durante el futbol, que deja colgada la conexion.
        var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        try
        {
            var silentUrl = $"http://127.0.0.1:{((System.Net.IPEndPoint)silent.LocalEndpoint).Port}/epg/TV.json";
            using var second = new LoopbackServer(Guide("A tiempo"));
            var epg = new EpgService(_dir.Path, [silentUrl, second.Url], connectTimeout: TimeSpan.FromMilliseconds(300));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            await epg.LoadAsync();

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Tardo {watch.Elapsed}");
            Assert.Equal("A tiempo", epg.GetCurrentProgram("La1.TV")?.Title);
            Assert.Equal(second.Url, epg.LastSource);
        }
        finally
        {
            silent.Stop();
        }
    }

    [Fact]
    public async Task Epg_IfNoSourceAnswersTheOldCopyIsUsed()
    {
        using var first = new LoopbackServer("caido", 503);
        using var second = new LoopbackServer("[]");
        var path = _dir.File("epg.json");
        File.WriteAllText(path, Guide("Guardada"));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
        var epg = new EpgService(_dir.Path, [first.Url, second.Url]);

        await epg.LoadAsync();

        Assert.Equal(1, first.Requests);
        Assert.Equal(1, second.Requests);
        Assert.Equal("Guardada", epg.GetCurrentProgram("La1.TV")?.Title);
        Assert.Null(epg.LastSource);
        // La copia vieja no se pisa con una respuesta vacia.
        Assert.Contains("Guardada", File.ReadAllText(path));
    }

    [Fact]
    public async Task Epg_AForcedRefreshThatFailsKeepsTheGuideInMemory()
    {
        using var down = new LoopbackServer("caido", 500);
        var epg = new EpgService(Path.Combine(_dir.Path, "sin-copia"), [down.Url]);
        epg.ParseEpg(Guide("En memoria"));

        await epg.LoadAsync(forceRefresh: true);

        Assert.Equal(1, down.Requests);
        Assert.Equal("En memoria", epg.GetCurrentProgram("La1.TV")?.Title);
    }

    [Fact]
    public async Task Epg_CancellingStopsTheLoad()
    {
        using var server = new LoopbackServer(Guide("Bajado"));
        var epg = new EpgService(_dir.Path, [server.Url]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => epg.LoadAsync(cancellationToken: cts.Token));
        Assert.False(epg.IsLoaded);
    }

    [Fact]
    public async Task Epg_EmptyAnswerLeavesItUnloaded()
    {
        using var server = new LoopbackServer(string.Empty);
        var epg = new EpgService(_dir.Path, server.Url);

        await epg.LoadAsync();

        Assert.False(epg.IsLoaded);
    }

    [Fact]
    public async Task Epg_CopyThatCannotBeReadGoesToTheNetwork()
    {
        using var server = new LoopbackServer(Guide("Bajado"));
        var path = _dir.File("epg.json");
        File.WriteAllText(path, Guide("Copia"));

        // Otro la tiene abierta en exclusiva: ni se lee ni se puede guardar la nueva, pero la bajada se usa.
        var epg = new EpgService(_dir.Path, server.Url);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await epg.LoadAsync();

        Assert.Equal(1, server.Requests);
        Assert.Equal("Bajado", epg.GetCurrentProgram("La1.TV")?.Title);
        Assert.Contains("Copia", File.ReadAllText(path));
    }

    // ---------- DMAX (Sonic) ----------

    private const string Hls = "/live/master.m3u8";

    private static string Token(string token) => JsonSerializer.Serialize(new { data = new { attributes = new { token } } });

    private static string Playback(params string[] urls) =>
        JsonSerializer.Serialize(new { data = new { attributes = new { streaming = urls.Select(u => new { type = u.EndsWith(".mpd") ? "dash" : "hls", url = u }) } } });

    /// <summary>El servicio de mentira: token, emision y lista maestra con su variante.</summary>
    private LoopbackServer Sonic(Func<string, (int, string)?>? overrides = null)
    {
        LoopbackServer? server = null;
        server = new LoopbackServer(path =>
        {
            if (overrides?.Invoke(path) is { } custom)
                return custom;
            if (path.StartsWith("/token?"))
                return (200, Token("T1"));
            if (path.StartsWith("/playback/channelPlaybackInfo/"))
                return (200, Playback(server!.Root + Hls, server.Root + "/live/x.mpd"));
            if (path == Hls)
                return (200, "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1\n720p.m3u8\n");
            if (path == "/live/720p.m3u8")
                return (200, "#EXTM3U\n");
            return (404, "no");
        });
        SonicLive.BaseUrl = server.Root;
        return server;
    }

    private static string Realm() => "r" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Sonic_ResolvesWithAnAnonymousTokenAndKeepsIt()
    {
        using var server = Sonic();
        var realm = Realm();

        var urls = await SonicLive.ResolveAsync($"sonic:{realm}:7");
        await SonicLive.ResolveAsync($"sonic:{realm}:7");

        Assert.Equal([server.Root + Hls, server.Root + "/live/x.mpd"], urls);
        Assert.Single(server.Paths, p => p.StartsWith("/token?"));
        Assert.StartsWith($"/token?realm={realm}&deviceId=", server.Paths[0]);
        Assert.Equal("/playback/channelPlaybackInfo/7?usePreAuth=true", server.Paths[1]);
        Assert.Equal("Bearer T1", server.Authorizations[1]);
    }

    [Fact]
    public async Task Sonic_RejectedTokenIsAskedAgainOnce()
    {
        var playbacks = 0;
        using var server = Sonic(path => path.StartsWith("/playback/") && ++playbacks == 1 ? (401, "{}") : null);

        var urls = await SonicLive.ResolveAsync($"sonic:{Realm()}:1");

        Assert.Equal(2, urls.Length);
        Assert.Equal(2, server.Paths.Count(p => p.StartsWith("/token?")));
    }

    [Fact]
    public async Task Sonic_ServiceThatFailsGivesNothing()
    {
        using var server = Sonic(path => path.StartsWith("/token?") ? (200, "no es json") : null);

        Assert.Empty(await SonicLive.ResolveAsync($"sonic:{Realm()}:1"));
        Assert.False(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));
    }

    [Fact]
    public async Task Sonic_ProbeIsLiveOnlyIfTheFirstVariantAnswers()
    {
        using (Sonic())
            Assert.True(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));

        // Directo apagado en la web: la maestra contesta, la variante da 404.
        using (Sonic(path => path == "/live/720p.m3u8" ? (404, "no") : null))
            Assert.False(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));

        // Maestra sin variantes.
        using (Sonic(path => path == Hls ? (200, "#EXTM3U\n") : null))
            Assert.False(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));

        // Solo DASH: no hay maestra HLS que mirar.
        LoopbackServer? dashOnly = null;
        using (dashOnly = Sonic(path => path.StartsWith("/playback/") ? (200, Playback(dashOnly!.Root + "/live/x.mpd")) : null))
            Assert.False(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));

        // La maestra no baja.
        using (Sonic(path => path == Hls ? (500, "no") : null))
            Assert.False(await SonicLive.ProbeAsync($"sonic:{Realm()}:1"));
    }

    [Fact]
    public async Task Catalog_SonicChannelThatIsLiveEntersAfterTheCheck()
    {
        using var server = Sonic();
        var realm = Realm();
        const string list = "ftp://tests.invalid/sonic.json";
        File.WriteAllText(ScreenData.CachePath(_dir.Path, list), $$"""
            {"categories":[{"name":"G","channels":[
              {"name":"Uno","urls":["https://u/1.m3u8"]},
              {"name":"DMAX","resolver":"sonic:{{realm}}:1"}
            ]}]}
            """);
        var catalog = new ChannelCatalog(_dir.Path, new UserPreferences(new MemoryPreferenceStore()) { ListUrls = [list] });
        var updated = new TaskCompletionSource<IReadOnlyList<Category>>(TaskCreationOptions.RunContinuationsAsynchronously);
        catalog.Updated += l => updated.TrySetResult(l);

        var first = await catalog.LoadAsync();
        var after = await updated.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["Uno"], first.Single().Channels.Select(c => c.Name));
        Assert.Equal(["Uno", "DMAX"], after.Single().Channels.Select(c => c.Name));
        Assert.Equal([$"sonic:{realm}:1"], JsonSerializer.Deserialize<string[]>(File.ReadAllText(_dir.File("resolvers-ok.json")))!);
    }

    [Fact]
    public async Task Catalog_CheckThatCannotBeSavedStillNotifies()
    {
        using var server = Sonic();
        const string list = "ftp://tests.invalid/sonic3.json";
        File.WriteAllText(ScreenData.CachePath(_dir.Path, list), $$"""{"categories":[{"name":"G","channels":[{"name":"DMAX","resolver":"sonic:{{Realm()}}:1"}]}]}""");
        // Una carpeta con el nombre del fichero: no se puede escribir.
        Directory.CreateDirectory(_dir.File("resolvers-ok.json"));
        var catalog = new ChannelCatalog(_dir.Path, new UserPreferences(new MemoryPreferenceStore()) { ListUrls = [list] });
        var updated = new TaskCompletionSource<IReadOnlyList<Category>>(TaskCreationOptions.RunContinuationsAsynchronously);
        catalog.Updated += l => updated.TrySetResult(l);

        await catalog.LoadAsync();
        var after = await updated.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["DMAX"], after.Single().Channels.Select(c => c.Name));
    }

    [Fact]
    public async Task Catalog_CheckCancelledDoesNotNotify()
    {
        // El token tarda: da tiempo a cancelar mientras se comprueba.
        using var server = Sonic(path =>
        {
            if (path.StartsWith("/token?"))
                Thread.Sleep(300);
            return null;
        });
        const string list = "ftp://tests.invalid/sonic2.json";
        File.WriteAllText(ScreenData.CachePath(_dir.Path, list), $$"""{"categories":[{"name":"G","channels":[{"name":"DMAX","resolver":"sonic:{{Realm()}}:1"}]}]}""");
        var catalog = new ChannelCatalog(_dir.Path, new UserPreferences(new MemoryPreferenceStore()) { ListUrls = [list] });
        var updates = 0;
        catalog.Updated += _ => updates++;
        using var cts = new CancellationTokenSource();

        var result = await catalog.LoadAsync(cancellationToken: cts.Token);
        cts.Cancel();
        await Task.Delay(500);

        Assert.Empty(result);
        Assert.Equal(0, updates);
    }
}

[CollectionDefinition(nameof(NetworkCollection), DisableParallelization = true)]
public class NetworkCollection;
