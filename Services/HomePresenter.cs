using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// Codigos de tecla de Android que mira la aplicacion. En la app salen de <c>Android.Views.Keycode</c>;
/// en las pruebas (sin Android) son los mismos numeros del SDK.
/// </summary>
public static class KeyCodes
{
#if ANDROID
    public const int DpadUp = (int)Android.Views.Keycode.DpadUp;
    public const int DpadDown = (int)Android.Views.Keycode.DpadDown;
    public const int DpadLeft = (int)Android.Views.Keycode.DpadLeft;
    public const int DpadRight = (int)Android.Views.Keycode.DpadRight;
    public const int Menu = (int)Android.Views.Keycode.Menu;
    public const int ButtonY = (int)Android.Views.Keycode.ButtonY;
    public const int Info = (int)Android.Views.Keycode.Info;
    public const int ProgRed = (int)Android.Views.Keycode.ProgRed;
    public const int ProgYellow = (int)Android.Views.Keycode.ProgYellow;
    public const int ChannelUp = (int)Android.Views.Keycode.ChannelUp;
    public const int ChannelDown = (int)Android.Views.Keycode.ChannelDown;
    public const int PageUp = (int)Android.Views.Keycode.PageUp;
    public const int PageDown = (int)Android.Views.Keycode.PageDown;
    public const int Num0 = (int)Android.Views.Keycode.Num0;
    public const int Num9 = (int)Android.Views.Keycode.Num9;
    public const int Numpad0 = (int)Android.Views.Keycode.Numpad0;
    public const int Numpad9 = (int)Android.Views.Keycode.Numpad9;
    public const int Search = (int)Android.Views.Keycode.Search;
    // Solo es el numero: la version (Android 9) se mira al atender la tecla, en HomePresenter.KeyDown.
#pragma warning disable CA1416
    public const int Refresh = (int)Android.Views.Keycode.Refresh;
#pragma warning restore CA1416
#else
    public const int DpadUp = 19;
    public const int DpadDown = 20;
    public const int DpadLeft = 21;
    public const int DpadRight = 22;
    public const int Menu = 82;
    public const int ButtonY = 100;
    public const int Info = 165;
    public const int ProgRed = 183;
    public const int ProgYellow = 185;
    public const int ChannelUp = 166;
    public const int ChannelDown = 167;
    public const int PageUp = 92;
    public const int PageDown = 93;
    public const int Num0 = 7;
    public const int Num9 = 16;
    public const int Numpad0 = 144;
    public const int Numpad9 = 153;
    public const int Search = 84;
    public const int Refresh = 285;
#endif

    /// <summary>La tecla de la cruceta que es, o <see cref="DpadKey.Other"/>.</summary>
    public static DpadKey Dpad(int keyCode) => keyCode switch
    {
        DpadLeft => DpadKey.Left,
        DpadRight => DpadKey.Right,
        DpadUp => DpadKey.Up,
        DpadDown => DpadKey.Down,
        _ => DpadKey.Other,
    };
}

/// <summary>Lo que la pantalla principal tiene que pintar o hacer en Android; lo implementa <c>MainActivity</c>.</summary>
public interface IHomeView
{
    /// <summary>Lo escrito en el buscador, tal cual.</summary>
    string SearchText { get; }

    bool SearchHasFocus { get; }

    /// <summary>Alguna de las dos listas esta en un pase de layout: no se les puede notificar nada.</summary>
    bool IsComputingLayout { get; }

    void RunOnUi(Action action);

    /// <summary>Lo vuelve a intentar en el siguiente ciclo de la interfaz.</summary>
    void Post(Action action);

    void SetTexts(string title, string searchHint);

    void SetStatus(string text);

    void ShowMessage(string text, bool longDuration);

    void ShowCategories(IReadOnlyList<Category> categories);

    /// <summary>El filtro: tele o radio y el idioma (<paramref name="selected"/> = el elegido en <paramref name="languages"/>).</summary>
    void ShowFilter(MediaKind kind, IReadOnlyList<LanguageOption> languages, int selected);

    /// <summary>El boton del filtro se marca si hay un idioma elegido.</summary>
    void MarkFilter(bool active);

    void MarkCategory(int index);

    /// <summary>Pone los canales en la rejilla y la sube al principio.</summary>
    void ShowChannels(IReadOnlyList<Channel> channels);

    /// <summary>Vuelve a pintar las tarjetas (ha llegado la guia).</summary>
    void RefreshCards();

