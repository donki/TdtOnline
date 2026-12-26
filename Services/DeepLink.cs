using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// El enlace que abre un canal desde fuera de la aplicacion: la fila de la pantalla de inicio de
/// Android TV, el widget, los accesos directos del icono y los avisos de la parrilla. Lleva solo el
/// nombre y si es tele o radio: el canal se busca en la lista al abrirlo, asi que el enlace sigue
/// valiendo aunque la cadena cambie de direccion.
/// </summary>
/// <remarks>Forma: <c>tdtonline://play/tv/La%201</c> o <c>tdtonline://play/radio/Cadena%20SER</c>.</remarks>
public static class DeepLink
{
    public const string Scheme = "tdtonline";
    public const string Host = "play";

    private const string TvSegment = "tv";
    private const string RadioSegment = "radio";

    public static string For(MediaKind kind, string channelName) =>
        $"{Scheme}://{Host}/{(kind == MediaKind.Radio ? RadioSegment : TvSegment)}/{Uri.EscapeDataString(channelName)}";

    /// <summary>Lo que dice un enlace, o null si no es uno de los nuestros.</summary>
    public static (MediaKind Kind, string Name)? Parse(string? link)
    {
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Trim('/').Split('/', 2);
        if (parts.Length != 2)
            return null;

        MediaKind? kind = parts[0].ToLowerInvariant() switch
        {
            TvSegment => MediaKind.Tv,
            RadioSegment => MediaKind.Radio,
            _ => null,
        };
        var name = Uri.UnescapeDataString(parts[1]).Trim();
        return kind is null || name.Length == 0 ? null : (kind.Value, name);
    }
}
