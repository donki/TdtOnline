namespace TdtOnline.Models;

/// <summary>
/// Television o radio: la misma pantalla, el mismo reproductor y la misma parrilla sirven para las
/// dos; cambian la lista, la guia, los favoritos y unos pocos textos.
/// </summary>
public enum MediaKind
{
    Tv,
    Radio,
}

/// <summary>Un canal de la lista: nombre, logotipo y las direcciones por las que se puede ver.</summary>
public sealed class Channel
{
    public string Name { get; init; } = string.Empty;

    public string? LogoUrl { get; init; }

    public string? Web { get; init; }

    public string? EpgId { get; init; }

    /// <summary>Direcciones HLS/DASH en orden de preferencia; si una falla se prueba la siguiente.</summary>
    public IReadOnlyList<string> StreamUrls { get; init; } = [];

    /// <summary>
    /// Cadena que no publica direccion fija: se le pide a su servicio al ir a verla
    /// (<see cref="Services.SonicLive"/>, p. ej. <c>sonic:es:1</c> para DMAX). Nulo en las demas.
    /// </summary>
    public string? Resolver { get; init; }

    /// <summary>Categoria (ambito) de la lista: Generalistas, Deportivos, Cataluña…</summary>
    public string Category { get; init; } = string.Empty;

    public string Country { get; init; } = string.Empty;

    /// <summary>Idiomas en los que emite (ISO 639-3: spa, cat, eng…), para el filtro; vacio si la lista no lo dice.</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];
}

/// <summary>
/// Una categoria con sus canales, tal como se enseña: una pastilla y una rejilla.
/// <paramref name="IsFavorites"/> marca la de Favoritos, cuya pastilla lleva el icono de la estrella
/// dibujado (General 6.2: nunca emoji en el texto).
/// </summary>
public sealed record Category(string Name, IReadOnlyList<Channel> Channels, bool IsFavorites = false);

/// <summary>Programa emitido en un canal segun la guia de programacion (EPG).</summary>
public sealed record EpgProgram(string Title, string Description, long StartEpochSeconds, long EndEpochSeconds)
{
    public DateTimeOffset StartTime => DateTimeOffset.FromUnixTimeSeconds(StartEpochSeconds).ToLocalTime();
    public DateTimeOffset EndTime => DateTimeOffset.FromUnixTimeSeconds(EndEpochSeconds).ToLocalTime();
    public string TimeRange => $"{StartTime:HH:mm} - {EndTime:HH:mm}";
}
