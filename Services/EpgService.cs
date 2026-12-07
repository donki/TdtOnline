using System.Text.Json;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// Gestiona la guia de programacion (EPG) de TDTChannels: descarga, guarda en cache y
/// consulta que programa se esta emitiendo en cada canal.
/// </summary>
/// <remarks>
/// <para><b>De donde sale.</b> Primero de la copia de tdt-canales en GitHub Pages
/// (<see cref="MirrorEpgUrl"/>) y, si no contesta, de tdtchannels.com. Desde España los operadores
/// cortan las IP de Cloudflare durante los partidos de futbol y tdtchannels.com, que va detras,
/// deja de contestar: la parrilla salia vacia (2026-12-02). La copia la publica cada tres horas un
/// workflow que se ejecuta fuera de España; github.io no va por Cloudflare y contesta siempre. La
/// guia cubre varios dias, asi que tres horas de retraso no se notan; por eso va primero y la
/// original queda de repuesto (al reves, durante el bloqueo cada carga esperaria a que venciera la
/// conexion con la original antes de ir a la copia).</para>
/// <para><b>Plazos.</b> Si una fuente no da las cabeceras en <see cref="ConnectTimeout"/> se pasa a
/// la siguiente (antes se esperaban 25 s); el cuerpo (3,7 MB) tiene mas margen.</para>
/// <para><b>Copia en disco.</b> Reciente (6 h), se usa sin bajar nada; vieja, solo si no baja
/// ninguna fuente. Solo se guarda una guia que se ha podido leer y trae canales.</para>
/// </remarks>
public sealed class EpgService
{
    /// <summary>La guia de la tele en tdtchannels.com (la original).</summary>
    public const string EpgUrl = "https://www.tdtchannels.com/epg/TV.json";

    /// <summary>La guia de las emisoras de radio, del mismo sitio y con el mismo formato.</summary>
    public const string RadioEpgUrl = "https://www.tdtchannels.com/epg/RADIO.json";

    /// <summary>La copia de la guia de la tele en tdt-canales (GitHub Pages).</summary>
    public const string MirrorEpgUrl = "https://donki.github.io/tdt-canales/epg/TV.json";

    /// <summary>La copia de la guia de la radio en tdt-canales.</summary>
    public const string MirrorRadioEpgUrl = "https://donki.github.io/tdt-canales/epg/RADIO.json";

    /// <summary>Lo que se espera a que una fuente conteste antes de probar la siguiente.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    /// <summary>Lo que puede tardar en llegar la guia entera una vez que la fuente ha contestado.</summary>
    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(6);

    // Los plazos los ponen ConnectTimeout y DownloadTimeout en cada peticion.
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string _cachePath;
    private readonly IReadOnlyList<string> _urls;
    private readonly TimeSpan _connectTimeout;
    private readonly Dictionary<string, List<EpgProgram>> _epgData = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public event Action? EpgLoaded;

    private static EpgService? _shared;
    private static EpgService? _sharedRadio;
    private static readonly object _sharedLock = new();

    /// <summary>Cuando se cargo la guia que hay en memoria; MinValue si no hay ninguna.</summary>
    private DateTime _loadedAtUtc = DateTime.MinValue;

    /// <param name="url">De donde se baja; las pruebas ponen su servidor local.</param>
    /// <param name="fileName">La copia guardada: una para la tele y otra para la radio.</param>
    internal EpgService(string cacheDirectory, string url = EpgUrl, string fileName = "epg.json")
        : this(cacheDirectory, [url], fileName)
    {
    }

