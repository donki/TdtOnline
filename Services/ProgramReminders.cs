using System.Globalization;
using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Un «avísame cuando empiece»: el canal, el programa y cuando empieza.</summary>
public sealed record ProgramReminder(MediaKind Kind, string Channel, string Title, long StartEpochSeconds)
{
    /// <summary>Lo que identifica el aviso (para quitarlo, para el numero de la alarma).</summary>
    public string Key => $"{(Kind == MediaKind.Radio ? "r" : "t")}|{Channel.ToLowerInvariant()}|{StartEpochSeconds}";

    /// <summary>Un numero estable para la alarma y la notificacion de este aviso.</summary>
    public int RequestCode
    {
        get
        {
            // FNV-1a: string.GetHashCode cambia en cada arranque y la alarma tiene que poder quitarse luego.
            var hash = 2166136261u;
            foreach (var c in Key)
                hash = (hash ^ c) * 16777619u;
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    public DateTimeOffset StartTime => DateTimeOffset.FromUnixTimeSeconds(StartEpochSeconds).ToLocalTime();

    /// <summary>Una linea guardada: tipo, inicio, canal y titulo separados por tabuladores.</summary>
    internal string Serialize() =>
        string.Join('\t', Kind == MediaKind.Radio ? "radio" : "tv", StartEpochSeconds.ToString(CultureInfo.InvariantCulture), Clean(Channel), Clean(Title));

    internal static ProgramReminder? Deserialize(string line)
    {
        var parts = line.Split('\t');
        if (parts.Length != 4 || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
            || parts[2].Length == 0)
        {
            return null;
        }

        return new(parts[0] == "radio" ? MediaKind.Radio : MediaKind.Tv, parts[2], parts[3], start);
    }

    private static string Clean(string text) => text.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}

/// <summary>
/// Los avisos de la parrilla guardados en las preferencias, sin Android: ponerlos y quitarlos, los
/// que quedan por sonar y el texto de la notificacion. Las alarmas las programa la parte de Android
/// (<c>ReminderScheduler</c>) con lo que diga esto.
/// </summary>
public sealed class ProgramReminders(IPreferenceStore store, Func<DateTime>? utcNow = null)
{
    private const string Key = "program_reminders";

    /// <summary>Los avisos que ya pasaron se guardan un rato por si el aviso llega tarde; luego se olvidan.</summary>
    private static readonly TimeSpan KeepAfterStart = TimeSpan.FromHours(1);

    private readonly Func<DateTime> _utcNow = utcNow ?? (() => DateTime.UtcNow);

    private long Now => new DateTimeOffset(_utcNow(), TimeSpan.Zero).ToUnixTimeSeconds();

    /// <summary>Los que quedan, del mas cercano al mas lejano (los viejos se olvidan al leer).</summary>
    public IReadOnlyList<ProgramReminder> All()
    {
        var limit = Now - (long)KeepAfterStart.TotalSeconds;
        return (store.GetStringSet(Key) ?? [])
            .Select(ProgramReminder.Deserialize)
            .OfType<ProgramReminder>()
            .Where(r => r.StartEpochSeconds >= limit)
            .GroupBy(r => r.Key).Select(g => g.First())
            .OrderBy(r => r.StartEpochSeconds)
            .ToList();
    }

    /// <summary>Los que aun no han empezado: los que hay que programar (al arrancar el dispositivo, por ejemplo).</summary>
    public IReadOnlyList<ProgramReminder> Upcoming() => All().Where(r => r.StartEpochSeconds > Now).ToList();

    public bool Has(MediaKind kind, string channel, long startEpochSeconds) =>
        All().Any(r => r.Key == new ProgramReminder(kind, channel, string.Empty, startEpochSeconds).Key);

    /// <summary>Solo se puede pedir aviso de lo que aun no ha empezado.</summary>
    public bool CanRemind(EpgProgram program) => program.StartEpochSeconds > Now;

    /// <summary>Lo pone o lo quita; true si queda puesto. Un programa que ya ha empezado no se pone.</summary>
    public bool Toggle(ProgramReminder reminder)
    {
        var list = All().ToList();
        var existing = list.FindIndex(r => r.Key == reminder.Key);
        if (existing >= 0)
        {
            list.RemoveAt(existing);
            Save(list);
            return false;
        }

        if (reminder.StartEpochSeconds <= Now)
            return false;

        list.Add(reminder);
        Save(list);
        return true;
    }

    /// <summary>Ya ha sonado: fuera.</summary>
    public void Remove(ProgramReminder reminder) => Save(All().Where(r => r.Key != reminder.Key).ToList());

    private void Save(IEnumerable<ProgramReminder> reminders) =>
        store.PutStringSet(Key, reminders.Select(r => r.Serialize()).ToList());

    /// <summary>El titulo y el texto de la notificacion: «Empieza Telediario» / «En La 1, ahora».</summary>
    public static (string Title, string Text) NotificationText(ProgramReminder reminder) =>
        (Loc.Format("ReminderTitle", reminder.Title), Loc.Format("ReminderText", reminder.Channel, reminder.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)));

    /// <summary>El aviso que sale al ponerlo o quitarlo.</summary>
    public static string ToggledText(ProgramReminder reminder, bool set) =>
        set
            ? Loc.Format("ReminderSet", reminder.Title, reminder.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture))
            : Loc.Format("ReminderRemoved", reminder.Title);
}
