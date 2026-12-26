using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Lo que hace atras en la pantalla principal.</summary>
public enum HomeBack
{
    /// <summary>Borrar lo escrito en el buscador.</summary>
    ClearSearch,

    /// <summary>Quitar el foco al buscador (y cerrar el teclado).</summary>
    LeaveSearch,

    /// <summary>Nada abierto: ocultar la aplicacion sin cerrarla.</summary>
    HideApp,

    /// <summary>Nada abierto en la radio: cerrarla y volver a la tele.</summary>
    CloseScreen,
}

/// <summary>Que hacer con una tecla de la cruceta en una tarjeta de canal.</summary>
public enum CardKeyAction
{
    /// <summary>Que la resuelva Android.</summary>
    Pass,

    /// <summary>Tragarsela: el foco se queda donde esta.</summary>
    Stay,

    /// <summary>Subir a la pastilla de la categoria que se esta viendo.</summary>
    FocusCategory,
}

/// <summary>Teclas de la cruceta que importan en la rejilla.</summary>
public enum DpadKey { Other, Left, Right, Up, Down }

/// <summary>
/// Logica de la pantalla principal (categorias, rejilla, buscador, ultimo canal): lo que no toca
/// vistas de Android, para probarlo sin dispositivo (General 8.6).
/// </summary>
public static class HomeLogic
{
    /// <summary>
    /// Las pastillas que se ven: Favoritos (siempre la primera, aunque este vacia: si no se ve, no se
    /// sabe que existe), Todos (cada canal una vez) y las categorias de las listas.
    /// </summary>
    public static List<Category> DisplayCategories(IReadOnlyList<Category> raw, ISet<string> favorites) =>
    [
        new Category(Loc.Get("Favorites"), ChannelLists.Favorites(raw, favorites), IsFavorites: true),
        new Category(Loc.Get("AllChannels"), ChannelLists.AllChannels(raw)),
        .. raw,
    ];

    /// <summary>La pastilla a abrir al rehacer la fila: la que se estaba viendo si sigue, si no la primera.</summary>
    public static int TargetIndex(IReadOnlyList<Category> display, bool maintain, string? currentName)
    {
        if (!maintain || currentName is null)
            return 0;
        for (var i = 0; i < display.Count; i++)
        {
            if (display[i].Name == currentName)
                return i;
        }
        return 0;
    }