    /// <summary>El aviso de debajo de la rejilla; null = oculto.</summary>
    void ShowHint(string? hint);

    /// <summary>La fila del ultimo canal; null = invisible.</summary>
    void ShowLastChannel(string? text);

    /// <summary>Lleva el foco a la tarjeta de esa posicion (con su segundo intento).</summary>
    void FocusCardAt(int position);

    void ClearSearch();

    /// <summary>Cierra el teclado, quita el foco al buscador y lo pasa a la rejilla.</summary>
    void LeaveSearch();

    void HideApp();

    /// <param name="playlist">La lista desde la que se abre (para CANAL+ y CANAL- en el reproductor).</param>
    void OpenPlayer(Channel channel, IReadOnlyList<Channel> playlist);

    void OpenAbout();

    void OpenGuide();

    /// <summary>Abre la pantalla de la radio (desde la tele).</summary>
    void OpenRadio();

    /// <summary>Cierra esta pantalla (la radio) y se vuelve a la tele.</summary>
    void Close();

    /// <summary>Lo que se va marcando con las cifras del mando («12»); null = oculto.</summary>
    void ShowNumberEntry(string? typed);

    /// <summary>Que llame a <see cref="HomePresenter.NumberTimeout"/> pasado ese tiempo (sustituye al anterior).</summary>
    void ScheduleNumberTimeout(TimeSpan after);

    /// <summary>Abre el reconocimiento de voz del sistema; false si el dispositivo no tiene.</summary>
    bool StartVoiceSearch();

    /// <summary>Lleva el foco al buscador y abre el teclado.</summary>
    void FocusSearch();

    /// <summary>
    /// Ha cambiado lo que se enseña fuera de la app (favoritos, ultimo canal, la lista): la fila de la
    /// pantalla de inicio de la tele, el widget y los accesos directos.
    /// </summary>
    void SurfacesChanged(IReadOnlyList<Category> raw);
}

/// <summary>
/// El estado de la pantalla principal (categorias, rejilla, buscador, ultimo canal, atras y teclas)
/// sin Android, para probarlo (General 8.6). La actividad solo pinta y pasa los toques.
/// </summary>
public sealed class HomePresenter
{
    private readonly IHomeView _view;
    private readonly ChannelCatalog _catalog;
    private readonly UserPreferences _prefs;
    private readonly EpgService _epg;
    private readonly MediaKind _kind;

    private IReadOnlyList<Category> _raw = [];

    /// <summary>Lo de <see cref="_raw"/> en el idioma del filtro (o todo si no filtra).</summary>
    private IReadOnlyList<Category> _filtered = [];
    private List<Category> _display = [];
    private IReadOnlyList<Channel> _visible = [];
    private int _loadedListsVersion;

    /// <summary>El canal que se abrio en el reproductor, para devolverle el foco al volver.</summary>
    private Channel? _lastPlayed;

