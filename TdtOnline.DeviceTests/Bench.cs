using System.Text;
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.DeviceTests;

/// <summary>
/// Lo comun del banco del dispositivo: la Instrumentation, el servidor local con los datos
/// inventados, dejar la app como recien instalada y ayudas para esperar, pulsar teclas y abrir
/// pantallas.
/// </summary>
public static class Bench
{
    public static Instrumentation Instrumentation { get; set; } = null!;

    public static Context Ctx => Instrumentation.TargetContext!;

    private static LocalServer? _server;

    public static LocalServer Server => _server ??= StartServer();

    public static string TvList => Server.Url("/canales.json");

    public static string AudioUrl => Server.Url("/audio.mp3");

    public static string BrokenUrl => Server.Url("/roto.m3u8");

    public static string LogoUrl => Server.Url("/logo.png");

    private static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>
    /// Como recien instalada, en español, con las listas y las guias en el servidor local, y sin
    /// ninguna pantalla abierta.
    /// </summary>
    public static void Reset(string language = "es")
    {
        CloseAll();
        Ctx.GetSharedPreferences(UserPreferences.PrefsName, FileCreationMode.Private)!.Edit()!.Clear()!.Commit();
        foreach (var file in Directory.GetFiles(Ctx.CacheDir!.AbsolutePath, "*", SearchOption.AllDirectories))
            File.Delete(file);

        var prefs = new UserPreferences(Ctx);
        prefs.Language = language;
        prefs.ListUrls = [TvList];
        prefs.RadioTipShown = false;
        Loc.Override = language;

        ChannelCatalog.RadioList = Server.Url("/radio.json");
        ChannelCatalog.RadioFallback = null;
        EpgService.Sources = kind => [Server.Url(kind == MediaKind.Radio ? "/epg/RADIO.json" : "/epg/TV.json")];
        EpgService.ResetShared();
        PlayerPlaylist.Set(MediaKind.Tv, []);
        PlayerPlaylist.Set(MediaKind.Radio, []);
    }

    public static UserPreferences Prefs(MediaKind kind = MediaKind.Tv) => new(Ctx, kind);

    // =====================================================================
    //  Hilo de la interfaz y esperas
    // =====================================================================

