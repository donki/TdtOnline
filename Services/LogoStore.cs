namespace TdtOnline.Services;

/// <summary>
/// Los logotipos en disco: se bajan una vez y se guardan en la cache de la aplicacion con el nombre
/// sacado de la direccion, para que la segunda apertura no baje nada. Sin Android (decodificar en
/// <c>Bitmap</c> lo hace <see cref="LogoLoader"/>), para probarlo (General 8.6).
/// </summary>
public sealed class LogoStore
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Los logotipos ya decodificados (en Android, <c>Bitmap</c>), por direccion.</summary>
    private readonly Dictionary<string, object> _decoded = new();

    public LogoStore(string cacheDirectory)
    {
        Directory = Path.Combine(cacheDirectory, "logos");
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }

    /// <summary>El fichero de la copia de ese logotipo.</summary>
    public string PathFor(string url) => Path.Combine(Directory, Hash(url));

    /// <summary>Los bytes del logotipo: de la copia si la hay; si no, de la red, y se guarda. Lanza si no baja.</summary>
    public async Task<byte[]> GetBytesAsync(string url)
    {
        var file = PathFor(url);
        if (File.Exists(file))
            return await File.ReadAllBytesAsync(file).ConfigureAwait(false);

        var bytes = await _http.GetByteArrayAsync(url).ConfigureAwait(false);
        await File.WriteAllBytesAsync(file, bytes).ConfigureAwait(false);
        return bytes;
    }

    /// <summary>El logotipo ya decodificado en memoria, si lo esta.</summary>
    public bool TryGetDecoded<T>(string url, out T? value) where T : class
    {
        lock (_decoded)
        {
            value = _decoded.TryGetValue(url, out var cached) ? cached as T : null;
            return value is not null;
        }
    }

    /// <summary>
    /// El logotipo decodificado: de memoria, o de la copia en disco o la red y se decodifica con
    /// <paramref name="decode"/>. Null si no hay direccion, no baja o no se puede decodificar: sin
    /// logotipo se ve el nombre, no es un error que enseñar.
    /// </summary>
    public async Task<T?> GetDecodedAsync<T>(string? url, Func<byte[], Task<T?>> decode) where T : class
    {
        if (string.IsNullOrEmpty(url))
            return null;
        if (TryGetDecoded<T>(url, out var cached))
            return cached;

        try
        {
            var value = await decode(await GetBytesAsync(url).ConfigureAwait(false)).ConfigureAwait(false);
            if (value is not null)
            {
                lock (_decoded)
                    _decoded[url] = value;
            }

            return value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static string Hash(string url)
    {
        var bytes = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(url));
        return Convert.ToHexString(bytes)[..24];
    }
}
