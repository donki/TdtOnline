using System.Globalization;

namespace TdtOnline.Localization;

/// <summary>Textos en español e ingles (constitucion general seccion 1, constitucion mobile). Sigue al idioma del sistema.</summary>
/// <remarks>
/// Ningun texto lleva emoji (General 6.2): donde hace falta un dibujo va la marca
/// <c>{icon:nombre}</c> y la pantalla la cambia por el icono plano (<see cref="Services.InlineIcons"/>).
/// </remarks>
public static class Loc
{
    private static readonly Dictionary<string, string> English = new()
    {
        ["AppTitle"] = "TDT Online",
        ["Loading"] = "Loading channels…",
        ["LoadFailed"] = "Could not load the channel list. Check the connection and press refresh.",
        ["ChannelsCount"] = "{0} channels",
        ["PlayFailed"] = "This channel cannot be played right now.",
        ["Trying"] = "Trying another stream…",
        ["Refresh"] = "Refresh",
        ["Favorites"] = "Favorites",
        ["AllChannels"] = "All",
        ["SearchHint"] = "Search channel…",
        ["NoResults"] = "No channel matches «{0}».",
        ["Guide"] = "TV guide",
        ["Settings"] = "Settings",
        ["ListsTitle"] = "Channel lists",
        ["ListsHint"] = "Downloaded every time the app starts. The first list sets the order; the others add channels and backup streams. Accepted: tdt-canales JSON, TDTChannels JSON and M3U/M3U8.",
        ["ListUrlHint"] = "https://…/list.m3u8",
        ["ListAdded"] = "List added",
        ["ListInvalid"] = "That is not a valid http(s) address.",
        ["ListExists"] = "That list is already there.",
        ["ListRemoved"] = "List removed",
        ["ListsRestored"] = "Default list restored",
        ["RefreshDone"] = "Lists will be downloaded again now.",
        ["DefaultListLabel"] = "default list",
        ["ListsFailed"] = "Could not download: {0}",
        ["ActionsHint"] = "{icon:refresh} downloads the lists again · {icon:restore} goes back to the default list",
        ["GuideEmpty"] = "No programme guide available right now.",
        ["GuideLoading"] = "Loading the programme guide…",
        ["NowLabel"] = "Now",
        ["FavoriteAdded"] = "Added to favorites: {0}",
        ["FavoriteRemoved"] = "Removed from favorites: {0}",
        ["FavoriteTip"] = "No favorites yet. Tap the star on a channel, or hold OK on the remote, to add it here.",
        ["LastChannel"] = "Last watched: {0}",
        ["About"] = "About",
        ["AboutTitle"] = "About",
        ["AboutDescription"] = "The DTT channels and the radio stations over the internet, on the phone, the tablet and Android TV.",
        ["Publisher"] = "Socratic",
        ["ContactTitle"] = "Contact",
        ["ContactHint"] = "Questions, bugs and ideas are welcome.",
        ["SectionLanguage"] = "Language",
        ["LanguageHint"] = "The language applies right away.",
        ["SpanishButton"] = "{icon:flag_es} Español",
        ["EnglishButton"] = "{icon:flag_us} English",
        ["PrivacyTitle"] = "Privacy",
        ["PrivacyText"] = "TDT Online downloads the channel list from {0} (github.com/donki/tdt-canales, built from TDTChannels and Free-TV, community lists with the streams each broadcaster publishes openly) plus any list you add in Settings, and just opens them: it hosts and relays nothing. For DMAX, which publishes no fixed address, it asks the broadcaster's own service for the live stream each time, exactly as its website does, with no account. The radio stations come from github.com/donki/tdt-canales too (or, if it cannot be reached, straight from TDTChannels) and the TV and radio guides from TDTChannels, through the copy that github.com/donki/tdt-canales publishes every three hours at donki.github.io/tdt-canales (or, if it cannot be reached, straight from tdtchannels.com). Only open, unencrypted streams are listed. Favorites and the last channel stay on the device. There are no accounts, no ads and no analytics.",
        ["LicenseTitle"] = "License",
        ["LicenseText"] = "Free software released under the MIT license. The source code can be used, studied and modified by anyone. Third-party components and their licenses are listed in THIRD-PARTY-NOTICES.md.",
        ["LicenseLine"] = "MIT License · Copyright © 2026 Socratic",
        ["LegalTitle"] = "Legal notice",
        ["LegalText1"] = "This software is provided \"as is\", without warranty of any kind, express or implied.",
        ["LegalText2"] = "In no event shall the authors be liable for any claim, damages or other liability arising from the use of this software.",
        ["WarningText"] = "{icon:warning} Use at your own risk",
        ["UnexpectedError"] = "Something went wrong. It has been logged.",
        ["Close"] = "Close",
        ["NowPlaying"] = "Now: {0}",
        ["Radio"] = "Radio",
        ["Tv"] = "TV",
        ["FilterTitle"] = "Filter",
        ["FilterWhat"] = "Show",
        ["FilterLanguage"] = "Language",
        ["AllLanguages"] = "All languages",
        ["LoadingRadio"] = "Loading stations…",
        ["LoadFailedRadio"] = "Could not load the station list. Check the connection and press refresh.",
        ["ChannelsCountRadio"] = "{0} stations",
        ["PlayFailedRadio"] = "This station cannot be played right now.",
        ["SearchHintRadio"] = "Search station…",
        ["NoResultsRadio"] = "No station matches «{0}».",
        ["GuideRadio"] = "Radio guide",
        ["GuideEmptyRadio"] = "No radio guide available right now.",
        ["FavoriteTipRadio"] = "No favorite stations yet. Tap the star on a station, or hold OK on the remote, to add it here.",
        ["LastChannelRadio"] = "Last heard: {0}",
        ["RadioBackground"] = "The station keeps playing if you leave the app; come back and press back to stop it.",
        ["GuideDetail"] = "{0} · {1}",
    };

