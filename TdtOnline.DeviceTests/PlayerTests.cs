using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.UI;
using TdtOnline.Models;
using TdtOnline.Services;
using static TdtOnline.DeviceTests.Bench;

namespace TdtOnline.DeviceTests;

/// <summary>
/// El reproductor en el dispositivo (PlayerActivity con ExoPlayer de verdad): cambio de direccion
/// cuando una falla, error cuando fallan todas, favorito, CANAL+ / CANAL-, la guia del programa y la
/// radio, que sigue sonando con otra pantalla delante.
/// </summary>
[Collection(DeviceCollection.Name)]
[TestCaseOrderer("TdtOnline.DeviceTests.ByNameOrderer", "TdtOnline.DeviceTests")]
public sealed class PlayerTests : IDisposable
{
    public PlayerTests() => Reset();

    public void Dispose() => CloseAll();

    private static Channel Ch(string name, string? epg, params string[] urls) =>
        new() { Name = name, EpgId = epg, LogoUrl = LogoUrl, StreamUrls = [.. urls] };

    private static PlayerActivity Play(Channel channel, MediaKind kind = MediaKind.Tv, IReadOnlyList<Channel>? playlist = null) =>
        Start<PlayerActivity>(PlayerActivity.IntentFor(Ctx, channel, kind, playlist ?? [channel]));

    private static string Text(PlayerActivity p, int id) => OnMain(() => p.FindViewById<TextView>(id)!.Text ?? string.Empty);

    /// <summary>El canal del rotulo sin su numero: «2  La 2» o, mientras no llega el numero, «La 2».</summary>
    private static string Name(PlayerActivity p) => System.Text.RegularExpressions.Regex.Replace(Text(p, Resource.Id.channelName), @"^\d+  ", string.Empty);

    private static bool Shown(PlayerActivity p, int id) => OnMain(() => p.FindViewById<View>(id)!.Visibility == ViewStates.Visible);

    private static bool Playing(PlayerActivity p) => OnMain(() =>
    {
        var player = p.FindViewById<PlayerView>(Resource.Id.player)!.Player;
        return player is not null && player.PlaybackState == 3 /* STATE_READY */ && player.PlayWhenReady;
    });

    [Fact]
    public void T01_DireccionQueFalla_PasaALaSiguiente_YSeVeLaGuia()
    {
        var player = Play(Ch("La 1", "La 1.TV", BrokenUrl, AudioUrl));

        Assert.Equal("La 1", Text(player, Resource.Id.channelName));
        WaitFor(() => Playing(player), "que suene la segunda direccion");
        Assert.False(Shown(player, Resource.Id.error));
        Assert.Equal("La 1", Prefs().LastChannel);

        // El programa en curso con su descripcion (la guia del servidor local).
        WaitFor(() => Shown(player, Resource.Id.epgInfo), "el programa de ahora");
        Assert.Contains("Telediario", Text(player, Resource.Id.epgInfo));
        Assert.Contains("Descripcion de Telediario", Text(player, Resource.Id.epgDesc));
    }

    [Fact]
    public void T02_FallanTodas_DiceQueNoSePuedeVer()
    {
        var player = Play(Ch("Canal Roto", null, BrokenUrl));
        WaitFor(() => Shown(player, Resource.Id.error) && !Text(player, Resource.Id.error).Contains("Probando"), "el error final");
        Assert.False(Playing(player));
    }

    [Fact]
    public void T03_Favorito_ConLaEstrella_YConLaTeclaAmarilla()
    {
        var player = Play(Ch("La 2", "La 2.TV", AudioUrl));
        OnMain(() => player.FindViewById<ImageView>(Resource.Id.btn_player_favorite)!.PerformClick());
        Assert.Contains("La 2", Prefs().GetFavorites());

        Key(Keycode.ProgYellow);
        Assert.DoesNotContain("La 2", Prefs().GetFavorites());
    }

    [Fact]
    public void T04_CanalMasYMenos_RecorrenLaLista_DandoLaVuelta()
    {
        var list = new List<Channel> { Ch("La 1", "La 1.TV", AudioUrl), Ch("La 2", "La 2.TV", AudioUrl), Ch("Autonomica 1", "Autonomica 1.TV", AudioUrl) };
        var player = Play(list[0], playlist: list);
        WaitFor(() => Playing(player), "que suene La 1");

        Key(Keycode.ChannelUp);
        WaitFor(() => Name(player) == "La 2", "La 2 con CANAL+");
        Assert.Equal("La 2", Prefs().LastChannel);
        WaitFor(() => Text(player, Resource.Id.epgInfo).Contains("Documental"), "la guia de La 2");

        Key(Keycode.ChannelDown);
        Key(Keycode.ChannelDown); // de La 1 da la vuelta a la ultima
        WaitFor(() => Name(player) == "Autonomica 1", "la vuelta con CANAL-");

        Key(Keycode.PageUp); // avance de pagina = CANAL+: vuelta a la primera
        WaitFor(() => Name(player) == "La 1", "La 1 con Av Pag");
        WaitFor(() => Playing(player), "que suene tras cambiar");
    }

