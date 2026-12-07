using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;
using static TdtOnline.DeviceTests.Bench;

namespace TdtOnline.DeviceTests;

/// <summary>La parrilla (y la guia de la radio), Ajustes y «Acerca de» en el dispositivo.</summary>
[Collection(DeviceCollection.Name)]
[TestCaseOrderer("TdtOnline.DeviceTests.ByNameOrderer", "TdtOnline.DeviceTests")]
public sealed class OtherScreenTests : IDisposable
{
    public OtherScreenTests() => Reset();

    public void Dispose() => CloseAll();

    private static RecyclerView Rows(GuideActivity g) => g.FindViewById<RecyclerView>(Resource.Id.rows)!;

    private static string Text(Android.App.Activity a, int id) => OnMain(() => a.FindViewById<TextView>(id)!.Text ?? string.Empty);

    private static bool Shown(Android.App.Activity a, int id) => OnMain(() => a.FindViewById<View>(id)!.Visibility == ViewStates.Visible);

    private static RecyclerView Programs(GuideActivity g, int row) =>
        Rows(g).FindViewHolderForAdapterPosition(row)!.ItemView.FindViewById<RecyclerView>(Resource.Id.programs)!;

    [Fact]
    public void G01_Parrilla_FavoritosDelante_HoraDetalleYAbrirCanal()
    {
        Prefs().ToggleFavorite("La 2");
        var guide = Start<GuideActivity>();
        WaitFor(() => Rows(guide).GetAdapter()?.ItemCount == 3, "las tres filas con guia");
        Assert.Equal("Parrilla", Text(guide, Resource.Id.title).Split(' ')[0]);
        Assert.Matches(@"\d\d:\d\d", Text(guide, Resource.Id.clock));

        // La 2 (favorito) delante; luego La 1 y Autonomica 1 en el orden de la lista.
        WaitFor(() => Rows(guide).FindViewHolderForAdapterPosition(0) is not null, "la primera fila");
        Assert.Equal("La 2", OnMain(() => Rows(guide).FindViewHolderForAdapterPosition(0)!.ItemView.FindViewById<TextView>(Resource.Id.name)!.Text));

        // Los programas que no han acabado: el de ahora, el siguiente y el de mañana (el pasado no sale).
        WaitFor(() => Programs(guide, 1).GetAdapter()?.ItemCount == 3, "los programas de La 1");
        WaitFor(() => Programs(guide, 1).FindViewHolderForAdapterPosition(0) is not null, "el programa de ahora");

        // Con el foco en un programa, debajo el detalle con la descripcion.
        OnMain(() => Programs(guide, 1).FindViewHolderForAdapterPosition(0)!.ItemView.RequestFocus());
        WaitFor(() => Shown(guide, Resource.Id.detail) && Text(guide, Resource.Id.detail).Contains("Descripcion de Telediario"), "el detalle del programa");

        // El canal con el foco quita el detalle.
        OnMain(() => Rows(guide).FindViewHolderForAdapterPosition(1)!.ItemView.FindViewById<View>(Resource.Id.channel)!.RequestFocus());
        WaitFor(() => !Shown(guide, Resource.Id.detail), "sin detalle en el canal");

        // OK en un programa o en el canal abre el reproductor.
        var player = Opens<PlayerActivity>(() => OnMain(() => Programs(guide, 1).FindViewHolderForAdapterPosition(0)!.ItemView.PerformClick()));
        Assert.Equal("La 1", Text(player, Resource.Id.channelName));
        OnMain(player.Finish);
        player = Opens<PlayerActivity>(() => OnMain(() => Rows(guide).FindViewHolderForAdapterPosition(2)!.ItemView.FindViewById<View>(Resource.Id.channel)!.PerformClick()));
        Assert.Equal("Autonomica 1", Text(player, Resource.Id.channelName));
    }