    private static readonly Dictionary<string, string> Spanish = new()
    {
        ["AppTitle"] = "TDT Online",
        ["Loading"] = "Cargando canales…",
        ["LoadFailed"] = "No se ha podido cargar la lista de canales. Comprueba la conexión y pulsa actualizar.",
        ["ChannelsCount"] = "{0} canales",
        ["PlayFailed"] = "Este canal no se puede ver ahora mismo.",
        ["Trying"] = "Probando otra emisión…",
        ["Refresh"] = "Actualizar",
        ["Favorites"] = "Favoritos",
        ["AllChannels"] = "Todos",
        ["SearchHint"] = "Buscar canal…",
        ["NoResults"] = "Ningún canal coincide con «{0}».",
        ["Guide"] = "Parrilla",
        ["Settings"] = "Ajustes",
        ["ListsTitle"] = "Listas de canales",
        ["ListsHint"] = "Se descargan cada vez que arranca la aplicación. La primera manda en el orden; las demás añaden canales y emisiones de repuesto. Se admiten JSON de tdt-canales, JSON de TDTChannels y M3U/M3U8.",
        ["ListUrlHint"] = "https://…/lista.m3u8",
        ["ListAdded"] = "Lista añadida",
        ["ListInvalid"] = "Eso no es una dirección http(s) válida.",
        ["ListExists"] = "Esa lista ya está.",
        ["ListRemoved"] = "Lista quitada",
        ["ListsRestored"] = "Lista por defecto restaurada",
        ["RefreshDone"] = "Las listas se descargan de nuevo ahora.",
        ["DefaultListLabel"] = "lista por defecto",
        ["ListsFailed"] = "No se ha podido descargar: {0}",
        ["ActionsHint"] = "{icon:refresh} vuelve a descargar las listas · {icon:restore} vuelve a la lista por defecto",
        ["GuideEmpty"] = "Ahora mismo no hay guía de programación.",
        ["GuideLoading"] = "Cargando la guía de programación…",
        ["NowLabel"] = "Ahora",
        ["FavoriteAdded"] = "Añadido a favoritos: {0}",
        ["FavoriteRemoved"] = "Eliminado de favoritos: {0}",
        ["FavoriteTip"] = "Aún no hay favoritos. Toca la estrella de un canal, o mantén pulsado OK en el mando, para traerlo aquí.",
        ["LastChannel"] = "Último canal: {0}",
        ["About"] = "Acerca de",
        ["AboutTitle"] = "Acerca de",
        ["AboutDescription"] = "Los canales de la TDT y las emisoras de radio por internet, en el móvil, la tablet y Android TV.",
        ["Publisher"] = "Socratic",
        ["ContactTitle"] = "Contacto",
        ["ContactHint"] = "Dudas, fallos e ideas son bienvenidos.",
        ["SectionLanguage"] = "Idioma",
        ["LanguageHint"] = "El idioma se aplica de inmediato.",
        ["SpanishButton"] = "{icon:flag_es} Español",
        ["EnglishButton"] = "{icon:flag_us} English",
        ["PrivacyTitle"] = "Privacidad",
        ["PrivacyText"] = "TDT Online descarga la lista de canales de {0} (github.com/donki/tdt-canales, generada a partir de TDTChannels y Free-TV, listas de la comunidad con las emisiones que cada cadena publica en abierto) y las listas que añadas en Ajustes, y se limita a abrirlas: no aloja ni reemite nada. Para DMAX, que no publica dirección fija, pide la emisión al servicio de la propia cadena cada vez, igual que hace su web, sin cuenta alguna. Las emisoras de radio salen también de github.com/donki/tdt-canales (o, si no se llega, directamente de TDTChannels) y la guía de la tele y de la radio, de TDTChannels, a través de la copia que github.com/donki/tdt-canales publica cada tres horas en donki.github.io/tdt-canales (o, si no se llega, directamente de tdtchannels.com). Solo se listan emisiones abiertas y sin cifrar. Los favoritos y el último canal se quedan en el dispositivo. No hay cuentas, ni anuncios, ni analítica.",
        ["LicenseTitle"] = "Licencia",
        ["LicenseText"] = "Software libre publicado bajo la licencia MIT. Cualquiera puede usar, estudiar y modificar el código fuente. Los componentes de terceros y sus licencias están en THIRD-PARTY-NOTICES.md.",
        ["LicenseLine"] = "MIT License · Copyright © 2026 Socratic",
        ["LegalTitle"] = "Aviso legal",
        ["LegalText1"] = "Este software se entrega «tal cual», sin garantías de ningún tipo, expresas o implícitas.",
        ["LegalText2"] = "En ningún caso los autores serán responsables de reclamaciones, daños u otras responsabilidades derivadas del uso de este software.",
        ["WarningText"] = "{icon:warning} Uso bajo su propio riesgo",
        ["UnexpectedError"] = "Algo ha fallado. Queda registrado.",
        ["Close"] = "Cerrar",
        ["NowPlaying"] = "Ahora: {0}",
        ["Radio"] = "Radio",
        ["Tv"] = "Tele",
        ["FilterTitle"] = "Filtrar",
        ["FilterWhat"] = "Qué ver",
        ["FilterLanguage"] = "Idioma",
        ["AllLanguages"] = "Todos los idiomas",
        ["LoadingRadio"] = "Cargando emisoras…",
        ["LoadFailedRadio"] = "No se ha podido cargar la lista de emisoras. Comprueba la conexión y pulsa actualizar.",
        ["ChannelsCountRadio"] = "{0} emisoras",
        ["PlayFailedRadio"] = "Esta emisora no se puede escuchar ahora mismo.",
        ["SearchHintRadio"] = "Buscar emisora…",
        ["NoResultsRadio"] = "Ninguna emisora coincide con «{0}».",
        ["GuideRadio"] = "Guía de radio",
        ["GuideEmptyRadio"] = "Ahora mismo no hay guía de radio.",
        ["FavoriteTipRadio"] = "Aún no hay emisoras favoritas. Toca la estrella de una emisora, o mantén pulsado OK en el mando, para traerla aquí.",
        ["LastChannelRadio"] = "Última emisora: {0}",
        ["RadioBackground"] = "La emisora sigue sonando si sales de la aplicación; vuelve y pulsa atrás para pararla.",
        ["GuideDetail"] = "{0} · {1}",
    };

    /// <summary>Idioma elegido en «Acerca de» («es» / «en»); vacio = el del sistema.</summary>
    public static string Override { get; set; } = string.Empty;

    public static string Language =>
        Override.Length > 0 ? Override : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";

    public static string Get(string key)
    {
        var table = Language == "es" ? Spanish : English;
        return table.TryGetValue(key, out var value) ? value : English.GetValueOrDefault(key, string.Empty);
    }

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>
    /// El texto de la radio si lo hay («ChannelsCount» → «ChannelsCountRadio»: «emisoras» en vez de
    /// «canales»); si no, el comun.
    /// </summary>
    public static string For(string key, Models.MediaKind kind) =>
        kind == Models.MediaKind.Radio && English.ContainsKey(key + "Radio") ? key + "Radio" : key;
}
