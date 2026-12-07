using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using TdtOnline.Models;
using TdtOnline.Services;
using static TdtOnline.DeviceTests.Bench;

namespace TdtOnline.DeviceTests;

/// <summary>
/// La pantalla principal en el dispositivo (MainActivity): la lista llega del servidor local, se
/// recorre con la cruceta del mando y responde a las teclas como en la tele.
/// </summary>
[Collection(DeviceCollection.Name)]
[TestCaseOrderer("TdtOnline.DeviceTests.ByNameOrderer", "TdtOnline.DeviceTests")]
public sealed class MainScreenTests : IDisposable
{
    public MainScreenTests() => Reset();

    public void Dispose() => CloseAll();

    private static RecyclerView Channels(MainActivity a) => a.FindViewById<RecyclerView>(Resource.Id.channels)!;

    private static RecyclerView Categories(MainActivity a) => a.FindViewById<RecyclerView>(Resource.Id.categories)!;

    private static string Text(MainActivity a, int id) => a.FindViewById<TextView>(id)!.Text ?? string.Empty;

    /// <summary>Abre la principal y espera a que este la lista (y la guia en las tarjetas).</summary>
    private static MainActivity Open()
    {
        var main = Start<MainActivity>();
        // Sin favoritos se abre Favoritos (vacia, con el aviso): la lista esta cuando estan las pastillas y el recuento.
        WaitFor(() => Categories(main).GetAdapter()?.ItemCount == 5 && Text(main, Resource.Id.status).Contains("14"), "la lista de canales");
        return main;
    }

    private static View? FocusedIn(RecyclerView list) => list.FocusedChild;

    private static int FocusedPosition(RecyclerView list) =>
        list.FocusedChild is { } child ? list.GetChildAdapterPosition(child) : -1;

    private static void Focus(RecyclerView list, int position)
    {
        WaitFor(() => list.FindViewHolderForAdapterPosition(position) is not null, $"la posicion {position}");
        OnMain(() => list.FindViewHolderForAdapterPosition(position)!.ItemView.RequestFocus());
        Idle();
    }

    [Fact]
    public void T01_Arranca_ConLaListaLaGuiaYLosLogotipos()
    {
        var main = Open();

        // Favoritos, Todos y las tres categorias de la lista.
        Assert.Equal(5, OnMain(() => Categories(main).GetAdapter()!.ItemCount));
        Assert.Equal("TDT Online", Text(main, Resource.Id.title));
        Assert.Contains("14", Text(main, Resource.Id.status));
        // Sin favoritos se abre Favoritos, vacia: el aviso explica como se llena.
        WaitFor(() => main.FindViewById<TextView>(Resource.Id.empty_hint)!.Visibility == ViewStates.Visible, "el aviso de Favoritos vacio");
        Assert.Equal(0, OnMain(() => Channels(main).GetAdapter()!.ItemCount));

        // La guia pone el programa de ahora en la tarjeta de La 1 (categoria Todos).
        OnMain(() => Categories(main).FindViewHolderForAdapterPosition(1)!.ItemView.PerformClick());
        WaitFor(() =>
        {
            var card = Channels(main).FindViewHolderForAdapterPosition(0)?.ItemView;
            var program = card?.FindViewById<TextView>(Resource.Id.epg_program);
            return program is not null && program.Visibility == ViewStates.Visible && program.Text!.Contains("Telediario");
        }, "el programa de ahora en la tarjeta de La 1");

        // Y el logotipo, decodificado del servidor local.
        WaitFor(() => Channels(main).FindViewHolderForAdapterPosition(0)?.ItemView
            .FindViewById<ImageView>(Resource.Id.logo)?.Drawable is not null, "el logotipo de La 1");
    }

    [Fact]
    public void T02_Cruceta_PorLasPastillas_AbreCadaCategoria_YBajaALaRejilla()
    {
        var main = Open();
        Focus(Categories(main), 1);
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 14, "Todos al posarse");