    /// <param name="urls">Las fuentes, en orden: se pasa a la siguiente si una no contesta o no trae guia.</param>
    /// <param name="connectTimeout">Las pruebas lo acortan; por defecto <see cref="ConnectTimeout"/>.</param>
    internal EpgService(string cacheDirectory, IReadOnlyList<string> urls, string fileName = "epg.json", TimeSpan? connectTimeout = null)
    {
        _cachePath = Path.Combine(cacheDirectory, fileName);
        _urls = urls;
        _connectTimeout = connectTimeout ?? ConnectTimeout;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Linux; Android) TdtOnline");
    }

    /// <summary>
    /// La guia del proceso: una sola para todas las pantallas.
    /// </summary>
    /// <remarks>
    /// Antes cada actividad —principal, parrilla y reproductor— creaba la suya y volvia a leer y
    /// analizar los 3,7 MB de guia. En la tele Xiaomi la parrilla salia «sin guia» durante un
    /// minuto largo mientras la principal ya la tenia en memoria (2026-09-13). Compartiendola,
    /// la parrilla se abre con la guia puesta.
    /// </remarks>
    public static EpgService Shared(string cacheDirectory, MediaKind kind = MediaKind.Tv)
    {
        lock (_sharedLock)
        {
            return kind == MediaKind.Radio
                ? _sharedRadio ??= new EpgService(cacheDirectory, Sources(MediaKind.Radio), "epg-radio.json")
                : _shared ??= new EpgService(cacheDirectory, Sources(MediaKind.Tv));
        }
    }

    /// <summary>De donde bajan la guia las pantallas; el banco del dispositivo pone su servidor local.</summary>
    internal static Func<MediaKind, IReadOnlyList<string>> Sources = SourcesFor;

    /// <summary>Olvida las guias compartidas: la siguiente pantalla crea otra (banco del dispositivo).</summary>
    internal static void ResetShared()
    {
        lock (_sharedLock)
        {
            _shared = null;
            _sharedRadio = null;
        }
    }

    /// <summary>Las fuentes de la guia, en el orden en que se prueban: la copia y la original.</summary>
    public static IReadOnlyList<string> SourcesFor(MediaKind kind) =>
        kind == MediaKind.Radio ? [MirrorRadioEpgUrl, RadioEpgUrl] : [MirrorEpgUrl, EpgUrl];

    /// <summary>Hay guia cargada en memoria.</summary>
    public bool IsLoaded => _loadedAtUtc != DateTime.MinValue;

    /// <summary>
    /// Ya ha terminado alguna carga, haya traido guia o no: la parrilla deja de decir «cargando» y
    /// dice que no hay guia.
    /// </summary>
    public bool Finished { get; private set; }

    /// <summary>De donde salio la ultima guia cargada; null si salio de la copia en disco.</summary>
    public string? LastSource { get; private set; }

    /// <summary>Descarga o lee de cache el EPG completo.</summary>
    /// <remarks>
    /// Si ya esta en memoria y es reciente no se hace nada, pero se avisa igual para que quien
    /// estuviera esperando se pinte. No lanza por la red: si no baja ninguna fuente ni hay copia,
    /// la guia se queda como estaba (las pantallas la piden sin esperar el resultado).
    /// </remarks>
    public async Task LoadAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && IsLoaded && DateTime.UtcNow - _loadedAtUtc < CacheDuration)
        {
            EpgLoaded?.Invoke();
            return;
        }

        if (!forceRefresh && File.Exists(_cachePath) && DateTime.UtcNow - File.GetLastWriteTimeUtc(_cachePath) < CacheDuration &&
            ParseEpg(await ReadCacheAsync(cancellationToken).ConfigureAwait(false)))
        {
            Loaded(source: null);
            return;
        }

        foreach (var url in _urls)
        {
            var json = await DownloadAsync(url, cancellationToken).ConfigureAwait(false);
            if (json is null || !ParseEpg(json))
                continue;

            await SaveCacheAsync(json, cancellationToken).ConfigureAwait(false);
            Loaded(url);
            return;
        }

        // Ninguna fuente: la copia guardada, aunque sea vieja.
        if (File.Exists(_cachePath) && ParseEpg(await ReadCacheAsync(cancellationToken).ConfigureAwait(false)))
        {
            Loaded(source: null);
            return;
        }

        // Nada de nada: se avisa igual para que la parrilla deje de decir «cargando».
        Finished = true;
        EpgLoaded?.Invoke();
    }

    private void Loaded(string? source)
    {
        LastSource = source;
        _loadedAtUtc = DateTime.UtcNow;
        Finished = true;
        EpgLoaded?.Invoke();
    }

    /// <summary>La guia de una fuente, o null si no contesta a tiempo o falla.</summary>
    private async Task<string?> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connect.CancelAfter(_connectTimeout);
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, connect.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            using var body = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            body.CancelAfter(DownloadTimeout);
            return await response.Content.ReadAsStringAsync(body.Token).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<string> ReadCacheAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(_cachePath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return string.Empty;
        }
    }

    /// <summary>Guarda la guia bajada; si no se puede (disco lleno, fichero bloqueado), se usa igual.</summary>
    private async Task SaveCacheAsync(string json, CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            await File.WriteAllTextAsync(_cachePath, json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Lee la guia y, si trae algun canal con programas, sustituye la que habia; true = sustituida.</summary>
    internal bool ParseEpg(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return false;

            var parsed = new Dictionary<string, List<EpgProgram>>(StringComparer.OrdinalIgnoreCase);

            foreach (var channelElement in doc.RootElement.EnumerateArray())
            {
                if (!channelElement.TryGetProperty("name", out var nameProp) ||
                    !channelElement.TryGetProperty("events", out var eventsProp) ||
                    eventsProp.ValueKind != JsonValueKind.Array)
                    continue;

                var epgName = nameProp.GetString();
                if (string.IsNullOrWhiteSpace(epgName))
                    continue;

                var list = new List<EpgProgram>();
                foreach (var ev in eventsProp.EnumerateArray())
                {
                    // Un evento con la hora mal escrita se salta; antes GetInt64 lanzaba y se
                    // perdia la guia entera de todos los canales.
                    var hi = EpochOf(ev, "hi");
                    var hf = EpochOf(ev, "hf");
                    var title = ev.TryGetProperty("t", out var tProp) ? tProp.GetString() ?? string.Empty : string.Empty;
                    var desc = ev.TryGetProperty("d", out var dProp) ? dProp.GetString() ?? string.Empty : string.Empty;

                    if (hi > 0 && hf > 0 && !string.IsNullOrWhiteSpace(title))
                    {
                        list.Add(new EpgProgram(title, desc, hi, hf));
                    }
                }

                if (list.Count > 0)
                {
                    list.Sort((a, b) => a.StartEpochSeconds.CompareTo(b.StartEpochSeconds));
                    parsed[epgName] = list;
                }
            }

            // Un array sin ningun canal valido (respuesta vacia de una fuente) no borra la guia que hay.
            if (parsed.Count == 0)
                return false;

            lock (_lock)
            {
                _epgData.Clear();
                foreach (var kvp in parsed)
                    _epgData[kvp.Key] = kvp.Value;
            }

            return true;
        }
        catch (JsonException)
        {
            // Formato corrupto: se queda la guia que habia.
            return false;
        }
    }

    private static long EpochOf(JsonElement ev, string property) =>
        ev.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds)
            ? seconds
            : 0;

    /// <summary>¿Hay guia para este canal?</summary>
    public bool Has(string? epgId)
    {
        if (string.IsNullOrWhiteSpace(epgId))
            return false;

        lock (_lock)
            return _epgData.ContainsKey(epgId);
    }

    /// <summary>El programa en curso y los siguientes, hasta <paramref name="max"/>; vacio si no hay guia.</summary>
    public IReadOnlyList<EpgProgram> GetUpcoming(string? epgId, int max)
    {
        if (string.IsNullOrWhiteSpace(epgId))
            return [];

        List<EpgProgram>? list;
        lock (_lock)
        {
            if (!_epgData.TryGetValue(epgId, out list) || list.Count == 0)
                return [];
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var result = new List<EpgProgram>(max);
        foreach (var p in list)
        {
            if (p.EndEpochSeconds <= now)
                continue;

            result.Add(p);
            if (result.Count >= max)
                break;
        }

        return result;
    }

    /// <summary>Obtiene el programa que se emite actualmente (o el siguiente proximo).</summary>
    public EpgProgram? GetCurrentProgram(string? epgId)
    {
        if (string.IsNullOrWhiteSpace(epgId))
            return null;

        List<EpgProgram>? list;
        lock (_lock)
        {
            if (!_epgData.TryGetValue(epgId, out list) || list.Count == 0)
                return null;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // 1. Programa que esta en curso
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (p.StartEpochSeconds <= now && now < p.EndEpochSeconds)
                return p;
        }

        // 2. Si no hay en curso, el proximo programa que empieza despues de ahora
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (p.StartEpochSeconds > now)
                return p;
        }

        return null;
    }
}
