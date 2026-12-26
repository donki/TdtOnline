using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// Pone al dia lo que se ve fuera de la aplicacion con los favoritos de la tele: la fila de la
/// pantalla de inicio de Android TV (<see cref="TvHomeChannel"/>), el widget
/// (<see cref="FavoritesWidget"/>) y los accesos directos de la pulsacion larga en el icono. Que
/// sale en cada uno lo decide <see cref="HomeSurfaces"/>, probado sin dispositivo.
/// </summary>
public static class AppSurfaces
{
    private const string WidgetFile = "widget_favorites.json";
    private static int _running;

    /// <summary>
    /// En segundo plano (escribir en el proveedor de la tele y bajar logotipos no va en el hilo de la
    /// interfaz). Si ya hay una puesta al dia en marcha se salta: la siguiente coge lo ultimo.
    /// </summary>
    public static void UpdateInBackground(Context context, IReadOnlyList<Category> raw)
    {
        if (raw.Count == 0 || Interlocked.Exchange(ref _running, 1) == 1)
            return;

        var app = context.ApplicationContext ?? context;
        _ = Task.Run(() =>
        {
            try
            {
                Update(app, raw);
            }
            catch (Exception ex)
            {
                // Lo de fuera no es para tumbar la aplicacion: se apunta y la proxima vez se reintenta.
                Android.Util.Log.Warn("TdtOnline", "AppSurfaces: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        });
    }

    /// <summary>Lo mismo, en el hilo que llama (las pruebas del dispositivo).</summary>
    public static void Update(Context context, IReadOnlyList<Category> raw)
    {
        var prefs = new UserPreferences(context);
        var favorites = HomeSurfaces.Favorites(raw, prefs.GetFavorites(), prefs.ChannelLanguage);

        SaveForWidget(context, favorites);
        UpdateShortcuts(context, HomeSurfaces.Shortcuts(raw, prefs.GetFavorites(), prefs.LastChannel, prefs.ChannelLanguage));
        TvHomeChannel.Sync(context, favorites, prefs);
    }

    // =====================================================================
    //  Widget
    // =====================================================================

    /// <summary>Lo que pinta el widget (lo lee <see cref="FavoritesWidgetService"/>).</summary>
    public static IReadOnlyList<SurfaceEntry> WidgetEntries(Context context)
    {
        var path = System.IO.Path.Combine(context.FilesDir!.AbsolutePath, WidgetFile);
        return HomeSurfaces.Deserialize(File.Exists(path) ? File.ReadAllText(path) : null);
    }

    private static void SaveForWidget(Context context, IReadOnlyList<SurfaceEntry> favorites)
    {
        var path = System.IO.Path.Combine(context.FilesDir!.AbsolutePath, WidgetFile);
        var text = HomeSurfaces.Serialize(favorites);
        if (File.Exists(path) && File.ReadAllText(path) == text)
            return;

        File.WriteAllText(path, text);
        FavoritesWidget.Refresh(context);
    }

    // =====================================================================
    //  Accesos directos (pulsacion larga en el icono, Android 7.1 en adelante)
    // =====================================================================

    private static void UpdateShortcuts(Context context, IReadOnlyList<SurfaceEntry> entries)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.NMr1)
            return;

        if (context.GetSystemService(Java.Lang.Class.FromType(typeof(ShortcutManager))) is not ShortcutManager manager)
            return;

        var max = Math.Min(entries.Count, Math.Max(0, manager.MaxShortcutCountPerActivity));
        var shortcuts = new List<ShortcutInfo>();
        for (var i = 0; i < max; i++)
        {
            var entry = entries[i];
            shortcuts.Add(new ShortcutInfo.Builder(context, "channel" + i)
                .SetShortLabel(entry.Name)!
                .SetLongLabel(entry.Name)!
                .SetIcon(ShortcutIcon(context, entry.LogoUrl))!
                .SetIntent(TvHomeChannel.LinkIntent(context, entry.Link))!
                .SetRank(i)!
                .Build()!);
        }

        manager.SetDynamicShortcuts(shortcuts);
    }

    /// <summary>El logotipo del canal si ya esta en la copia de disco; si no, el icono de la aplicacion.</summary>
    private static Icon ShortcutIcon(Context context, string? logoUrl)
    {
        if (LoadLogo(context, logoUrl, 192) is { } bitmap)
            return Icon.CreateWithBitmap(bitmap)!;
        return Icon.CreateWithResource(context, Resource.Mipmap.ic_launcher)!;
    }

    /// <summary>Un logotipo de la copia en disco, reducido a ese lado; null si no esta bajado.</summary>
    public static Bitmap? LoadLogo(Context context, string? url, int maxSide)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var path = new LogoStore(context.CacheDir!.AbsolutePath).PathFor(url);
        if (!File.Exists(path))
            return null;

        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
            return null;

        using var options = new BitmapFactory.Options { InSampleSize = LogoStore.SampleSize(bounds.OutWidth, bounds.OutHeight, maxSide) };
        return BitmapFactory.DecodeFile(path, options);
    }

    /// <summary>Los widgets que hay puestos (para las pruebas y para no hacer nada si no hay).</summary>
    public static int[] WidgetIds(Context context) =>
        AppWidgetManager.GetInstance(context)?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(FavoritesWidget)))) ?? [];
}
