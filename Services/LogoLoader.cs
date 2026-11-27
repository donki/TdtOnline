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
    private readonly Dictionary<string, Bitmap> _memory = new();

    public void Load(ImageView target, string? url)
    {
        target.SetImageDrawable(null);
        target.Tag = url;
        if (string.IsNullOrEmpty(url))
            return;

        lock (_memory)
        {
            if (_memory.TryGetValue(url, out var cached))
            {
                target.SetImageBitmap(cached);
                return;
            }
        }

        _ = LoadAsync(target, url);
    }

    private async Task LoadAsync(ImageView target, string url)
    {
        try
        {
            var bytes = await _store.GetBytesAsync(url).ConfigureAwait(false);
            var bitmap = await BitmapFactory.DecodeByteArrayAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            if (bitmap is null)
                return;

            lock (_memory)
                _memory[url] = bitmap;

            target.Post(() =>
            {
                if (Equals(target.Tag?.ToString(), url))
                    target.SetImageBitmap(bitmap);
            });
        }
        catch (Exception)
        {
            // Sin logotipo se ve el nombre; un logotipo que no baja no es un error que enseñar.
        }
    }
}
