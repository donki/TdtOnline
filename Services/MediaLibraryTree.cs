using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Una entrada de la biblioteca de la radio: una carpeta (se abre) o una emisora (se escucha).</summary>
public sealed record LibraryNode(string Id, string Title, string? Subtitle, string? ArtworkUrl, bool Playable);

/// <summary>
/// Lo que ve Android Auto (y cualquier mando de medios que explore la aplicacion): la raiz con las
/// favoritas y las categorias de la radio, y dentro las emisoras. Sin Android: el servicio de la
/// radio lo convierte en elementos de Media3.
/// </summary>
/// <remarks>
/// Los identificadores llevan el nombre de la emisora (<c>st:Cadena SER</c>), no su posicion: la
/// lista se baja de nuevo y el orden puede cambiar entre una visita y otra.
/// </remarks>
public static class MediaLibraryTree
{
    public const string RootId = "root";
    public const string FavoritesId = "fav";
    public const string CategoryPrefix = "cat:";
    public const string StationPrefix = "st:";

    public static LibraryNode Root => new(RootId, Loc.Get("Radio"), null, null, Playable: false);

    public static string StationId(string name) => StationPrefix + name;

    /// <summary>El nombre de la emisora de un identificador, o null si no es de una emisora.</summary>
    public static string? StationName(string? id) =>
        id is not null && id.StartsWith(StationPrefix, StringComparison.Ordinal) && id.Length > StationPrefix.Length
            ? id[StationPrefix.Length..]
            : null;

    /// <summary>Lo que hay dentro de una carpeta; vacio si no existe.</summary>
    public static IReadOnlyList<LibraryNode> Children(string parentId, IReadOnlyList<Category> categories, ISet<string> favorites)
    {
        if (parentId == RootId)
        {
            var nodes = new List<LibraryNode>();
            if (ChannelLists.Favorites(categories, favorites).Count > 0)
                nodes.Add(new(FavoritesId, Loc.Get("Favorites"), null, null, Playable: false));
            for (var i = 0; i < categories.Count; i++)
            {
                if (categories[i].Channels.Count > 0)
                    nodes.Add(new(CategoryPrefix + i, categories[i].Name, Loc.Format(Loc.For("ChannelsCount", MediaKind.Radio), categories[i].Channels.Count), null, Playable: false));
            }

            return nodes;
        }

        return StationsIn(parentId, categories, favorites)?.Select(Station).ToList() ?? [];
    }

    /// <summary>Las emisoras de una carpeta (la lista por la que se mueven siguiente y anterior), o null si no es una carpeta.</summary>
    public static IReadOnlyList<Channel>? StationsIn(string parentId, IReadOnlyList<Category> categories, ISet<string> favorites)
    {
        if (parentId == FavoritesId)
            return ChannelLists.Favorites(categories, favorites);

        if (parentId.StartsWith(CategoryPrefix, StringComparison.Ordinal)
            && int.TryParse(parentId.AsSpan(CategoryPrefix.Length), out var index)
            && index >= 0 && index < categories.Count)
        {
            return categories[index].Channels;
        }

        return null;
    }

    /// <summary>Una entrada por su identificador (la raiz, una carpeta o una emisora), o null.</summary>
    public static LibraryNode? Find(string id, IReadOnlyList<Category> categories, ISet<string> favorites)
    {
        if (id == RootId)
            return Root;

        if (StationName(id) is { } name)
            return HomeLogic.FindChannel(categories, name) is { } channel ? Station(channel) : null;

        return Children(RootId, categories, favorites).FirstOrDefault(n => n.Id == id);
    }

    /// <summary>Una pagina de lo que se pide (el coche las pide de cien en cien); sin tamaño, todo.</summary>
    public static IReadOnlyList<LibraryNode> Page(IReadOnlyList<LibraryNode> nodes, int page, int pageSize) =>
        pageSize <= 0 ? nodes : nodes.Skip(Math.Max(0, page) * pageSize).Take(pageSize).ToList();

    public static LibraryNode Station(Channel channel) =>
        new(StationId(channel.Name), channel.Name, channel.Category.Length > 0 ? channel.Category : null,
            string.IsNullOrWhiteSpace(channel.LogoUrl) ? null : channel.LogoUrl, Playable: true);
}