    /// <summary>Los canales con su numero (el de «Todos», en el idioma del filtro).</summary>
    private IReadOnlyList<Channel> _numbered = [];
    private Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);
    private readonly DigitEntry _digits = new();

    /// <summary>Un canal que abrir en cuanto llegue la lista (un enlace de fuera o el ultimo al encender).</summary>
    private string? _pendingOpen;

    /// <param name="prefs">Las de la tele o las de la radio (<see cref="UserPreferences.For"/>): cada una con sus favoritos.</param>
    public HomePresenter(IHomeView view, ChannelCatalog catalog, UserPreferences prefs, EpgService epg)
    {
        _view = view;
        _catalog = catalog;
        _prefs = prefs;
        _epg = epg;
        _kind = catalog.Kind;
        Loc.Override = prefs.Language;
        _loadedListsVersion = prefs.ListsVersion;
    }

    public int SelectedCategory { get; private set; }

    public IReadOnlyList<Category> DisplayCategories => _display;

    /// <summary>Los canales que hay ahora en la rejilla.</summary>
    public IReadOnlyList<Channel> Visible => _visible;

    private string SearchText => (_view.SearchText ?? string.Empty).Trim();

    /// <summary>Al crear la pantalla: textos, avisos de la guia y de la lista, y la primera carga.</summary>
    public Task StartAsync()
    {
        SetTexts();
        _epg.EpgLoaded += () => _view.RunOnUi(_view.RefreshCards);
        // Ha terminado la comprobacion de Free-TV: entran los canales que faltaban.
        _catalog.Updated += categories => _view.RunOnUi(() => OnCatalogUpdated(categories));
        return Task.WhenAll(LoadAsync(forceRefresh: false), _epg.LoadAsync());
    }

    public void OnCatalogUpdated(IReadOnlyList<Category> categories)
    {
        _raw = categories;
        Rebuild(maintainCategory: true);
        ShowCount();
    }

    /// <summary>El idioma del filtro, si filtra en esta lista; null si no.</summary>
    private string? ActiveLanguage =>
        LanguageFilter.IsActive(_raw, _prefs.ChannelLanguage) ? _prefs.ChannelLanguage : null;

    private void ShowCount()
    {
        var language = ActiveLanguage;
        _view.SetStatus(HomeLogic.ChannelsCountText(_filtered, _kind, language is null ? null : LanguageFilter.Name(language, _catalog.LanguageNames)));
        _view.MarkFilter(language is not null);
    }

    /// <summary>El boton del filtro: tele o radio y los idiomas que hay en esta lista.</summary>
    public void OpenFilter()
    {
        var options = LanguageFilter.Options(_raw, _catalog.LanguageNames, _kind);
        _view.ShowFilter(_kind, options, LanguageFilter.IndexOf(options, ActiveLanguage));
    }

    /// <summary>
    /// Lo elegido en el filtro. El idioma se guarda para las dos (tele y radio); si se cambia de una a
    /// otra, se abre la otra pantalla, que ya lo aplica.
    /// </summary>
    public void ChooseFilter(MediaKind kind, string? language)
    {
        _prefs.ChannelLanguage = language ?? string.Empty;
        if (kind != _kind)
        {
            SwitchMedia();
            return;
        }
        Rebuild(maintainCategory: true);
        ShowCount();
    }

    /// <summary>El titulo y el buscador: «TDT Online» y «Buscar canal…» o «Radio» y «Buscar emisora…».</summary>
    private void SetTexts() =>
        _view.SetTexts(Loc.Get(_kind == MediaKind.Radio ? "Radio" : "AppTitle"), Loc.Get(Loc.For("SearchHint", _kind)));

    /// <summary>
    /// El boton de la radio de la cabecera: en la tele abre la radio; en la radio, vuelve a la tele.
    /// </summary>
    public void SwitchMedia()
    {
        if (_kind == MediaKind.Radio)
            _view.Close();
        else
            _view.OpenRadio();
    }

    /// <summary>
    /// Al volver a la pantalla: el idioma, el ultimo canal, recargar si en Ajustes cambiaron las
    /// listas y, si no, rehacer las categorias (por los favoritos del reproductor) y devolver el foco
    /// a la tarjeta del canal que se acaba de ver.
    /// </summary>
    public Task ResumeAsync()
    {
        ApplyLanguage();
        UpdateLastChannel();

        // Las listas de Ajustes son las de la tele; la radio tiene la suya.
        if (_kind == MediaKind.Tv && _prefs.ListsVersion != _loadedListsVersion)
        {
            _loadedListsVersion = _prefs.ListsVersion;
            return LoadAsync(forceRefresh: true);
        }

        if (_raw.Count > 0)
        {
            Rebuild(maintainCategory: true);
            ShowCount();   // el filtro de idioma pudo cambiarse en la otra pantalla
            // Los favoritos pudieron cambiar en el reproductor: la fila de la tele, el widget y los accesos.
            if (_kind == MediaKind.Tv)
                _view.SurfacesChanged(_raw);
        }

        RestoreFocusToLastPlayed();
        return Task.CompletedTask;
    }

    private void RestoreFocusToLastPlayed()
    {
        if (_lastPlayed is null)
            return;

        // Con CANAL+ y CANAL- se puede haber cambiado de canal en el reproductor: el foco va al ultimo visto.
        var name = string.IsNullOrWhiteSpace(_prefs.LastChannel) ? _lastPlayed.Name : _prefs.LastChannel;
        var position = HomeLogic.IndexOf(_visible, name);
        if (position < 0)
            position = HomeLogic.IndexOf(_visible, _lastPlayed.Name);
        if (position >= 0)
            _view.FocusCardAt(position);
    }

    /// <summary>
    /// Vuelve a poner los textos fijos en el idioma elegido: al cambiarlo en «Acerca de» y volver, el
    /// buscador y el recuento se quedaban en el anterior (2026-09-29).
    /// </summary>
    private void ApplyLanguage()
    {
        Loc.Override = _prefs.Language;
        SetTexts();
        // El recuento, en su idioma, lo pone ResumeAsync tras rehacer la lista (o la recarga).
    }

    private void UpdateLastChannel() => _view.ShowLastChannel(HomeLogic.LastChannelText(_prefs.LastChannel, _kind));

    /// <summary>Toque en la fila del ultimo canal: se vuelve a abrir.</summary>
    public void PlayLastChannel()
    {
        var last = _prefs.LastChannel;
        if (string.IsNullOrWhiteSpace(last))
            return;

        if (HomeLogic.FindChannel(_raw, last) is { } channel)
            Play(channel);
    }

    /// <summary>
    /// Abre ese canal: ya, si la lista esta cargada; si no, en cuanto llegue. Un nombre que no esta en
    /// la lista no hace nada (el canal ya no existe).
    /// </summary>
    public void Open(string channelName)
    {
        if (_raw.Count == 0)
        {
            _pendingOpen = channelName;
            return;
        }

        _pendingOpen = null;
        if (HomeLogic.FindChannel(_raw, channelName) is { } channel)
            Play(channel);
    }

    public async Task LoadAsync(bool forceRefresh)
    {
        _view.SetStatus(Loc.Get(Loc.For("Loading", _kind)));
        try
        {
            _raw = await _catalog.LoadAsync(forceRefresh);
            Rebuild(maintainCategory: false);
            ShowCount();
            if (_kind == MediaKind.Tv)
                _view.SurfacesChanged(_raw);
            if (_pendingOpen is { } pending && _raw.Count > 0)
                Open(pending);

            if (HomeLogic.FailedListsText(_catalog.FailedLists) is { } failed)
                _view.ShowMessage(failed, longDuration: true);
            if (_raw.Count == 0)
                _view.SetStatus(Loc.Get(Loc.For("LoadFailed", _kind)));
        }
        catch (Exception)
        {
            _view.SetStatus(Loc.Get(Loc.For("LoadFailed", _kind)));
        }
    }

    private void Rebuild(bool maintainCategory)
    {
        var currentName = SelectedCategory >= 0 && SelectedCategory < _display.Count ? _display[SelectedCategory].Name : null;

        // Favoritos (siempre el primero, aunque este vacio), Todos y las categorias de las listas, en el
        // idioma del filtro (que pudo cambiarse en la otra pantalla).
        _filtered = LanguageFilter.Apply(_raw, _prefs.ChannelLanguage);
        _numbered = ChannelLists.AllChannels(_filtered);
        _numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < _numbered.Count; i++)
            _numbers.TryAdd(_numbered[i].Name, i + 1);
        _display = HomeLogic.DisplayCategories(_filtered, _prefs.GetFavorites());
        _view.ShowCategories(_display);
        ShowCategory(HomeLogic.TargetIndex(_display, maintainCategory, currentName));
    }

    /// <summary>Abre una pastilla (tocada, o con el foco encima en la tele).</summary>
    public void ShowCategory(int index)
    {
        if (index < 0 || index >= _display.Count)
            return;

        // Si alguna de las dos listas esta en un pase de layout, se vuelve a intentar en el
        // siguiente ciclo: notificar cambios ahora es justo lo que tumba la aplicacion.
        if (_view.IsComputingLayout)
        {
            _view.Post(() => ShowCategory(index));
            return;
        }

        SelectedCategory = index;
        _view.MarkCategory(index);

        if (SearchText.Length > 0)
        {
            // Con texto en el buscador manda la busqueda; la categoria queda marcada para cuando se borre.
            ApplySearch();
            return;
        }

        // Favoritos vacio: se explica como se llena, en vez de dejar la rejilla en blanco.
        var (channels, hint) = HomeLogic.ShowCategory(_display, index, _kind);
        ShowChannels(channels, hint);
    }

    /// <summary>Filtra por nombre entre todos los canales; sin texto, vuelve a la categoria elegida.</summary>
    public void ApplySearch()
    {
        var text = SearchText;
        if (text.Length == 0)
        {
            ShowCategory(SelectedCategory);
            return;
        }

        var (matches, hint) = HomeLogic.Search(_filtered, text, _kind);
        ShowChannels(matches, hint);
    }

    private void ShowChannels(IReadOnlyList<Channel> channels, string? hint)
    {
        _visible = channels;
        _view.ShowChannels(channels);
        _view.ShowHint(hint);
    }

    /// <summary>
    /// Atras (constitucion mobile 7): primero cierra el buscador (borra lo escrito o le quita el foco)
    /// y, si no hay nada abierto, oculta la aplicacion sin cerrarla (en la radio, vuelve a la tele).
    /// </summary>
    public void Back()
    {
        var back = HomeLogic.Back(SearchText, _view.SearchHasFocus, _kind);
        if (back == HomeBack.HideApp)
        {
            _view.HideApp();
            return;
        }

        if (back == HomeBack.CloseScreen)
        {
            _view.Close();
            return;
        }

        if (back == HomeBack.ClearSearch)
            _view.ClearSearch();
        _view.LeaveSearch();
    }

    /// <summary>La cruceta en una tarjeta (ver <see cref="HomeLogic.CardKey"/>).</summary>
    public CardKeyAction CardKey(int position, int span, int keyCode) =>
        HomeLogic.CardKey(position, span, _visible.Count, KeyCodes.Dpad(keyCode));

    /// <summary>Lo que se pinta en una tarjeta ademas del logotipo: el nombre con su numero, el favorito y el programa.</summary>
    public (bool IsFavorite, string? Program, string Name) Card(Channel channel) =>
        (_prefs.IsFavorite(channel.Name), HomeLogic.ProgramText(_epg.GetCurrentProgram(channel.EpgId)),
            HomeLogic.NumberedName(_numbers.GetValueOrDefault(channel.Name), channel.Name));

    public void ToggleFavorite(Channel channel)
    {
        var isFav = _prefs.ToggleFavorite(channel.Name);
        _view.ShowMessage(HomeLogic.FavoriteToggledText(channel.Name, isFav), longDuration: false);
        Rebuild(maintainCategory: true);
        if (_kind == MediaKind.Tv)
            _view.SurfacesChanged(_raw);
    }

    /// <summary>Una cifra del mando: con todas las cifras (o al pasar un momento) se abre ese canal.</summary>
    public void Digit(int digit)
    {
        if (_numbered.Count == 0)
            return;

        if (_digits.Push(digit, _numbered.Count) is { } number)
        {
            OpenNumber(number);
            return;
        }

        if (_digits.IsActive)
        {
            _view.ShowNumberEntry(_digits.Typed);
            _view.ScheduleNumberTimeout(DigitEntry.Timeout);
        }
    }

    /// <summary>Paso el momento sin mas cifras: al canal marcado.</summary>
    public void NumberTimeout()
    {
        if (_digits.Finish() is { } number)
            OpenNumber(number);
        else
            _view.ShowNumberEntry(null);
    }

    private void OpenNumber(int number)
    {
        _view.ShowNumberEntry(null);
        if (ChannelNumbers.At(_numbered, number) is { } channel)
            Play(channel);
        else
            _view.ShowMessage(Loc.Format("NoChannelNumber", number), longDuration: false);
    }

    /// <summary>El microfono (el boton de la cabecera o el del mando): voz si hay; si no, el teclado.</summary>
    public void VoiceSearch()
    {
        if (!_view.StartVoiceSearch())
            _view.FocusSearch();
    }

    public void Play(Channel channel)
    {
        _lastPlayed = channel;
        _prefs.LastChannel = channel.Name;
        UpdateLastChannel();
        _view.OpenPlayer(channel, HomeLogic.Playlist(_visible, _filtered, channel));
        if (_kind == MediaKind.Tv)
            _view.SurfacesChanged(_raw);
    }

    /// <summary>Las teclas del mando de la pantalla; true = atendida.</summary>
    public bool KeyDown(int keyCode, int sdk)
    {
        if (keyCode == KeyCodes.Info)
        {
            _view.OpenAbout();
            return true;
        }

        if (ChannelNumbers.DigitOf(keyCode) is var digit and >= 0 && !_view.SearchHasFocus)
        {
            Digit(digit);
            return true;
        }

        // El boton de buscar del mando (o el del microfono, que llega como buscar): buscar hablando.
        if (keyCode == KeyCodes.Search)
        {
            VoiceSearch();
            return true;
        }

        // El boton rojo del mando abre la parrilla (el de «guia» se lo queda el sistema en Android TV).
        if (keyCode == KeyCodes.ProgRed)
        {
            _view.OpenGuide();
            return true;
        }

        // En la tele, el boton de «menu» o el de refrescar del mando vuelve a bajar la lista.
        if (keyCode == KeyCodes.Menu || (sdk >= 28 && keyCode == KeyCodes.Refresh))
        {
            _ = LoadAsync(forceRefresh: true);
            _ = _epg.LoadAsync(forceRefresh: true);
            return true;
        }

        return false;
    }
}
