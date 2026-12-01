using System.Text.Json;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// Gestiona la guia de programacion (EPG) de TDTChannels: descarga, guarda en cache y
/// consulta que programa se esta emitiendo en cada canal.
/// </summary>
public sealed class EpgService
{
    public const string EpgUrl = "https://www.tdtchannels.com/epg/TV.json";

    /// <summary>La guia de las emisoras de radio, del mismo sitio y con el mismo formato.</summary>
    public const string RadioEpgUrl = "https://www.tdtchannels.com/epg/RADIO.json";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(6);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly string _cachePath;
    private readonly string _url;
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
    {
        _cachePath = Path.Combine(cacheDirectory, fileName);
        _url = url;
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
                ? _sharedRadio ??= new EpgService(cacheDirectory, RadioEpgUrl, "epg-radio.json")
                : _shared ??= new EpgService(cacheDirectory);
        }
    }

    /// <summary>Hay guia cargada en memoria.</summary>
    public bool IsLoaded => _loadedAtUtc != DateTime.MinValue;

    /// <summary>Descarga o lee de cache el EPG completo.</summary>
    /// <remarks>Si ya esta en memoria y es reciente no se hace nada, pero se avisa igual para que
    /// quien estuviera esperando se pinte.</remarks>
    public async Task LoadAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && IsLoaded && DateTime.UtcNow - _loadedAtUtc < CacheDuration)
        {
            EpgLoaded?.Invoke();
            return;
        }

        string? json = null;

        if (!forceRefresh && File.Exists(_cachePath) && DateTime.UtcNow - File.GetLastWriteTimeUtc(_cachePath) < CacheDuration)
        {
            try
            {
                json = await File.ReadAllTextAsync(_cachePath, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Fallback a red
            }
        }

        if (json is null)
        {
            try
            {
                json = await _http.GetStringAsync(_url, cancellationToken).ConfigureAwait(false);
                Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
                await File.WriteAllTextAsync(_cachePath, json, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (File.Exists(_cachePath))
            {
                // Sin conexion: reutilizar copia local
                json = await File.ReadAllTextAsync(_cachePath, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!string.IsNullOrEmpty(json))
        {
            ParseEpg(json);
            _loadedAtUtc = DateTime.UtcNow;
            EpgLoaded?.Invoke();
        }
    }

    internal void ParseEpg(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return;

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

            lock (_lock)
            {
                _epgData.Clear();
                foreach (var kvp in parsed)
                    _epgData[kvp.Key] = kvp.Value;
            }
        }
        catch
        {
            // Ignorar errores de parseo puntual en formato corrupto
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
