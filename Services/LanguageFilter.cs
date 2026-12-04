using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>El nombre de un idioma de la lista (ISO 639-3) en español y en ingles.</summary>
public sealed record LanguageName(string Es, string En);

/// <summary>Una linea del filtro de idioma: el codigo (null = todos), lo que se lee y cuantos canales hay.</summary>
public sealed record LanguageOption(string? Code, string Label, int Count);

/// <summary>
/// El filtro por idioma de la pantalla principal, sin Android (General 8.6). Cada canal trae sus
/// idiomas en la lista (<see cref="Channel.Languages"/>); los que no traen ninguno solo salen con
/// «Todos los idiomas». El filtro es el mismo para la tele y la radio.
/// </summary>
public static class LanguageFilter
{
    /// <summary>
    /// Las categorias con solo los canales de ese idioma (las que se quedan vacias, fuera). Sin
    /// idioma, o con uno que esta lista no tiene (p. ej. japones en la radio), tal cual.
    /// </summary>
    public static IReadOnlyList<Category> Apply(IReadOnlyList<Category> raw, string? code)
    {
        if (!IsActive(raw, code))
            return raw;
        var result = new List<Category>();
        foreach (var category in raw)
        {
            var channels = category.Channels.Where(ch => Speaks(ch, code!)).ToList();
            if (channels.Count > 0)
                result.Add(category with { Channels = channels });
        }
        return result;
    }

    /// <summary>¿Filtra de verdad? Hay idioma elegido y algun canal de esta lista lo habla.</summary>
    public static bool IsActive(IReadOnlyList<Category> raw, string? code) =>
        !string.IsNullOrEmpty(code) && raw.Any(c => c.Channels.Any(ch => Speaks(ch, code)));

    public static bool Speaks(Channel channel, string code) =>
        channel.Languages.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lo que ofrece el filtro: «Todos los idiomas» primero y luego los idiomas que hay, del que mas
    /// canales tiene al que menos (a igualdad, por nombre).
    /// </summary>
    public static IReadOnlyList<LanguageOption> Options(IReadOnlyList<Category> raw, IReadOnlyDictionary<string, LanguageName> names, MediaKind kind = MediaKind.Tv)
    {
        var all = ChannelLists.AllChannels(raw);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var ch in all)
        {
            foreach (var code in ch.Languages.Distinct(StringComparer.OrdinalIgnoreCase))
                counts[code] = counts.GetValueOrDefault(code) + 1;
        }

        var options = new List<LanguageOption> { new(null, Loc.Get("AllLanguages"), all.Count) };
        options.AddRange(counts
            .Select(p => new LanguageOption(p.Key, Name(p.Key, names), p.Value))
            .OrderByDescending(o => o.Count)
            .ThenBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase));
        return options;
    }

    /// <summary>El nombre del idioma en el de la aplicacion; si la lista no lo trae, el codigo.</summary>
    public static string Name(string code, IReadOnlyDictionary<string, LanguageName> names) =>
        names.TryGetValue(code, out var n) ? (Loc.Language == "es" ? n.Es : n.En) : code;

    /// <summary>Lo que se lee en una linea del filtro: «Catalán (41)».</summary>
    public static string Line(LanguageOption option) => $"{option.Label} ({option.Count})";

    /// <summary>La posicion del idioma elegido entre las opciones (0 = todos).</summary>
    public static int IndexOf(IReadOnlyList<LanguageOption> options, string? code)
    {
        if (string.IsNullOrEmpty(code))
            return 0;
        for (var i = 1; i < options.Count; i++)
        {
            if (string.Equals(options[i].Code, code, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return 0;
    }
}