    [Fact]
    public void G02_GuiaDeLaRadio()
    {
        var guide = Start<GuideActivity>(GuideActivity.IntentFor(Ctx, MediaKind.Radio));
        WaitFor(() => Rows(guide).GetAdapter()?.ItemCount == 1, "la emisora con guia");
        Assert.Contains("radio", Text(guide, Resource.Id.title), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void G03_SinGuia_LoDice_EnVezDeSeguirCargando()
    {
        EpgService.Sources = _ => [Server.Url("/no-hay-guia.json")];
        EpgService.ResetShared();
        var guide = Start<GuideActivity>();
        WaitFor(() => Shown(guide, Resource.Id.empty) && Text(guide, Resource.Id.empty) != Loc.Get("GuideLoading"), "el aviso de que no hay guia", 40000);
        Assert.Equal(0, OnMain(() => Rows(guide).GetAdapter()!.ItemCount));
    }

    [Fact]
    public void S01_Ajustes_AnadirQuitarDescargarYRestaurar()
    {
        var settings = Start<SettingsActivity>();
        var lists = settings.FindViewById<LinearLayout>(Resource.Id.lists)!;
        var input = settings.FindViewById<EditText>(Resource.Id.new_url)!;
        Assert.Equal(1, OnMain(() => lists.ChildCount));

        // Anadir con el boton.
        OnMain(() => { input.Text = "http://127.0.0.1:9/otra.m3u"; settings.FindViewById<ImageButton>(Resource.Id.btn_add)!.PerformClick(); });
        WaitFor(() => lists.ChildCount == 2, "la lista nueva");
        Assert.Equal(string.Empty, OnMain(() => input.Text));

        // Anadir con «Hecho» del teclado; una invalida no entra.
        OnMain(() => { input.Text = "http://127.0.0.1:9/tercera.json"; input.OnEditorAction(Android.Views.InputMethods.ImeAction.Done); });
        WaitFor(() => lists.ChildCount == 3, "la tercera lista");
        OnMain(() => { input.Text = "no es una direccion"; input.OnEditorAction(Android.Views.InputMethods.ImeAction.Done); });
        Assert.Equal(3, OnMain(() => lists.ChildCount));

        // Quitar la segunda.
        OnMain(() => lists.GetChildAt(1)!.FindViewById<ImageButton>(Resource.Id.btn_remove)!.PerformClick());
        WaitFor(() => lists.ChildCount == 2, "una menos");

        // Volver a descargar sube la version (la principal recarga al volver).
        var version = Prefs().ListsVersion;
        OnMain(() => settings.FindViewById<ImageButton>(Resource.Id.btn_refresh)!.PerformClick());
        Assert.True(Prefs().ListsVersion > version);

        // Restaurar deja solo la de tdt-canales, con su etiqueta.
        OnMain(() => settings.FindViewById<ImageButton>(Resource.Id.btn_restore)!.PerformClick());
        WaitFor(() => lists.ChildCount == 1, "la lista por defecto");
        Assert.Equal(ChannelCatalog.DefaultListUrl, OnMain(() => lists.GetChildAt(0)!.FindViewById<TextView>(Resource.Id.url)!.Text));
        Assert.True(OnMain(() => lists.GetChildAt(0)!.FindViewById<TextView>(Resource.Id.label)!.Visibility == ViewStates.Visible));

        OnMain(() => settings.FindViewById<Button>(Resource.Id.close_button)!.PerformClick());
        WaitFor(() => settings.IsDestroyed, "cerrar Ajustes");
    }

    [Fact]
    public void S02_VolverDeAjustes_RecargaLaPrincipal()
    {
        var main = Start<MainActivity>();
        WaitFor(() => Text(main, Resource.Id.status).Contains("14"), "la lista");
        var before = Server.Count("/canales.json");
        var settings = Opens<SettingsActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_settings)!.PerformClick()));
        OnMain(() => settings.FindViewById<ImageButton>(Resource.Id.btn_refresh)!.PerformClick());
        OnMain(settings.Finish);
        WaitFor(() => Server.Count("/canales.json") > before, "la recarga al volver");
    }

    [Fact]
    public void A01_AcercaDe_VersionIdiomaYCorreo()
    {
        var about = Start<AboutActivity>();
        Assert.StartsWith("v", Text(about, Resource.Id.about_version));
        Assert.Equal(AboutLogic.ContactEmail, OnMain(() => about.FindViewById<Button>(Resource.Id.contact_button)!.Text));
        Assert.True(OnMain(() => about.FindViewById<Button>(Resource.Id.spanish_button)!.Selected));

        // Escribir al autor: en una tele sin correo no pasa nada (ni se cierra).
        OnMain(() => about.FindViewById<Button>(Resource.Id.contact_button)!.PerformClick());
        Idle();
        CloseOthers(about);

        // Cambiar a ingles rehace la pantalla en ingles.
        OnMain(() => about.FindViewById<Button>(Resource.Id.english_button)!.PerformClick());
        WaitFor(() => Activities.OfType<AboutActivity>().Any(a => !a.IsFinishing && a.FindViewById<Button>(Resource.Id.english_button)!.Selected), "«Acerca de» en ingles");
        Assert.Equal("en", Prefs().Language);
        var english = Activities.OfType<AboutActivity>().Last();
        Assert.Equal(Loc.Get("Close"), Text(english, Resource.Id.close_button));

        // El mismo idioma otra vez no rehace nada.
        OnMain(() => english.FindViewById<Button>(Resource.Id.english_button)!.PerformClick());
        Idle();
        Assert.False(OnMain(() => english.IsFinishing));

        OnMain(() => english.FindViewById<Button>(Resource.Id.spanish_button)!.PerformClick());
        WaitFor(() => Prefs().Language == "es", "volver al español");
        var spanish = Activities.OfType<AboutActivity>().Last();
        OnMain(() => spanish.FindViewById<Button>(Resource.Id.close_button)!.PerformClick());
        WaitFor(() => spanish.IsDestroyed, "cerrar «Acerca de»");
    }

    [Fact]
    public void A02_CambiarElIdioma_CambiaLosTextosDeLaPrincipal()
    {
        var main = Start<MainActivity>();
        WaitFor(() => Text(main, Resource.Id.status).Contains("14"), "la lista");
        var about = Opens<AboutActivity>(() => Key(Keycode.Info));
        OnMain(() => about.FindViewById<Button>(Resource.Id.english_button)!.PerformClick());
        WaitFor(() => Prefs().Language == "en", "el ingles");
        foreach (var a in Activities.OfType<AboutActivity>())
            OnMain(a.Finish);
        WaitFor(() => Text(main, Resource.Id.status).Contains("channels"), "el recuento en ingles");
        Assert.Equal("Search channel…", OnMain(() => main.FindViewById<EditText>(Resource.Id.search)!.Hint));
    }

    /// <summary>Cierra lo que haya abierto encima (el selector de correo, si lo hay).</summary>
    private static void CloseOthers(Android.App.Activity keep)
    {
        if (!OnMain(() => keep.HasWindowFocus))
        {
            Key(Keycode.Back);
            WaitFor(() => keep.HasWindowFocus, "volver a «Acerca de»");
        }
    }
}
