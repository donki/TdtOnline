namespace TdtOnline.Services;

/// <summary>Que botones de canal enseñan la emision en lugar del logotipo (Ajustes, solo en la tele).</summary>
public enum PreviewMode
{
    /// <summary>Ninguno: siempre el logotipo.</summary>
    Off,

    /// <summary>Solo el boton en el que se esta. Es lo de fabrica.</summary>
    Focused,

    /// <summary>Todos los que se ven: el del foco en directo y los demas por turnos.</summary>
    All,
}

/// <summary>
/// A que canales les toca renovar su imagen cuando se enseñan todos: primero los que aun no han
/// enseñado nada y luego el que lleva mas tiempo sin renovarse. Sin Android, para probarlo (General 8.6).
/// </summary>
public sealed class PreviewTurns
{
    /// <summary>Una imagen mas reciente que esto no se renueva.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(15);

    /// <summary>Lo que se deja correr la emision antes de pasar a otro: la primera imagen puede salir a medias.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    /// <summary>Un canal que no da imagen en este tiempo pasa el turno.</summary>
    public static readonly TimeSpan GiveUp = TimeSpan.FromSeconds(10);

    /// <summary>Un canal que ha fallado no se vuelve a intentar hasta pasado esto.</summary>
    public static readonly TimeSpan RetryFailed = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, DateTime> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _failed = new(StringComparer.Ordinal);

    /// <summary>Cuantos canales se renuevan a la vez, ademas del que tiene el foco.</summary>
    public static int Rotating(PreviewMode mode, bool lowMemory) => mode != PreviewMode.All ? 0 : lowMemory ? 2 : 3;

    public void Shown(string channel, DateTime utcNow)
    {
        _shown[channel] = utcNow;
        _failed.Remove(channel);
    }

    public void Failed(string channel, DateTime utcNow) => _failed[channel] = utcNow;

    public bool HasFailed(string channel, DateTime utcNow) => _failed.TryGetValue(channel, out var at) && utcNow - at <= RetryFailed;

    /// <summary>El siguiente de los que se ven sin reproductor; null si no hay ninguno que probar.</summary>
    public string? Next(IEnumerable<string> visible, IReadOnlyCollection<string> playing, DateTime utcNow) =>
        visible
            .Where(name => !playing.Contains(name))
            .Where(name => !HasFailed(name, utcNow))
            .Where(name => !_shown.TryGetValue(name, out var at) || utcNow - at >= Fresh)
            .OrderBy(name => _shown.GetValueOrDefault(name, DateTime.MinValue))
            .FirstOrDefault();

    /// <summary>Si ese reproductor puede dejar ya el sitio a otro canal que espera.</summary>
    /// <param name="startedAt">Cuando empezo.</param>
    /// <param name="liveSince">Cuando llego la primera imagen; null si aun no.</param>
    public static bool GivesWay(DateTime startedAt, DateTime? liveSince, DateTime utcNow) =>
        liveSince is { } live ? utcNow - live >= Settle : utcNow - startedAt > GiveUp;

    public void Clear()
    {
        _shown.Clear();
        _failed.Clear();
    }
}