    public static Channel? FindChannel(IEnumerable<Category> categories, string name) =>
        categories.SelectMany(c => c.Channels).FirstOrDefault(ch => string.Equals(ch.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Tantas columnas como quepan a ~160 dp: cuatro en un movil, siete u ocho en una tele.</summary>
    public static int Columns(int widthPixels, float density) => Math.Max(2, (int)(widthPixels / density / 160));

    /// <summary>
    /// La cruceta en una tarjeta. A los lados el foco se queda en la rejilla (Android lo mandaba a una
    /// pastilla cualquiera, que abria otra categoria); arriba, desde la primera fila, vuelve a la
    /// pastilla de la categoria que se esta viendo.
    /// </summary>
    public static CardKeyAction CardKey(int position, int span, int count, DpadKey key)
    {
        var column = position % span;
        return key switch
        {
            DpadKey.Right => column == span - 1 || position == count - 1 ? CardKeyAction.Stay : CardKeyAction.Pass,
            DpadKey.Left => column == 0 ? CardKeyAction.Stay : CardKeyAction.Pass,
            DpadKey.Up when position < span => CardKeyAction.FocusCategory,
            _ => CardKeyAction.Pass,
        };
    }

    /// <summary>
    /// Atras: primero el buscador (lo escrito, luego el foco); sin nada abierto, se oculta la app o,
    /// en la radio, se vuelve a la tele.
    /// </summary>
    public static HomeBack Back(string searchText, bool searchHasFocus, MediaKind kind = MediaKind.Tv) =>
        searchText.Trim().Length > 0 ? HomeBack.ClearSearch
        : searchHasFocus ? HomeBack.LeaveSearch
        : kind == MediaKind.Radio ? HomeBack.CloseScreen
        : HomeBack.HideApp;

    /// <summary>Texto del ultimo canal visto, o null si no hay (la fila queda invisible).</summary>
    public static string? LastChannelText(string? last, MediaKind kind = MediaKind.Tv) =>
        string.IsNullOrWhiteSpace(last) ? null : Loc.Format(Loc.For("LastChannel", kind), last);

    public static string ChannelsCountText(IEnumerable<Category> raw, MediaKind kind = MediaKind.Tv) =>
        Loc.Format(Loc.For("ChannelsCount", kind), raw.Sum(c => c.Channels.Count));

    /// <summary>El recuento con el idioma del filtro, si filtra: «41 canales · Catalán».</summary>
    public static string ChannelsCountText(IEnumerable<Category> shown, MediaKind kind, string? language) =>
        language is null ? ChannelsCountText(shown, kind) : $"{ChannelsCountText(shown, kind)} · {language}";

    /// <summary>Lo que se ve al abrir una categoria: sus canales y, si es Favoritos vacio, como se llena.</summary>
    public static (IReadOnlyList<Channel> Channels, string? EmptyHint) ShowCategory(IReadOnlyList<Category> display, int index, MediaKind kind = MediaKind.Tv)
    {
        var channels = display[index].Channels;
        return (channels, index == 0 && channels.Count == 0 ? Loc.Get(Loc.For("FavoriteTip", kind)) : null);
    }

    /// <summary>Busqueda por nombre entre todos los canales; sin resultados, lo dice.</summary>
    public static (IReadOnlyList<Channel> Channels, string? EmptyHint) Search(IEnumerable<Category> raw, string text, MediaKind kind = MediaKind.Tv)
    {
        var matches = ChannelLists.Search(raw, text);
        return (matches, matches.Count == 0 ? Loc.Format(Loc.For("NoResults", kind), text) : null);
    }

    /// <summary>Aviso de las listas que no se pudieron bajar, o null si bajaron todas.</summary>
    public static string? FailedListsText(IReadOnlyCollection<string> failed) =>
        failed.Count == 0 ? null : Loc.Format("ListsFailed", string.Join(", ", failed.Select(ChannelLists.ShortUrl)));

    public static string FavoriteToggledText(string channel, bool added) =>
        Loc.Format(added ? "FavoriteAdded" : "FavoriteRemoved", channel);

    /// <summary>
    /// La lista que se le pasa al reproductor para CANAL+ y CANAL-: lo que se ve (la categoria, los
    /// favoritos o la busqueda) si el canal esta ahi; si no (el ultimo canal), todos los canales.
    /// </summary>
    public static IReadOnlyList<Channel> Playlist(IReadOnlyList<Channel> visible, IEnumerable<Category> raw, Channel channel) =>
        IndexOf(visible, channel.Name) >= 0 ? visible : ChannelLists.AllChannels(raw);

    /// <summary>Posicion del canal con ese nombre en lo que se ve, o -1.</summary>
    public static int IndexOf(IReadOnlyList<Channel> channels, string name)
    {
        for (var i = 0; i < channels.Count; i++)
        {
            if (string.Equals(channels[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>El nombre de la tarjeta con su numero de canal delante («5  La Sexta»); sin numero, el nombre.</summary>
    public static string NumberedName(int number, string name) => number > 0 ? $"{number}  {name}" : name;

    /// <summary>
    /// Que canal abrir nada mas arrancar: el de un enlace de fuera (la fila de la tele, el widget, un
    /// acceso directo, un aviso) si lo hay; si no, al encender en frio y si asi esta en Ajustes, el
    /// ultimo que se vio. Null = ninguno, se queda en la lista.
    /// </summary>
    public static string? StartupChannel(string? linkedChannel, bool coldStart, bool startWithLast, string? lastChannel) =>
        !string.IsNullOrWhiteSpace(linkedChannel) ? linkedChannel
        : coldStart && startWithLast && !string.IsNullOrWhiteSpace(lastChannel) ? lastChannel
        : null;

    /// <summary>El programa de la tarjeta («21:00 Telediario»), o null si no hay guia (se oculta).</summary>
    public static string? ProgramText(EpgProgram? program) =>
        program is null ? null : $"{program.StartTime:HH:mm} {program.Title}";
}

/// <summary>Logica de la parrilla: que canales salen, en que orden y como se pinta cada programa.</summary>
public static class GuideLogic
{
    /// <summary>
    /// Toda la guia que hay de cada canal, no solo «ahora» y «luego»: la de TDTChannels trae unos
    /// cuatro dias (unos 60 programas por canal). El tope solo evita una fila sin fin si una guia
    /// viniera rota; las tarjetas se reciclan, asi que no pesa.
    /// </summary>
    public const int ProgramsPerChannel = 200;

    /// <summary>Los canales con guia, cada uno una vez, con los favoritos delante.</summary>
    public static List<Channel> Rows(IEnumerable<Category> categories, ISet<string> favorites, Func<string?, bool> hasGuide)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = categories.SelectMany(c => c.Channels).Where(ch => hasGuide(ch.EpgId) && seen.Add(ch.Name)).ToList();
        return all.Where(c => favorites.Contains(c.Name)).Concat(all.Where(c => !favorites.Contains(c.Name))).ToList();
    }

    /// <summary>
    /// Una medida fija de la parrilla agrandada con la letra del sistema (solo por encima del 100 %);
    /// las medidas que no son fijas (match_parent, wrap_content: negativas) no se tocan.
    /// </summary>
    public static int FontScaled(int size, float fontScale) => fontScale <= 1f || size <= 0 ? size : (int)(size * fontScale);

    /// <summary>Texto con la parrilla vacia: aun cargando o, terminada la carga, sin datos.</summary>
    public static string EmptyText(bool guideLoaded, MediaKind kind = MediaKind.Tv) =>
        Loc.Get(guideLoaded ? Loc.For("GuideEmpty", kind) : "GuideLoading");

    /// <summary>El titulo de la parrilla: «Parrilla» o «Guia de radio».</summary>
    public static string Title(MediaKind kind) => Loc.Get(Loc.For("Guide", kind));

    /// <summary>
    /// Una tarjeta de programa: su hora (con «Ahora» si se esta emitiendo, y el dia delante si no es
    /// hoy: la guia llega a varios dias) y lo que lleva (0..1000).
    /// </summary>
    public static (string Time, bool Current, int Progress) ProgramCell(EpgProgram p, long nowEpochSeconds)
    {
        var current = p.StartEpochSeconds <= nowEpochSeconds && nowEpochSeconds < p.EndEpochSeconds;
        if (!current)
            return (DayPrefix(p, nowEpochSeconds) + p.TimeRange, false, 0);
        var length = Math.Max(1, p.EndEpochSeconds - p.StartEpochSeconds);
        return ($"{Loc.Get("NowLabel")} · {p.TimeRange}", true, (int)(1000 * (nowEpochSeconds - p.StartEpochSeconds) / length));
    }

    /// <summary>«mié. 3 » si el programa empieza otro dia que hoy (hora local); vacio si es hoy.</summary>
    public static string DayPrefix(EpgProgram p, long nowEpochSeconds)
    {
        var today = DateTimeOffset.FromUnixTimeSeconds(nowEpochSeconds).ToLocalTime().Date;
        var day = p.StartTime.Date;
        if (day == today)
            return string.Empty;

        var culture = System.Globalization.CultureInfo.GetCultureInfo(Loc.Language == "es" ? "es-ES" : "en-GB");
        return day.ToString("ddd d", culture) + " · ";
    }

    /// <summary>
    /// Lo que se lee debajo de la parrilla del programa que tiene el foco: canal, hora y titulo y,
    /// en otra linea, la descripcion si la hay.
    /// </summary>
    public static string DetailText(string channelName, EpgProgram p, long nowEpochSeconds)
    {
        var (time, _, _) = ProgramCell(p, nowEpochSeconds);
        var head = Loc.Format("GuideDetail", channelName, $"{time} · {p.Title}");
        return string.IsNullOrWhiteSpace(p.Description) ? head : $"{head}\n{p.Description.Trim()}";
    }
}

/// <summary>Logica de «Acerca de»: la version, el correo y el cambio de idioma.</summary>
public static class AboutLogic
{
    public const string ContactEmail = "jsoladelarosa@gmail.com";

    public static string MailTo => $"mailto:{ContactEmail}";

    /// <summary>«v2026.11.16.0»; «v?» si el sistema no la da o falla al pedirla.</summary>
    public static string VersionText(Func<string?> versionName)
    {
        try
        {
            return $"v{versionName() ?? "?"}";
        }
        catch (Exception)
        {
            return "v?";
        }
    }

    /// <summary>Cambia el idioma y lo guarda; true si ha cambiado (hay que rehacer la pantalla).</summary>
    public static bool UseLanguage(UserPreferences prefs, string language)
    {
        if (Loc.Language == language)
            return false;

        prefs.Language = language;
        Loc.Override = language;
        return true;
    }
}

/// <summary>Logica de Ajustes: anadir y quitar listas de canales.</summary>
public static class SettingsLogic
{
    /// <summary>
    /// Anade una lista. Devuelve la clave del aviso y, si se anadio, las listas nuevas (null si no:
    /// direccion no valida o ya estaba).
    /// </summary>
    public static (string MessageKey, List<string>? Urls) Add(string? text, IReadOnlyList<string> urls)
    {
        var url = (text ?? string.Empty).Trim();
        return ChannelLists.CheckNewList(url, urls) switch
        {
            ChannelLists.NewListCheck.Invalid => ("ListInvalid", null),
            ChannelLists.NewListCheck.Exists => ("ListExists", null),
            _ => ("ListAdded", [.. urls, url]),
        };
    }

    public static List<string> Remove(IEnumerable<string> urls, string url) => urls.Where(u => u != url).ToList();

    /// <summary>Etiqueta de la lista por defecto, o null para las demas.</summary>
    public static string? Label(string url) => url == ChannelCatalog.DefaultListUrl ? Loc.Get("DefaultListLabel") : null;
}
