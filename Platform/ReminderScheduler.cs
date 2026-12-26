using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// Las alarmas y las notificaciones de los avisos de la parrilla («avisame cuando empiece»). Que
/// avisos hay lo guarda <see cref="ProgramReminders"/>; aqui se programan con AlarmManager (una
/// alarma no exacta, sin permiso especial: puede llegar un minuto tarde) y, al sonar, sale la
/// notificacion, que al tocarla abre el canal.
/// </summary>
public static class ReminderScheduler
{
    public const string ChannelId = "program_reminders";

    /// <summary>Se avisa un minuto antes de la hora de la guia.</summary>
    private const long LeadMillis = 60_000;

    internal const string ExtraReminder = "reminder";

    public static ProgramReminders Store(Context context) => new(new SharedPreferencesStore(context, UserPreferences.PrefsName));

    public static void Schedule(Context context, ProgramReminder reminder)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
            return;

        var at = Math.Max(Java.Lang.JavaSystem.CurrentTimeMillis() + 1000, reminder.StartEpochSeconds * 1000 - LeadMillis);
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, at, AlarmIntent(context, reminder));
    }

    public static void Cancel(Context context, ProgramReminder reminder)
    {
        if (context.GetSystemService(Context.AlarmService) is AlarmManager alarms)
            alarms.Cancel(AlarmIntent(context, reminder));
    }

    /// <summary>Todos los que faltan (al encender el dispositivo o al actualizar la app se borran las alarmas).</summary>
    public static void ScheduleAll(Context context)
    {
        foreach (var reminder in Store(context).Upcoming())
            Schedule(context, reminder);
    }

    private static PendingIntent AlarmIntent(Context context, ProgramReminder reminder)
    {
        var intent = new Intent(context, typeof(ReminderReceiver)).PutExtra(ExtraReminder, reminder.Serialize())!;
        return PendingIntent.GetBroadcast(context, reminder.RequestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    /// <summary>La notificacion: «Empieza Telediario · En La 1 a las 21:00»; tocarla abre el canal.</summary>
    public static void Notify(Context context, ProgramReminder reminder)
    {
        EnsureChannel(context);
        var (title, text) = ProgramReminders.NotificationText(reminder);
        var open = PendingIntent.GetActivity(context, reminder.RequestCode,
            TvHomeChannel.LinkIntent(context, DeepLink.For(reminder.Kind, reminder.Channel)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(reminder.Kind == MediaKind.Radio ? Resource.Drawable.ic_radio : Resource.Drawable.ic_tv)!
            .SetContentTitle(title)!
            .SetContentText(text)!
            .SetContentIntent(open)!
            .SetAutoCancel(true)!
            .SetCategory(NotificationCompat.CategoryReminder)!
            .SetPriority(NotificationCompat.PriorityHigh)!
            .Build()!;

        try
        {
            NotificationManagerCompat.From(context)!.Notify(reminder.RequestCode, notification);
        }
        catch (Java.Lang.SecurityException)
        {
            // Sin permiso para avisar (lo quito el usuario): no hay nada mas que hacer.
        }
    }

    private static void EnsureChannel(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var channel = new NotificationChannel(ChannelId, Localization.Loc.Get("ReminderChannel"), NotificationImportance.High);
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).CreateNotificationChannel(channel);
    }
}

/// <summary>Suena la alarma de un aviso: la notificacion y fuera de la lista.</summary>
[BroadcastReceiver(Exported = false)]
public sealed class ReminderReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || ProgramReminder.Deserialize(intent?.GetStringExtra(ReminderScheduler.ExtraReminder) ?? string.Empty) is not { } reminder)
            return;

        Localization.Loc.Override = new UserPreferences(context).Language;
        ReminderScheduler.Notify(context, reminder);
        ReminderScheduler.Store(context).Remove(reminder);
    }
}

/// <summary>Al encender el dispositivo o al actualizar la app: los avisos que faltan, otra vez programados.</summary>
[BroadcastReceiver(Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class ReminderBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null)
            ReminderScheduler.ScheduleAll(context);
    }
}