    public static void OnMain(Action action)
    {
        // Ya en el hilo de la interfaz (una condicion de WaitFor que usa otra ayuda): directamente.
        if (Looper.MyLooper() == Looper.MainLooper)
        {
            action();
            return;
        }

        Exception? error = null;
        Instrumentation.RunOnMainSync(new Java.Lang.Runnable(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }));
        if (error is not null)
            throw new InvalidOperationException("Fallo en el hilo de la interfaz: " + error.Message, error);
    }

    public static T OnMain<T>(Func<T> func)
    {
        T result = default!;
        OnMain(() => { result = func(); });
        return result;
    }

    public static void Idle() => Instrumentation.WaitForIdleSync();

    /// <summary>Espera a que se cumpla (mirado en el hilo de la interfaz); si no llega, falla diciendo que.</summary>
    public static void WaitFor(Func<bool> condition, string what, int timeoutMs = 20000)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            if (OnMain(condition))
                return;
            Thread.Sleep(100);
        }

        Assert.Fail($"No ha pasado en {timeoutMs / 1000} s: {what}");
    }

    /// <summary>Una tecla del mando (abajo y arriba), a la ventana que tenga el foco.</summary>
    /// <remarks>
    /// Si la tecla abre o cierra una pantalla, la de soltar espera a que la nueva tenga el foco: mandada
    /// antes, Android la retiene y, si el emulador va lento, da la aplicacion por colgada (ANR).
    /// </remarks>
    public static void Key(Keycode key)
    {
        var before = Activities.LastOrDefault();
        Instrumentation.SendKeySync(new KeyEvent(KeyEventActions.Down, key));
        Idle();
        Thread.Sleep(300); // lo que tarda en apuntarse una pantalla nueva
        WaitFor(() => Activities.LastOrDefault() is not { } top || ReferenceEquals(top, before) && !top.IsFinishing
                || top.IsFinishing || top.IsDestroyed || top.HasWindowFocus,
            $"el foco tras {key}");
        Instrumentation.SendKeySync(new KeyEvent(KeyEventActions.Up, key));
        Idle();
    }

    // =====================================================================
    //  Pantallas
    // =====================================================================

    private static readonly List<Activity> Live = [];
    private static bool _watching;

    /// <summary>Las pantallas abiertas ahora mismo, la ultima la de arriba.</summary>
    public static IReadOnlyList<Activity> Activities
    {
        get
        {
            lock (Live)
                return Live.ToList();
        }
    }

    public static T Start<T>(Intent? intent = null) where T : Activity
    {
        Watch();
        intent ??= new Intent(Ctx, typeof(T));
        intent.AddFlags(ActivityFlags.NewTask);
        var activity = (T)Instrumentation.StartActivitySync(intent)!;
        Idle();
        return activity;
    }

    /// <summary>La pantalla de ese tipo que se abra a continuacion de <paramref name="action"/>.</summary>
    public static T Opens<T>(Action action, int timeoutMs = 15000) where T : Activity
    {
        Watch();
        var monitor = Instrumentation.AddMonitor(Java.Lang.Class.FromType(typeof(T)).Name, null, false)!;
        try
        {
            action();
            var activity = Instrumentation.WaitForMonitorWithTimeout(monitor, timeoutMs);
            Assert.True(activity is not null, $"No se ha abierto {typeof(T).Name}");
            Idle();
            return (T)activity!;
        }
        finally
        {
            Instrumentation.RemoveMonitor(monitor);
        }
    }

    /// <summary>
    /// Las vistas raiz de todas las ventanas de la app (pantallas, dialogos, avisos): los dialogos no
    /// cuelgan de ninguna actividad. Por reflexion de WindowManagerGlobal (permitido hasta Android 16).
    /// </summary>
    public static IReadOnlyList<View> RootViews()
    {
        var type = Java.Lang.Class.ForName("android.view.WindowManagerGlobal");
        var instance = type.GetMethod("getInstance")!.Invoke(null);
        var field = type.GetDeclaredField("mViews");
        field.Accessible = true;
        var views = Android.Runtime.JavaList.FromJniHandle(field.Get(instance)!.Handle, Android.Runtime.JniHandleOwnership.DoNotTransfer);
        var result = new List<View>();
        foreach (var item in views)
        {
            if (item is Java.Lang.Object o && o.JavaCast<View>() is { } v)
                result.Add(v);
        }

        return result;
    }

    /// <summary>Cierra todas las pantallas abiertas y espera a que se destruyan.</summary>
    public static void CloseAll()
    {
        Watch();
        foreach (var activity in Activities.AsEnumerable().Reverse())
            OnMain(activity.Finish);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (Activities.Count > 0 && watch.ElapsedMilliseconds < 10000)
            Thread.Sleep(100);
        Idle();
    }

    private static void Watch()
    {
        if (_watching)
            return;
        _watching = true;
        ((Application)Ctx.ApplicationContext!).RegisterActivityLifecycleCallbacks(new Tracker());
    }

    private sealed class Tracker : Java.Lang.Object, Application.IActivityLifecycleCallbacks
    {
        public void OnActivityCreated(Activity activity, Bundle? savedInstanceState)
        {
            lock (Live)
                Live.Add(activity);
        }

        public void OnActivityDestroyed(Activity activity)
        {
            lock (Live)
                Live.Remove(activity);
        }

        public void OnActivityPaused(Activity activity) { }
        public void OnActivityResumed(Activity activity) { }
        public void OnActivitySaveInstanceState(Activity activity, Bundle outState) { }
        public void OnActivityStarted(Activity activity) { }
        public void OnActivityStopped(Activity activity) { }
    }

    // =====================================================================
    //  Datos inventados (General 1.6)
    // =====================================================================

    private static LocalServer StartServer()
    {
        var server = new LocalServer();
        server.Set("/canales.json", TvJson(server.Root));
        server.Set("/radio.json", RadioJson(server.Root));
        server.Set("/epg/TV.json", Guide(("La 1.TV", "Telediario"), ("La 2.TV", "Documental"), ("Autonomica 1.TV", "Noticias")));
        server.Set("/epg/RADIO.json", Guide(("Radio Uno", "Magacin")));
        server.Set("/logo.png", "image/png", Logo(64));
        server.Set("/logo-enorme.png", "image/png", Logo(3000));
        server.Set("/audio.mp3", "audio/wav", Silence(seconds: 120));
        server.Set("/video.mp4", "video/mp4", Asset("video.mp4"));
        return server;
    }

    /// <summary>
    /// La lista de la tele: tres canales generalistas (uno que falla y pasa al siguiente, otro que
    /// solo falla), nueve autonomicos (para los bordes de la rejilla, con idioma) y dos del mundo.
    /// </summary>
    private static string TvJson(string root)
    {
        var audio = root + "/audio.mp3";
        var broken = root + "/roto.m3u8";
        var logo = root + "/logo.png";
        object Ch(string name, string? epg, string[] urls, params string[] languages) =>
            new { name, logo, epg_id = epg, urls, languages };

        return JsonSerializer.Serialize(new
        {
            languages = new Dictionary<string, object>
            {
                ["spa"] = new { es = "Español", en = "Spanish" },
                ["cat"] = new { es = "Catalán", en = "Catalan" },
                ["eng"] = new { es = "Inglés", en = "English" },
            },
            categories = new object[]
            {
                new { name = "Generalistas", channels = new[]
                {
                    Ch("La 1", "La 1.TV", [broken, audio], "spa"),
                    Ch("La 2", "La 2.TV", [root + "/video.mp4"], "spa"),
                    Ch("Canal Roto", null, [broken], "spa"),
                } },
                new { name = "Autonomicas", channels = Enumerable.Range(1, 9)
                    .Select(i => Ch($"Autonomica {i}", i == 1 ? "Autonomica 1.TV" : null, [audio], i % 2 == 0 ? "cat" : "spa"))
                    .ToArray() },
                new { name = "Mundo · Noticias", channels = new[]
                {
                    Ch("World One", null, [audio], "eng"),
                    Ch("World Two", null, [audio], "eng"),
                } },
            },
        });
    }

    /// <summary>Un fichero de Assets: el video es la carta de ajuste que genera ffmpeg (testsrc).</summary>
    private static byte[] Asset(string name)
    {
        using var input = Application.Context.Assets!.Open(name);
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }

    private static string RadioJson(string root) => JsonSerializer.Serialize(new
    {
        categories = new object[]
        {
            new { name = "Populares", channels = new object[]
            {
                new { name = "Radio Uno", logo = root + "/logo.png", epg_id = "Radio Uno", urls = new[] { root + "/audio.mp3" } },
                new { name = "Radio Dos", urls = new[] { root + "/audio.mp3" } },
            } },
        },
    });

    /// <summary>La guia: por canal, lo que acaba de pasar, lo de ahora (con descripcion) y dos mas, uno mañana.</summary>
    private static string Guide(params (string Channel, string Title)[] channels) =>
        JsonSerializer.Serialize(channels.Select(c => new
        {
            name = c.Channel,
            events = new object[]
            {
                new { t = c.Title + " anterior", hi = Now - 7200, hf = Now - 600 },
                new { t = c.Title, d = "Descripcion de " + c.Title, hi = Now - 600, hf = Now + 3000 },
                new { t = c.Title + " despues", hi = Now + 3000, hf = Now + 6600 },
                new { t = c.Title + " mañana", hi = Now + 86400, hf = Now + 90000 },
            },
        }));

    /// <summary>Un logotipo inventado: un cuadrado de color (los hay enormes en las listas de verdad).</summary>
    private static byte[] Logo(int side)
    {
        using var bitmap = Bitmap.CreateBitmap(side, side, Bitmap.Config.Rgb565!)!;
        bitmap.EraseColor(Color.Rgb(63, 81, 181));
        using var stream = new MemoryStream();
        bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream);
        return stream.ToArray();
    }

    /// <summary>Silencio en WAV (8 kHz, 16 bits, mono): ExoPlayer lo reconoce por el contenido.</summary>
    private static byte[] Silence(int seconds)
    {
        const int rate = 8000;
        var data = rate * 2 * seconds;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + data);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(data);
        w.Write(new byte[data]);
        w.Flush();
        return stream.ToArray();
    }
}
