using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>
/// Los numeros de canal, como en una tele: el 1 es el primero de «Todos», el 2 el segundo... con el
/// filtro de idioma aplicado, asi que el numero que se ve en la tarjeta es el que se marca con el
/// mando, en la rejilla y en el reproductor.
/// </summary>
public static class ChannelNumbers
{
    /// <summary>La lista numerada: «Todos» (cada canal una vez) en el idioma del filtro.</summary>
    public static IReadOnlyList<Channel> Numbered(IReadOnlyList<Category> raw, string? language) =>
        ChannelLists.AllChannels(LanguageFilter.Apply(raw, language));

    /// <summary>El numero de ese canal (1, 2...), o 0 si no esta.</summary>
    public static int NumberOf(IReadOnlyList<Channel> numbered, string name) => HomeLogic.IndexOf(numbered, name) + 1;

    /// <summary>El canal con ese numero, o null si no hay tantos.</summary>
    public static Channel? At(IReadOnlyList<Channel> numbered, int number) =>
        number >= 1 && number <= numbered.Count ? numbered[number - 1] : null;

    /// <summary>Cuantas cifras hacen falta para el ultimo canal (al menos una).</summary>
    public static int Digits(int count) => Math.Max(1, count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);

    /// <summary>La tecla de una cifra del mando (0..9, tambien las del teclado numerico), o -1.</summary>
    public static int DigitOf(int keyCode) => keyCode switch
    {
        >= KeyCodes.Num0 and <= KeyCodes.Num9 => keyCode - KeyCodes.Num0,
        >= KeyCodes.Numpad0 and <= KeyCodes.Numpad9 => keyCode - KeyCodes.Numpad0,
        _ => -1,
    };
}

/// <summary>
/// Lo que se va marcando con las cifras del mando: «1», «12»... Se da por terminado al llegar a las
/// cifras del ultimo canal o, si no, cuando la pantalla deja de recibir cifras un momento
/// (<see cref="Timeout"/>, lo lleva la pantalla con su temporizador).
/// </summary>
public sealed class DigitEntry
{
    /// <summary>Lo que se espera a la siguiente cifra antes de cambiar de canal.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(1600);

    private string _typed = string.Empty;

    /// <summary>Lo marcado hasta ahora; vacio si no se esta marcando.</summary>
    public string Typed => _typed;

    public bool IsActive => _typed.Length > 0;

    /// <summary>
    /// Una cifra mas. Devuelve el numero si ya esta completo (tantas cifras como el ultimo canal) y,
    /// si no, null: hay que esperar a la siguiente o al tiempo.
    /// </summary>
    public int? Push(int digit, int channelCount)
    {
        if (digit is < 0 or > 9)
            return null;

        // Un cero delante no cuenta: «0» y luego «5» es el 5.
        _typed = (_typed + digit.ToString(System.Globalization.CultureInfo.InvariantCulture)).TrimStart('0');
        if (_typed.Length == 0)
            return null;

        return _typed.Length >= ChannelNumbers.Digits(channelCount) ? Finish() : null;
    }

    /// <summary>Se acabo el tiempo (o se pide ya): el numero marcado, o null si no habia nada.</summary>
    public int? Finish()
    {
        if (_typed.Length == 0)
            return null;

        var number = int.Parse(_typed, System.Globalization.CultureInfo.InvariantCulture);
        _typed = string.Empty;
        return number;
    }

    public void Clear() => _typed = string.Empty;
}