    [Fact]
    public void T04b_ArribaYAbajo_CambianDeCanal_SeguidasYSinSacarLosControles()
    {
        var list = new List<Channel> { Ch("La 1", "La 1.TV", AudioUrl), Ch("La 2", "La 2.TV", AudioUrl), Ch("Autonomica 1", "Autonomica 1.TV", AudioUrl) };
        var player = Play(list[0], playlist: list);
        WaitFor(() => Playing(player), "que suene La 1");
        OnMain(() => player.FindViewById<PlayerView>(Resource.Id.player)!.HideController());
        WaitFor(() => !OnMain(() => player.FindViewById<PlayerView>(Resource.Id.player)!.IsControllerFullyVisible), "los controles ocultos");

        Key(Keycode.DpadUp);
        WaitFor(() => Name(player) == "La 2", "La 2 con arriba");
        Assert.True(Shown(player, Resource.Id.channelOverlay));
        WaitFor(() => System.Text.RegularExpressions.Regex.IsMatch(Text(player, Resource.Id.channelName), @"^\d+  La 2$"), "el numero en el rotulo");
        Key(Keycode.DpadUp);
        WaitFor(() => Name(player) == "Autonomica 1", "la siguiente, sin esperar");
        Key(Keycode.DpadDown);
        WaitFor(() => Name(player) == "La 2", "la anterior con abajo");
        WaitFor(() => !Shown(player, Resource.Id.channelOverlay), "que se vaya el rotulo");

        // Con la tecla apretada (repeticiones) no se saltan canales.
        OnMain(() => player.DispatchKeyEvent(new KeyEvent(0, 0, KeyEventActions.Down, Keycode.DpadUp, 3)));
        Thread.Sleep(500);
        Assert.Equal("La 2", Name(player));
    }

    [Theory]
    [InlineData(Keycode.DpadCenter)]
    [InlineData(Keycode.DpadLeft)]
    [InlineData(Keycode.DpadRight)]
    public void T04c_TrasCambiarConLaRueda_OkYLosLados_SacanLosControles_YLaRuedaSeMuevePorEllos(Keycode key)
    {
        var list = new List<Channel> { Ch("La 1", "La 1.TV", AudioUrl), Ch("La 2", "La 2.TV", AudioUrl) };
        var player = Play(list[0], playlist: list);
        WaitFor(() => Playing(player), "que suene La 1");
        bool Controls() => OnMain(() => player.FindViewById<PlayerView>(Resource.Id.player)!.IsControllerFullyVisible);
        OnMain(() => player.FindViewById<PlayerView>(Resource.Id.player)!.HideController());
        WaitFor(() => !Controls(), "los controles ocultos");

        Key(Keycode.DpadUp);
        WaitFor(() => Name(player) == "La 2", "La 2 con arriba");

        Key(key); // con el rotulo aun a la vista
        WaitFor(Controls, "los controles");
        Assert.True(player.HasWindowFocus); // no se ha abierto otra cosa (el temporizador)

        Key(Keycode.DpadUp);
        Key(Keycode.DpadDown);
        Assert.Equal("La 2", Name(player));
        Assert.True(Controls());
    }

    [Fact]
    public void T05_SinLista_CanalMasUsaTodosLosCanales()
    {
        PlayerPlaylist.Set(MediaKind.Tv, []);
        var intent = PlayerActivity.IntentFor(Ctx, Ch("World One", null, AudioUrl), MediaKind.Tv, []);
        var player = Start<PlayerActivity>(intent);
        Key(Keycode.ChannelUp); // la lista de todos los canales (del servidor local)
        WaitFor(() => Name(player) == "World Two", "World Two de la lista entera");
    }

    [Fact]
    public void T06_Radio_ConElLogotipo_ElAvisoUnaVez_YSigueSonandoConOtraPantallaDelante()
    {
        var radio = Ch("Radio Uno", "Radio Uno", AudioUrl);
        var player = Play(radio, MediaKind.Radio);
        Assert.True(Prefs(MediaKind.Radio).RadioTipShown); // el aviso, una vez
        Assert.True(Shown(player, Resource.Id.channelOverlay)); // nombre y controles a la vista
        WaitFor(() => Playing(player), "que suene la radio");
        WaitFor(() => player.FindViewById<PlayerView>(Resource.Id.player)!.DefaultArtwork is not null, "el logotipo en lugar del video");
        WaitFor(() => Text(player, Resource.Id.epgInfo).Contains("Magacin"), "la guia de la radio");

        // Otra pantalla delante (como salir de la app): la radio sigue sonando.
        var about = Opens<AboutActivity>(() => OnMain(() =>
            player.StartActivity(new Intent(player, typeof(AboutActivity)))));
        WaitFor(() => !player.HasWindowFocus, "el reproductor detras");
        Thread.Sleep(1000);
        Assert.True(Playing(player));

        OnMain(about.Finish);
        WaitFor(() => player.HasWindowFocus, "volver al reproductor");
        Assert.True(Playing(player)); // no se ha vuelto a empezar

        Key(Keycode.Back); // atras la para y cierra
        WaitFor(() => player.IsDestroyed, "cerrar la radio");
    }

    [Fact]
    public void T07_Tele_SeParaConOtraPantallaDelante()
    {
        var player = Play(Ch("La 2", "La 2.TV", AudioUrl));
        WaitFor(() => Playing(player), "que suene");
        var about = Opens<AboutActivity>(() => OnMain(() =>
            player.StartActivity(new Intent(player, typeof(AboutActivity)))));
        WaitFor(() => OnMain(() => player.FindViewById<PlayerView>(Resource.Id.player)!.Player) is null, "soltar el reproductor");
        OnMain(about.Finish);
        WaitFor(() => Playing(player), "volver a sonar al volver");
    }
}
