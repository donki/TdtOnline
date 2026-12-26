using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;
using TdtOnline.Localization;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// El widget de la pantalla de inicio del movil: los canales favoritos de la tele, con su logotipo y
/// su numero; tocar uno lo abre directamente. Tocar la cabecera abre la aplicacion.
/// </summary>
/// <remarks>
/// Lo que pinta lo deja <see cref="AppSurfaces"/> en una copia (el sistema pinta el widget cuando
/// quiere y no puede esperar a bajar la lista). Las tarjetas las da <see cref="FavoritesWidgetService"/>.
/// </remarks>
[BroadcastReceiver(Label = "TDT Online", Exported = true)]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget_favorites_info")]
public sealed class FavoritesWidget : AppWidgetProvider
{
    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null)
            return;

        foreach (var id in appWidgetIds)
            appWidgetManager.UpdateAppWidget(id, Build(context, id));
    }

    /// <summary>Los favoritos han cambiado: se vuelven a pintar todos los widgets puestos.</summary>
    public static void Refresh(Context context)
    {
        var ids = AppSurfaces.WidgetIds(context);
        if (ids.Length == 0)
            return;

        var manager = AppWidgetManager.GetInstance(context)!;
        foreach (var id in ids)
            manager.UpdateAppWidget(id, Build(context, id));
#pragma warning disable CA1422 // la lista con servicio vale en todas las versiones (la nueva es de Android 12)
        manager.NotifyAppWidgetViewDataChanged(ids, Resource.Id.widget_list);
#pragma warning restore CA1422
    }

    private static RemoteViews Build(Context context, int widgetId)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_favorites);
        views.SetTextViewText(Resource.Id.widget_title, Loc.Get("Favorites"));
        views.SetTextViewText(Resource.Id.widget_empty, Loc.Get("WidgetEmpty"));

        var open = PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        views.SetOnClickPendingIntent(Resource.Id.widget_header, open);
        views.SetOnClickPendingIntent(Resource.Id.widget_empty, open);

        var service = new Intent(context, typeof(FavoritesWidgetService))
            .PutExtra(AppWidgetManager.ExtraAppwidgetId, widgetId)!;
        // Un intent distinto por widget: si no, Android reutiliza la misma lista para todos.
        service.SetData(Android.Net.Uri.Parse(service.ToUri(IntentUriType.Scheme)));
#pragma warning disable CA1422
        views.SetRemoteAdapter(Resource.Id.widget_list, service);
#pragma warning restore CA1422
        views.SetEmptyView(Resource.Id.widget_list, Resource.Id.widget_empty);

        // Cada tarjeta pone su enlace encima de este (mutable: desde Android 12 hace falta para rellenarlo).
        var template = PendingIntent.GetActivity(context, 1,
            new Intent(Intent.ActionView).SetClass(context, typeof(MainActivity)),
            PendingIntentFlags.Mutable | PendingIntentFlags.UpdateCurrent)!;
        views.SetPendingIntentTemplate(Resource.Id.widget_list, template);
        return views;
    }
}

/// <summary>Las tarjetas del widget de favoritos.</summary>
[Service(Permission = "android.permission.BIND_REMOTEVIEWS", Exported = false)]
public sealed class FavoritesWidgetService : RemoteViewsService
{
    public override IRemoteViewsFactory? OnGetViewFactory(Intent? intent) => new Factory(ApplicationContext!);

    private sealed class Factory(Context context) : Java.Lang.Object, RemoteViewsService.IRemoteViewsFactory
    {
        private IReadOnlyList<SurfaceEntry> _entries = [];

        public int Count => _entries.Count;

        public bool HasStableIds => false;

        public RemoteViews? LoadingView => null;

        public int ViewTypeCount => 1;

        public long GetItemId(int position) => position;

        public void OnCreate() => _entries = AppSurfaces.WidgetEntries(context);

        public void OnDataSetChanged() => _entries = AppSurfaces.WidgetEntries(context);

        public void OnDestroy() => _entries = [];

        public RemoteViews? GetViewAt(int position)
        {
            if (position < 0 || position >= _entries.Count)
                return null;

            var entry = _entries[position];
            var views = new RemoteViews(context.PackageName, Resource.Layout.widget_item);
            views.SetTextViewText(Resource.Id.widget_item_name, HomeLogic.NumberedName(entry.Number, entry.Name));
            if (AppSurfaces.LoadLogo(context, entry.LogoUrl, 160) is { } logo)
                views.SetImageViewBitmap(Resource.Id.widget_item_logo, logo);
            else
                views.SetImageViewResource(Resource.Id.widget_item_logo, Resource.Drawable.ic_tv);

            views.SetOnClickFillInIntent(Resource.Id.widget_item, new Intent().SetData(Android.Net.Uri.Parse(entry.Link)));
            return views;
        }
    }
}
