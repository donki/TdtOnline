using Android.Graphics;
using Android.Widget;

namespace TdtOnline.Services;

/// <summary>
/// Carga los logotipos de los canales en segundo plano y los guarda en memoria y en disco.
/// </summary>
/// <remarks>
/// Sin biblioteca de terceros: son unas decenas de imagenes pequeñas. La copia en disco y la
/// descarga van en <see cref="LogoStore"/> (probado sin dispositivo); aqui, decodificar y pintar.
/// Cada <see cref="ImageView"/> recuerda que direccion espera, y asi una tarjeta reciclada no se
/// queda con el logotipo de otro canal que llego tarde.
/// </remarks>
public sealed class LogoLoader(string cacheDirectory)
{
    private readonly LogoStore _store = new(cacheDirectory);

    public void Load(ImageView target, string? url)
    {
        target.SetImageDrawable(null);
        target.Tag = url;
        if (string.IsNullOrEmpty(url))
            return;

        if (_store.TryGetDecoded<Bitmap>(url, out var cached))
            target.SetImageBitmap(cached);
        else
            _ = LoadAsync(target, url);
    }

    private async Task LoadAsync(ImageView target, string url)
    {
        var bitmap = await GetAsync(url).ConfigureAwait(false);
        if (bitmap is null)
            return;

        target.Post(() =>
        {
            if (Equals(target.Tag?.ToString(), url))
                target.SetImageBitmap(bitmap);
        });
    }

    /// <summary>El logotipo ya decodificado (de memoria, de disco o bajado); null si no hay.</summary>
    /// <remarks>Lo usa la radio para ponerlo en el reproductor en lugar del video.</remarks>
    public Task<Bitmap?> GetAsync(string? url) =>
        _store.GetDecodedAsync(url, bytes => Task.Run(() => Decode(bytes)));

    /// <summary>
    /// Decodifica reducido: primero solo el tamaño y despues cogiendo uno de cada
    /// <see cref="LogoStore.SampleSize"/> pixeles, para que ningun logotipo pase de
    /// <see cref="LogoStore.MaxSide"/> (un logotipo enorme cerraba la aplicacion al pintarlo).
    /// </summary>
    internal static Bitmap? Decode(byte[] bytes)
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
            return null;

        using var options = new BitmapFactory.Options { InSampleSize = LogoStore.SampleSize(bounds.OutWidth, bounds.OutHeight) };
        return BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options);
    }
}
