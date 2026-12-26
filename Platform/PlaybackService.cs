using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Media3.Common;
using AndroidX.Media3.Session;
using Google.Common.Util.Concurrent;
using TdtOnline.Services;
using static AndroidX.Media3.Session.MediaLibraryService;

namespace TdtOnline.Platform;

/// <summary>
/// La radio para el resto del sistema: la sesion de medios de Media3 sobre <see cref="RadioEngine"/>.
/// Con ella salen la notificacion con la emisora y sus botones, los controles de la pantalla de
/// bloqueo, los botones de los auriculares y del Bluetooth, y Android Auto (con la biblioteca de
/// <see cref="MediaLibraryTree"/>: favoritas y categorias).
/// </summary>
/// <remarks>
/// Media3 pasa el servicio a primer plano mientras suena (tipo <c>mediaPlayback</c>) y lo baja al
/// pausar. Cuando la radio se para del todo (atras en el reproductor, el temporizador) el servicio
/// se va.
/// </remarks>
[Service(Exported = true, Label = "TDT Online", ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
[IntentFilter(["androidx.media3.session.MediaLibraryService", "android.media.browse.MediaBrowserService"])]
public sealed class PlaybackService : MediaLibraryService
{
    private MediaLibrarySession? _session;
    private RadioEngine? _engine;

    /// <summary>El que esta en marcha (para las pruebas del dispositivo).</summary>
    public static PlaybackService? Running { get; private set; }

    public MediaLibrarySession? Session => _session;

    public override void OnCreate()
    {
        base.OnCreate();
        _engine = RadioEngine.Get(this);
        _engine.Stopped += OnEngineStopped;
        _session = new MediaLibrarySession.Builder(this, _engine.Player, new LibraryCallback(_engine))
            .SetSessionActivity(SessionActivity(this))!
            .Build();
        AddSession(_session);
        Running = this;
    }

    /// <summary>Tocar la notificacion vuelve al reproductor de la radio, enganchado a la que suena.</summary>
    internal static PendingIntent SessionActivity(Context context)
    {
        var intent = new Intent(context, typeof(PlayerActivity))
            .PutExtra(PlayerActivity.ExtraAttach, true)!
            .AddFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask);
        return PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    public override MediaLibrarySession? OnGetSessionFromMediaLibraryService(MediaSession.ControllerInfo? controllerInfo) => _session;

    public override MediaSession? OnGetSession(MediaSession.ControllerInfo? controllerInfo) => _session;

    /// <summary>Al quitar la app de recientes: si no suena, el servicio se va; si suena, sigue.</summary>
    public override void OnTaskRemoved(Intent? rootIntent)
    {
        if (_engine is null || !_engine.Player.PlayWhenReady || _engine.Player.MediaItemCount == 0)
            StopSelf();
    }

    private void OnEngineStopped() => StopSelf();

    public override void OnDestroy()
    {
        if (_engine is not null)
            _engine.Stopped -= OnEngineStopped;
        _session?.Release();
        _session = null;
        if (ReferenceEquals(Running, this))
            Running = null;
        base.OnDestroy();
    }

    /// <summary>Lo que pregunta el coche: la raiz, las carpetas y las emisoras.</summary>
    private sealed class LibraryCallback(RadioEngine engine) : Java.Lang.Object, MediaLibrarySession.ICallback
    {
        public IListenableFuture OnGetLibraryRoot(MediaLibrarySession? session, MediaSession.ControllerInfo? browser, LibraryParams? @params) =>
            TaskFuture.Done(LibraryResult.OfItem(ToItem(MediaLibraryTree.Root), @params));

        public IListenableFuture OnGetChildren(MediaLibrarySession? session, MediaSession.ControllerInfo? browser, string? parentId, int page, int pageSize, LibraryParams? @params) =>
            TaskFuture.From(ChildrenAsync(parentId ?? string.Empty, page, pageSize, @params));

        private async Task<Java.Lang.Object?> ChildrenAsync(string parentId, int page, int pageSize, LibraryParams? @params)
        {
            var categories = await engine.CatalogAsync();
            var favorites = engine.Favorites();
            if (MediaLibraryTree.StationsIn(parentId, categories, favorites) is { } stations)
                engine.Browsed(stations);

            var nodes = MediaLibraryTree.Page(MediaLibraryTree.Children(parentId, categories, favorites), page, pageSize);
            return LibraryResult.OfItemList(nodes.Select(ToItem).ToList(), @params);
        }

        public IListenableFuture OnGetItem(MediaLibrarySession? session, MediaSession.ControllerInfo? browser, string? mediaId) =>
            TaskFuture.From(ItemAsync(mediaId ?? string.Empty));

        private async Task<Java.Lang.Object?> ItemAsync(string mediaId)
        {
            var node = MediaLibraryTree.Find(mediaId, await engine.CatalogAsync(), engine.Favorites());
            return node is null ? LibraryResult.OfError(SessionError.ErrorBadValue) : LibraryResult.OfItem(ToItem(node), null);
        }

        /// <summary>
        /// Lo que se manda a sonar: emisoras de la biblioteca (las pone <see cref="ChannelPlayer"/>) o
        /// una busqueda por voz («pon Radio Nacional»), que se cambia por la primera emisora que coincide.
        /// </summary>
        public IListenableFuture OnAddMediaItems(MediaSession? mediaSession, MediaSession.ControllerInfo? controller, IList<MediaItem>? mediaItems) =>
            TaskFuture.From(AddAsync(mediaItems ?? []));

        private async Task<Java.Lang.Object?> AddAsync(IList<MediaItem> mediaItems)
        {
            var result = new List<MediaItem>();
            foreach (var item in mediaItems)
            {
                var query = SearchQuery(item);
                if (!string.IsNullOrWhiteSpace(query) && MediaLibraryTree.StationName(item.MediaId) is null)
                {
                    var match = ChannelLists.Search(await engine.CatalogAsync(), query).FirstOrDefault();
                    if (match is not null)
                        result.Add(ToItem(MediaLibraryTree.Station(match)));
                    continue;
                }

                result.Add(item);
            }

            return new Android.Runtime.JavaList<MediaItem>(result);
        }

        /// <summary>
        /// Lo que se dijo por voz («pon Radio Nacional»). <c>MediaItem.requestMetadata</c> no esta en el
        /// enlace .NET de Media3: se lee el campo por JNI (proguard.cfg lo conserva con su nombre).
        /// </summary>
        private static string? SearchQuery(MediaItem item)
        {
            var type = Android.Runtime.JNIEnv.GetObjectClass(item.Handle);
            try
            {
                var field = Android.Runtime.JNIEnv.GetFieldID(type, "requestMetadata", "Landroidx/media3/common/MediaItem$RequestMetadata;");
                var value = Android.Runtime.JNIEnv.GetObjectField(item.Handle, field);
                return Java.Lang.Object.GetObject<MediaItem.RequestMetadata>(value, Android.Runtime.JniHandleOwnership.TransferLocalRef)?.SearchQuery;
            }
            catch (Java.Lang.Throwable)
            {
                return null;
            }
            finally
            {
                Android.Runtime.JNIEnv.DeleteLocalRef(type);
            }
        }

        private static MediaItem ToItem(LibraryNode node)
        {
            var metadata = new MediaMetadata.Builder()
                .SetTitle(node.Title)!
                .SetSubtitle(node.Subtitle)!
                .SetIsBrowsable(Java.Lang.Boolean.ValueOf(!node.Playable))!
                .SetIsPlayable(Java.Lang.Boolean.ValueOf(node.Playable))!
                .SetMediaType(Java.Lang.Integer.ValueOf(node.Playable ? MediaMetadata.MediaTypeRadioStation : MediaMetadata.MediaTypeFolderRadioStations))!;
            if (node.ArtworkUrl is not null)
                metadata.SetArtworkUri(Android.Net.Uri.Parse(node.ArtworkUrl));

            return new MediaItem.Builder().SetMediaId(node.Id)!.SetMediaMetadata(metadata.Build())!.Build()!;
        }
    }
}
