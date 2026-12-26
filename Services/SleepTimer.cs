using TdtOnline.Localization;

namespace TdtOnline.Services;

/// <summary>
/// El temporizador para apagar: a los 15, 30, 60 o 90 minutos se para la tele o la radio. Sin
/// Android: la pantalla (o el servicio de la radio) mira <see cref="Remaining"/> y programa el aviso.
/// </summary>
public sealed class SleepTimer
{
    /// <summary>Lo que se puede elegir, en minutos; 0 = apagado.</summary>
    public static readonly IReadOnlyList<int> Choices = [0, 15, 30, 60, 90];

    private readonly Func<DateTime> _utcNow;

    public SleepTimer(Func<DateTime>? utcNow = null) => _utcNow = utcNow ?? (() => DateTime.UtcNow);

    /// <summary>Cuando se para (UTC), o null si no esta puesto.</summary>
    public DateTime? EndsAtUtc { get; private set; }

    public bool IsSet => EndsAtUtc is not null;

    /// <summary>Lo que falta, o null si no esta puesto (cero o menos = ya toca parar).</summary>
    public TimeSpan? Remaining => EndsAtUtc is { } end ? end - _utcNow() : null;

    public bool IsDue => Remaining is { } left && left <= TimeSpan.Zero;

    /// <summary>Lo pone a esos minutos (0 = lo quita).</summary>
    public void Set(int minutes) => EndsAtUtc = minutes > 0 ? _utcNow().AddMinutes(minutes) : null;

    public void Cancel() => EndsAtUtc = null;

    /// <summary>La eleccion que esta marcada: la mas cercana por arriba a lo que falta, o 0 si no esta puesto.</summary>
    public int SelectedChoice()
    {
        if (Remaining is not { } left)
            return 0;

        foreach (var minutes in Choices)
        {
            if (minutes > 0 && left.TotalMinutes <= minutes)
                return minutes;
        }

        return Choices[^1];
    }

    /// <summary>Una linea de la lista: «Apagado» o «30 minutos».</summary>
    public static string ChoiceText(int minutes) =>
        minutes == 0 ? Loc.Get("SleepOff") : Loc.Format("SleepMinutes", minutes);

    /// <summary>Lo que se lee en el reproductor: «Se apaga en 28 min»; null si no esta puesto.</summary>
    public string? StatusText()
    {
        if (Remaining is not { } left)
            return null;

        var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
        return Loc.Format("SleepStatus", minutes);
    }
}
