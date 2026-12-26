using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Un canal tal como sale fuera de la app: su nombre, su logotipo y el enlace que lo abre.</summary>
public sealed record SurfaceEntry(string Name, string? LogoUrl, string Link, int Number);

/// <summary>
/// Lo que se enseña fuera de la aplicacion, sin Android: la fila «TDT Online» de la pantalla de
/// inicio de Android TV, el widget de favoritos y los accesos directos de la pulsacion larga en el
/// icono. Los tres salen de los favoritos de la tele, en el orden de la lista.
/// </summary>
public static class HomeSurfaces
{
    /// <summary>Android deja hasta cuatro o cinco accesos directos a la vista; se dejan cuatro.</summary>
    public const int MaxShortcuts = 4;

    /// <summary>Los favoritos de la tele, en el orden de la lista y con su numero de canal.</summary>
    public static IReadOnlyList<SurfaceEntry> Favorites(IReadOnlyList<Category> raw, ISet<string> favorites, string? language)
    {
        var numbered = ChannelNumbers.Numbered(raw, language);
        return ChannelLists.Favorites(raw, favorites)
            .Select(ch => Entry(ch, ChannelNumbers.NumberOf(numbered, ch.Name)))
            .ToList();
    }

    /// <summary>
    /// Los accesos directos: el ultimo canal visto primero (si lo hay) y luego los favoritos, sin
    /// repetir y como mucho <see cref="MaxShortcuts"/>.
    /// </summary>
    public static IReadOnlyList<SurfaceEntry> Shortcuts(IReadOnlyList<Category> raw, ISet<string> favorites, string? lastChannel, string? language)
    {
        var list = new List<SurfaceEntry>();
        if (!string.IsNullOrWhiteSpace(lastChannel) && HomeLogic.FindChannel(raw, lastChannel) is { } last)
            list.Add(Entry(last, ChannelNumbers.NumberOf(ChannelNumbers.Numbered(raw, language), last.Name)));

        foreach (var entry in Favorites(raw, favorites, language))
        {
            if (list.Count >= MaxShortcuts)
                break;
            if (!list.Any(e => string.Equals(e.Name, entry.Name, StringComparison.OrdinalIgnoreCase)))
                list.Add(entry);
        }

        return list;
    }

    /// <summary>Una firma de lo que se enseña: si no cambia, no hace falta rehacer la fila de la tele.</summary>
    public static string Signature(IEnumerable<SurfaceEntry> entries) =>
        string.Join('\n', entries.Select(e => $"{e.Number}\t{e.Name}\t{e.LogoUrl}"));

    /// <summary>
    /// Lo que se guarda para el widget: el widget lo pinta el sistema en otro momento y no puede
    /// esperar a bajar la lista, asi que lee esta copia.
    /// </summary>
    public static string Serialize(IEnumerable<SurfaceEntry> entries) =>
        System.Text.Json.JsonSerializer.Serialize(entries.Select(e => new[] { e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), e.Name, e.LogoUrl ?? string.Empty, e.Link }));

    /// <summary>La copia del widget; vacia si no hay o esta rota.</summary>
    public static IReadOnlyList<SurfaceEntry> Deserialize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        try
        {
            return (System.Text.Json.JsonSerializer.Deserialize<string[][]>(text) ?? [])
                .Where(row => row.Length == 4 && row[1].Length > 0)
                .Select(row => new SurfaceEntry(row[1], row[2].Length == 0 ? null : row[2], row[3],
                    int.TryParse(row[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0))
                .ToList();
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static SurfaceEntry Entry(Channel channel, int number) =>
        new(channel.Name, string.IsNullOrWhiteSpace(channel.LogoUrl) ? null : channel.LogoUrl, DeepLink.For(MediaKind.Tv, channel.Name), number);
}