        Key(Keycode.DpadRight); // Generalistas
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 3, "Generalistas al posarse");
        Assert.Equal(2, OnMain(() => FocusedPosition(Categories(main))));

        Key(Keycode.DpadRight); // Autonomicas
        Key(Keycode.DpadRight); // Mundo
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 2, "Mundo al posarse");
        Assert.Equal(4, OnMain(() => FocusedPosition(Categories(main))));

        // Abajo desde una pastilla de la derecha con pocos canales: a la primera tarjeta.
        Key(Keycode.DpadDown);
        WaitFor(() => FocusedPosition(Channels(main)) == 0, "el foco en la primera tarjeta");
    }

    [Fact]
    public void T03_Cruceta_EnLosBordesDeLaRejilla()
    {
        var main = Open();
        Focus(Categories(main), 3); // Autonomicas: nueve canales
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 9, "Autonomicas");
        var span = OnMain(() => ((GridLayoutManager)Channels(main).GetLayoutManager()!).SpanCount);

        Focus(Channels(main), 0);
        Key(Keycode.DpadLeft); // primera columna: no se mueve
        Assert.Equal(0, OnMain(() => FocusedPosition(Channels(main))));
        Assert.Equal(9, OnMain(() => Channels(main).GetAdapter()!.ItemCount));

        var lastInRow = Math.Min(span, 9) - 1;
        Focus(Channels(main), lastInRow);
        Key(Keycode.DpadRight); // ultima columna (o ultima tarjeta): no se mueve
        Assert.Equal(lastInRow, OnMain(() => FocusedPosition(Channels(main))));
        Assert.Equal(9, OnMain(() => Channels(main).GetAdapter()!.ItemCount));

        Focus(Channels(main), 0);
        Key(Keycode.DpadUp); // primera fila: a la pastilla de la categoria que se ve
        WaitFor(() => FocusedPosition(Categories(main)) == 3, "la pastilla de Autonomicas");
    }

    [Fact]
    public void T04_Favoritos_PulsacionLarga_YEstrellaDeLaTarjeta()
    {
        var main = Open();
        Focus(Categories(main), 2); // Generalistas
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 3, "Generalistas");

        OnMain(() => Channels(main).FindViewHolderForAdapterPosition(1)!.ItemView.PerformLongClick());
        Assert.Contains("La 2", Prefs().GetFavorites());
        // Sigue en Generalistas y la pastilla de Favoritos ya lo tiene.
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 3, "seguir en Generalistas");

        OnMain(() => Channels(main).FindViewHolderForAdapterPosition(1)!.ItemView
            .FindViewById<ImageView>(Resource.Id.favorite_badge)!.PerformClick());
        Assert.DoesNotContain("La 2", Prefs().GetFavorites());

        // Favoritos vacio: el aviso de como se llena.
        OnMain(() => Categories(main).FindViewHolderForAdapterPosition(0)!.ItemView.PerformClick());
        WaitFor(() => main.FindViewById<TextView>(Resource.Id.empty_hint)!.Visibility == ViewStates.Visible, "el aviso de Favoritos vacio");
    }

    [Fact]
    public void T05_Buscador_Filtra_BuscarPasaALosResultados_YAtrasLoBorra()
    {
        var main = Open();
        var search = main.FindViewById<EditText>(Resource.Id.search)!;

        OnMain(() => { search.RequestFocus(); search.Text = "world"; });
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 2, "los dos World");

        OnMain(() => search.OnEditorAction(Android.Views.InputMethods.ImeAction.Search));
        WaitFor(() => !search.HasFocus, "el buscador sin foco tras «Buscar»");

        OnMain(() => search.Text = "no existe");
        WaitFor(() => main.FindViewById<TextView>(Resource.Id.empty_hint)!.Visibility == ViewStates.Visible, "sin resultados");

        OnMain(() => search.RequestFocus());
        Key(Keycode.Back); // con texto: lo borra
        WaitFor(() => string.IsNullOrEmpty(search.Text), "el buscador vacio");

        OnMain(() => search.RequestFocus());
        Key(Keycode.Back); // con el foco en el buscador: se lo quita
        WaitFor(() => !search.HasFocus, "el buscador sin foco");
        Assert.False(OnMain(() => main.IsFinishing));
    }

    [Fact]
    public void T06_Filtro_PorIdioma_YVueltaATodos()
    {
        var main = Open();
        var button = main.FindViewById<ImageButton>(Resource.Id.btn_filter)!;

        OnMain(() => button.PerformClick());
        Idle();
        // La ventana del filtro tiene el foco: abajo hasta Catalan y OK.
        ListView? list = null;
        WaitFor(() => (list = FilterList()) is not null, "la ventana del filtro");
        var catalan = OnMain(() =>
        {
            var options = (BaseAdapter<LanguageOption>)list!.Adapter!;
            return Enumerable.Range(0, options.Count).First(i => options[i].Code == "cat");
        });
        OnMain(() => list!.PerformItemClick(list.Adapter!.GetView(catalan, null, list), catalan, catalan));
        WaitFor(() => Text(main, Resource.Id.status).Contains("Catal"), "el recuento con el idioma");
        Assert.Equal("cat", Prefs().ChannelLanguage);
        Assert.True(OnMain(() => button.Selected));

        // Volver a todos los idiomas (la primera linea).
        OnMain(() => button.PerformClick());
        WaitFor(() => (list = FilterList()) is not null, "la ventana del filtro otra vez");
        OnMain(() => list!.PerformItemClick(list.Adapter!.GetView(0, null, list), 0, 0));
        WaitFor(() => !button.Selected, "el filtro sin marcar");
        Assert.Equal(string.Empty, Prefs().ChannelLanguage);
    }

    /// <summary>La lista de idiomas de la ventana del filtro, si esta abierta (es un dialogo: se busca entre las ventanas de la app).</summary>
    private static ListView? FilterList() =>
        RootViews().Select(r => r.FindViewById<ListView>(Resource.Id.filter_languages)).FirstOrDefault(l => l is not null && l.IsShown);

    [Fact]
    public void T07_Filtro_ElegirRadio_AbreLaRadio()
    {
        var main = Open();
        OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_filter)!.PerformClick());
        WaitFor(() => FilterList() is not null, "la ventana del filtro");
        var radio = Opens<RadioActivity>(() => OnMain(() =>
            FilterList()!.RootView!.FindViewById<TextView>(Resource.Id.filter_radio)!.PerformClick()));
        WaitFor(() => Categories(radio).GetAdapter()?.ItemCount > 1, "las emisoras");
        Assert.Equal("Radio", OnMain(() => radio.FindViewById<TextView>(Resource.Id.title)!.Text));
    }

    [Fact]
    public void T08_Teclas_InfoRojoYMenu()
    {
        var main = Open();

        var about = Opens<AboutActivity>(() => Key(Keycode.Info));
        OnMain(about.Finish);
        WaitFor(() => main.HasWindowFocus, "volver a la principal");

        var guide = Opens<GuideActivity>(() => Key(Keycode.ProgRed));
        OnMain(guide.Finish);
        WaitFor(() => main.HasWindowFocus, "volver a la principal");

        var before = Server.Count("/canales.json");
        Key(Keycode.Menu); // vuelve a bajar la lista
        WaitFor(() => Server.Count("/canales.json") > before, "otra descarga de la lista");
        WaitFor(() => Text(main, Resource.Id.status).Contains("14"), "la lista otra vez");

        // Los botones de la cabecera.
        var settings = Opens<SettingsActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_settings)!.PerformClick()));
        OnMain(settings.Finish);
        about = Opens<AboutActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_about)!.PerformClick()));
        OnMain(about.Finish);
        guide = Opens<GuideActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_guide)!.PerformClick()));
        OnMain(guide.Finish);
    }

    [Fact]
    public void T09_AbrirUnCanal_YVolver_ConElFocoEnSuTarjeta_YElUltimoCanal()
    {
        var main = Open();
        Focus(Categories(main), 3); // Autonomicas
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 9, "Autonomicas");
        Focus(Channels(main), 4);

        var player = Opens<PlayerActivity>(() => Key(Keycode.DpadCenter));
        Assert.Equal("Autonomica 5", Prefs().LastChannel);
        Assert.Equal("Autonomica 5", OnMain(() => player.FindViewById<TextView>(Resource.Id.channelName)!.Text));

        Key(Keycode.Back);
        WaitFor(() => player.IsDestroyed, "cerrar el reproductor");
        WaitFor(() => FocusedPosition(Channels(main)) == 4, "el foco en la tarjeta de Autonomica 5");
        var last = main.FindViewById<TextView>(Resource.Id.last_channel)!;
        Assert.Equal(ViewStates.Visible, OnMain(() => last.Visibility));
        Assert.Contains("Autonomica 5", OnMain(() => last.Text));

        // Tocar la fila del ultimo canal lo vuelve a abrir.
        player = Opens<PlayerActivity>(() => OnMain(() => last.PerformClick()));
        Assert.Equal("Autonomica 5", OnMain(() => player.FindViewById<TextView>(Resource.Id.channelName)!.Text));
    }

    [Fact]
    public void T10_BotonDeLaRadio_YAtrasEnLaRadioVuelveALaTele()
    {
        var main = Open();
        var radio = Opens<RadioActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_radio)!.PerformClick()));
        // Como en la tele, sin favoritos se abre Favoritos (vacia); en «Todos», las dos emisoras.
        WaitFor(() => Categories(radio).GetAdapter()?.ItemCount > 1, "las emisoras");
        Focus(Categories(radio), 1);
        WaitFor(() => Channels(radio).GetAdapter()?.ItemCount == 2, "las dos emisoras");
        Assert.Equal("Radio", OnMain(() => radio.FindViewById<TextView>(Resource.Id.title)!.Text));
        // En la radio no hay Ajustes (las listas son de la tele).
        Assert.Equal(ViewStates.Gone, OnMain(() => radio.FindViewById<ImageButton>(Resource.Id.btn_settings)!.Visibility));

        Key(Keycode.Back);
        WaitFor(() => radio.IsDestroyed, "cerrar la radio");
        Assert.False(OnMain(() => main.IsFinishing));

        // Y con el boton de la tele.
        radio = Opens<RadioActivity>(() => OnMain(() => main.FindViewById<ImageButton>(Resource.Id.btn_radio)!.PerformClick()));
        OnMain(() => radio.FindViewById<ImageButton>(Resource.Id.btn_radio)!.PerformClick());
        WaitFor(() => radio.IsDestroyed, "cerrar la radio con el boton de la tele");
    }

    [Fact]
    public void T11_AtrasSinNadaAbierto_OcultaLaApp()
    {
        var main = Open();
        Focus(Categories(main), 1);
        WaitFor(() => Channels(main).GetAdapter()!.ItemCount == 14, "Todos");
        Focus(Channels(main), 0);
        Key(Keycode.Back);
        WaitFor(() => !main.HasWindowFocus, "la app oculta");
        Assert.False(OnMain(() => main.IsFinishing)); // oculta, no cerrada
    }

    [Fact]
    public void T12_ListaQueNoBaja_AvisaYDiceQueNoHayCanales()
    {
        Prefs().ListUrls = [Server.Url("/no-esta.json")];
        var main = Start<MainActivity>();
        WaitFor(() => Text(main, Resource.Id.status).Length > 0 && !Text(main, Resource.Id.status).Contains("Cargando"), "el estado final");
        Assert.Equal(0, OnMain(() => Channels(main).GetAdapter()!.ItemCount));
    }
}
