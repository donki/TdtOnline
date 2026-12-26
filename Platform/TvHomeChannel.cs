using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Media.TV;
using Android.OS;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// La fila «TDT Online» de la pantalla de inicio de Android TV (Android 8 en adelante): un canal de
/// vista previa con los favoritos de la tele. Cada tarjeta abre ese canal directamente, sin pasar
/// por la lista (con el enlace de <see cref="DeepLink"/>).
/// </summary>
/// <remarks>
/// Es del propio proveedor de la tele (<c>TvContract</c>), sin bibliotecas. Una aplicacion solo
/// toca sus propios canales, pero el manifiesto tiene que llevar READ/WRITE_EPG_DATA. Si los favoritos no han
/// cambiado desde la ultima vez (<see cref="HomeSurfaces.Signature"/>) no se rehace nada.
/// </remarks>
public static class TvHomeChannel
{
    /// <summary>Es una tele (Android TV o Google TV), no un movil ni una tablet.</summary>
    public static bool IsTelevision(Context context) =>
        context.PackageManager?.HasSystemFeature(PackageManager.FeatureLeanback) == true;

    /// <summary>Hay pantalla de inicio de Android TV con canales (una tele de Android 8 o mas).</summary>
    public static bool Supported(Context context) =>
        Build.VERSION.SdkInt >= BuildVersionCodes.O
        && context.PackageManager?.HasSystemFeature(PackageManager.FeatureLeanback) == true;

    /// <summary>Pone la fila al dia con estos favoritos (en un hilo que no sea el de la interfaz).</summary>
    public static void Sync(Context context, IReadOnlyList<SurfaceEntry> favorites, UserPreferences prefs)
    {
        if (!Supported(context) || context.ContentResolver is not { } resolver)
            return;

        var signature = HomeSurfaces.Signature(favorites);
        var id = prefs.TvHomeChannelId;
        if (id != 0 && !Exists(resolver, id))
            id = 0;
        if (id != 0 && signature == prefs.TvHomeSignature)
            return;

        if (id == 0)
        {
            id = CreateChannel(context, resolver);
            if (id == 0)
                return;
            prefs.TvHomeChannelId = id;
        }

        // Se rehace entera: son unos pocos favoritos y asi el orden es siempre el de la lista.
        resolver.Delete(TvContract.BuildPreviewProgramsUriForChannel(id)!, null, null);
        var weight = favorites.Count;
        foreach (var entry in favorites)
        {
            var values = new ContentValues();
            values.Put(TvContract.PreviewPrograms.ColumnChannelId, id);
            values.Put(TvContract.PreviewPrograms.ColumnType, (int)PreviewType.Channel);
            values.Put(TvContract.PreviewPrograms.ColumnTitle, entry.Name);
            if (entry.Number > 0)
                values.Put(TvContract.PreviewPrograms.ColumnShortDescription, entry.Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (entry.LogoUrl is not null)
                values.Put(TvContract.PreviewPrograms.ColumnPosterArtUri, entry.LogoUrl);
            values.Put(TvContract.PreviewPrograms.ColumnPosterArtAspectRatio, (int)PreviewAspectRatio.A11);
            values.Put(TvContract.PreviewPrograms.ColumnIntentUri, LinkIntent(context, entry.Link).ToUri(IntentUriType.Scheme));
            values.Put(TvContract.PreviewPrograms.ColumnInternalProviderId, entry.Name);
            values.Put(TvContract.PreviewPrograms.ColumnWeight, weight--);
            resolver.Insert(TvContract.PreviewPrograms.ContentUri!, values);
        }

        prefs.TvHomeSignature = signature;
    }

    /// <summary>El intent que abre un canal de la fila (o de un acceso directo o del widget).</summary>
    public static Intent LinkIntent(Context context, string link) =>
        new Intent(Intent.ActionView, Android.Net.Uri.Parse(link)).SetClass(context, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask);

    private static bool Exists(ContentResolver resolver, long id)
    {
        using var cursor = resolver.Query(TvContract.BuildChannelUri(id)!, [TvContract.Channels.InterfaceConsts.Id], null, null, null);
        return cursor is not null && cursor.MoveToFirst();
    }

    private static long CreateChannel(Context context, ContentResolver resolver)
    {
        var values = new ContentValues();
        values.Put(TvContract.Channels.ColumnType, TvContract.Channels.TypePreview);
        values.Put(TvContract.Channels.ColumnDisplayName, "TDT Online");
        values.Put(TvContract.Channels.ColumnAppLinkIntentUri,
            new Intent(context, typeof(MainActivity)).SetAction(Intent.ActionMain).ToUri(IntentUriType.Scheme));
        var uri = resolver.Insert(TvContract.Channels.ContentUri!, values);
        if (uri is null)
            return 0;

        var id = ContentUris.ParseId(uri);
        WriteLogo(context, resolver, id);
        try
        {
            // La primera fila de una aplicacion sale sin preguntar.
            TvContract.RequestChannelBrowsable(context, id);
        }
        catch (Exception)
        {
            // Algun lanzador no lo admite: la fila queda en «Personalizar canales» para activarla a mano.
        }

        return id;
    }

    private static void WriteLogo(Context context, ContentResolver resolver, long id)
    {
        try
        {
            using var bitmap = BitmapFactory.DecodeResource(context.Resources, Resource.Drawable.logo);
            if (bitmap is null)
                return;
            using var stream = resolver.OpenOutputStream(TvContract.BuildChannelLogoUri(id)!);
            bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream!);
        }
        catch (Exception)
        {
            // Sin logotipo la fila sale con la inicial: no es para dejar de ponerla.
        }
    }
}
