namespace TdtOnline.Services;

/// <summary>
/// Los logotipos en disco: se bajan una vez y se guardan en la cache de la aplicacion con el nombre
/// sacado de la direccion, para que la segunda apertura no baje nada. Sin Android (decodificar en
/// <c>Bitmap</c> lo hace <see cref="LogoLoader"/>), para probarlo (General 8.6).
/// </summary>
public sealed class LogoStore
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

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

    internal static string Hash(string url)
    {
        var bytes = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(url));
        return Convert.ToHexString(bytes)[..24];
    }
}
