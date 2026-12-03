namespace TdtOnline.Services;

/// <summary>
/// Con que nombre se presenta el reproductor al pedir cada direccion. Casi todas aceptan cualquiera,
/// pero el CDN de cdnmedia.tv (los 101TV de Andalucia, varias teles locales catalanas y alguna
/// americana) contesta 403 a todo lo que no sea una tele inteligente: su reproductor web solo deja
/// pasar a «web0s»/«smart-tv» (definition/allowedUserAgents.json) y el servidor mira que el nombre
/// sea el de una LG con webOS. Comprobado el 2026-12-03 con la lista, el chunklist y los trozos.
/// </summary>
public static class StreamUserAgent
{
    /// <summary>El de siempre: el de ExoPlayer con el nombre de la app.</summary>
    public const string Default = "Mozilla/5.0 (Linux; Android) TdtOnline";

    /// <summary>El de una tele LG con webOS, el unico que deja pasar cdnmedia.tv.</summary>
    public const string SmartTv = "Mozilla/5.0 (Web0S; Linux/SmartTV)";

    private static readonly string[] SmartTvHosts = ["cdnmedia.tv"];

    /// <summary>El nombre para <paramref name="url"/>; si no es una direccion valida, el de siempre.</summary>
    public static string For(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return Default;

        var host = uri.Host;
        foreach (var domain in SmartTvHosts)
        {
            if (host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
                return SmartTv;
        }

        return Default;
    }
}
