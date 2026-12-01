using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// Lo que se le pasa al reproductor al abrirlo (los extras del intent), sin Android: de un canal o
/// una emisora a textos, y de vuelta. <c>PlayerActivity</c> solo los copia al intent y los lee.
/// </summary>
public sealed record PlayerRequest(string Name, string[] Urls, string? EpgId, string? Resolver, MediaKind Kind, string? LogoUrl)
{
    public const string ExtraName = "name";
    public const string ExtraUrls = "urls";
    public const string ExtraEpgId = "epg_id";
    public const string ExtraResolver = "resolver";
    public const string ExtraKind = "kind";
    public const string ExtraLogo = "logo";

    private const string RadioValue = "radio";

    public static PlayerRequest For(Channel channel, MediaKind kind) =>
        new(channel.Name, [.. channel.StreamUrls], Blank(channel.EpgId), channel.Resolver, kind, Blank(channel.LogoUrl));

    /// <summary>Los extras de texto que van en el intent (los vacios no van); las direcciones van aparte.</summary>
    public IReadOnlyList<(string Key, string Value)> Texts()
    {
        var texts = new List<(string, string)> { (ExtraName, Name) };
        if (EpgId is not null)
            texts.Add((ExtraEpgId, EpgId));
        if (Resolver is not null)
            texts.Add((ExtraResolver, Resolver));
        if (Kind == MediaKind.Radio)
            texts.Add((ExtraKind, RadioValue));
        if (LogoUrl is not null)
            texts.Add((ExtraLogo, LogoUrl));
        return texts;
    }

    /// <summary>Lo que llega en el intent; sin nada, un canal sin nombre ni direcciones (el reproductor avisa).</summary>
    public static PlayerRequest Read(Func<string, string?> text, Func<string, string[]?> list) =>
        new(text(ExtraName) ?? string.Empty, list(ExtraUrls) ?? [], Blank(text(ExtraEpgId)), text(ExtraResolver),
            text(ExtraKind) == RadioValue ? MediaKind.Radio : MediaKind.Tv, Blank(text(ExtraLogo)));

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
