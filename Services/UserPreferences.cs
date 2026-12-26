namespace TdtOnline.Services;

/// <summary>
/// Guarda las preferencias locales del usuario: canales favoritos y ultimo canal visto.
/// Procesamiento 100% local en el dispositivo (sin servidores ni cuentas).
/// </summary>
/// <remarks>
/// La radio lleva sus propios favoritos y su ultima emisora (<see cref="RadioScope"/>): una emisora
/// y un canal pueden llamarse igual. El idioma y las listas de Ajustes son de toda la aplicacion.
/// </remarks>
public sealed class UserPreferences
{
    /// <summary>El fichero de SharedPreferences de la aplicacion.</summary>
    public const string PrefsName = "tdt_preferences";
    private const string KeyFavorites = "favorites_list";
    private const string KeyLastChannel = "last_channel_name";
    private const string KeyLanguage = "language";
    private const string KeyLists = "list_urls";
    private const string KeyListsVersion = "list_urls_version";
    private const string KeyRadioTip = "radio_tip_shown";
    private const string KeyChannelLanguage = "channel_language";
    private const string KeyStartWithLast = "start_with_last_channel";
    private const string KeyCardPreview = "card_preview";
    private const string KeyTvHomeChannel = "tv_home_channel_id";
    private const string KeyTvHomeSignature = "tv_home_signature";

    /// <summary>El ambito de las preferencias de la radio.</summary>
    public const string RadioScope = "radio";

    private readonly IPreferenceStore _prefs;
    private readonly string _favoritesKey;
    private readonly string _lastChannelKey;

    public event Action<string, bool>? FavoriteChanged;

#if ANDROID
    public UserPreferences(Android.Content.Context context, Models.MediaKind kind = Models.MediaKind.Tv) : this(new SharedPreferencesStore(context, PrefsName), ScopeFor(kind))
    {
    }
#endif

    /// <param name="scope">Vacio para la tele; <see cref="RadioScope"/> para la radio.</param>
    public UserPreferences(IPreferenceStore store, string scope = "")
    {
        _prefs = store;
        var suffix = scope.Length == 0 ? string.Empty : "_" + scope;
        _favoritesKey = KeyFavorites + suffix;
        _lastChannelKey = KeyLastChannel + suffix;
    }

    /// <summary>Las de la tele o las de la radio.</summary>
    public static UserPreferences For(IPreferenceStore store, Models.MediaKind kind) => new(store, ScopeFor(kind));

    /// <summary>El ambito de las preferencias: vacio en la tele, <see cref="RadioScope"/> en la radio.</summary>
    public static string ScopeFor(Models.MediaKind kind) => kind == Models.MediaKind.Radio ? RadioScope : string.Empty;

    /// <summary>El filtro de idioma de los canales (ISO 639-3); vacio = todos. El mismo para la tele y la radio.</summary>
    public string ChannelLanguage
    {
        get => _prefs.GetString(KeyChannelLanguage, string.Empty) ?? string.Empty;
        set => _prefs.PutString(KeyChannelLanguage, value ?? string.Empty);
    }

    /// <summary>Idioma elegido en «Acerca de»; vacio = el del sistema.</summary>
    public string Language
    {
        get => _prefs.GetString(KeyLanguage, string.Empty) ?? string.Empty;
        set => _prefs.PutString(KeyLanguage, value);
    }

    /// <summary>
    /// Direcciones de las listas de canales, en orden (la primera manda). Vacio nunca: si el usuario
    /// las borra todas, vuelve la de tdt-canales.
    /// </summary>
    public IReadOnlyList<string> ListUrls
    {
        get => ChannelLists.ParseListUrls(_prefs.GetString(KeyLists, null));
        set
        {
            _prefs.PutString(KeyLists, string.Join('\n', value));
            BumpListsVersion();
        }
    }

    /// <summary>Sube cada vez que cambian las listas o se pide un refresco: la pantalla principal recarga si lo ve distinto.</summary>
    public int ListsVersion => _prefs.GetInt(KeyListsVersion, 0);

    public void BumpListsVersion() => _prefs.PutInt(KeyListsVersion, ListsVersion + 1);

    public HashSet<string> GetFavorites()
    {
        var set = _prefs.GetStringSet(_favoritesKey);
        return set is not null ? new HashSet<string>(set, StringComparer.OrdinalIgnoreCase) : [];
    }

    public bool IsFavorite(string channelName)
    {
        if (string.IsNullOrWhiteSpace(channelName))
            return false;

        return GetFavorites().Contains(channelName);
    }

    public bool ToggleFavorite(string channelName)
    {
        if (string.IsNullOrWhiteSpace(channelName))
            return false;

        var set = GetFavorites();
        var isNowFavorite = ChannelLists.ToggleFavorite(set, channelName);

        _prefs.PutStringSet(_favoritesKey, set);
        FavoriteChanged?.Invoke(channelName, isNowFavorite);
        return isNowFavorite;
    }

    /// <summary>
    /// Al abrir la aplicacion se pone el ultimo canal, como una tele al encenderla. Mientras el
    /// usuario no lo cambie en Ajustes vale <paramref name="byDefault"/>: si en una tele, no en el movil.
    /// </summary>
    public bool StartWithLastChannel(bool byDefault) => _prefs.GetInt(KeyStartWithLast, -1) is var v && v >= 0 ? v == 1 : byDefault;

    public void SetStartWithLastChannel(bool value) => _prefs.PutInt(KeyStartWithLast, value ? 1 : 0);

    /// <summary>En la tele, que botones de canal enseñan la emision en vez del logotipo. De fabrica, el que tiene el foco.</summary>
    public PreviewMode Preview
    {
        get => _prefs.GetInt(KeyCardPreview, -1) is var v && Enum.IsDefined((PreviewMode)v) ? (PreviewMode)v : PreviewMode.Focused;
        set => _prefs.PutInt(KeyCardPreview, (int)value);
    }

    /// <summary>El canal de la pantalla de inicio de Android TV (su numero en el proveedor de la tele); 0 = aun no hay.</summary>
    public long TvHomeChannelId
    {
        get => long.TryParse(_prefs.GetString(KeyTvHomeChannel, null), out var id) ? id : 0;
        set => _prefs.PutString(KeyTvHomeChannel, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Lo que se puso la ultima vez en esa fila (<see cref="HomeSurfaces.Signature"/>): si no cambia, no se rehace.</summary>
    public string TvHomeSignature
    {
        get => _prefs.GetString(KeyTvHomeSignature, string.Empty) ?? string.Empty;
        set => _prefs.PutString(KeyTvHomeSignature, value);
    }

    /// <summary>Ya se ha dicho una vez que la radio sigue sonando al salir.</summary>
    public bool RadioTipShown
    {
        get => _prefs.GetInt(KeyRadioTip, 0) != 0;
        set => _prefs.PutInt(KeyRadioTip, value ? 1 : 0);
    }

    public string? LastChannel
    {
        get => _prefs.GetString(_lastChannelKey, null);
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                _prefs.Remove(_lastChannelKey);
            else
                _prefs.PutString(_lastChannelKey, value);
        }
    }
}
