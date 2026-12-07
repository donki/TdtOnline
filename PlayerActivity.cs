using Android.Content;
using TdtOnline.Models;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.UI;
using TdtOnline.Services;

namespace TdtOnline;

/// <summary>
/// Reproduce un canal en directo a pantalla completa con ExoPlayer (Media3).
/// </summary>
/// <remarks>
/// Que direccion probar, el favorito y la guia los lleva <see cref="PlayerPresenter"/> (probado sin
/// dispositivo); aqui solo esta ExoPlayer y las vistas. En la tele el mando maneja el PlayerView
/// (pausa/reanudar con OK); atras vuelve a la lista.
///
/// La radio usa este mismo reproductor: en lugar del video sale el logotipo de la emisora, la
/// pantalla se puede apagar y sigue sonando al salir de la aplicacion (inicio, otra app o pantalla
/// apagada) hasta que se vuelve y se pulsa atras. Sin servicio en primer plano ni notificacion: el
/// reproductor vive mientras viva la actividad.
/// </remarks>
[Activity(
    Label = "TDT Online",
    Theme = "@style/AppTheme.Player",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
    ScreenOrientation = ScreenOrientation.SensorLandscape)]
public sealed class PlayerActivity : AppCompatActivity, IPlayerView
{
    private IExoPlayer? _player;
    private AndroidX.Media3.DataSource.DefaultHttpDataSource.Factory? _http;
    private PlayerView _view = null!;
    private TextView _error = null!;
    private TextView _channelTitle = null!;
    private TextView _epgInfo = null!;
    private TextView _epgDesc = null!;
    private ImageView _btnFavorite = null!;

    private PlayerPresenter _presenter = null!;

    /// <summary>El intent que abre este reproductor con un canal o una emisora: lo usan la lista y la parrilla.</summary>
    /// <param name="playlist">La lista desde la que se abre: CANAL+ y CANAL- se mueven por ella.</param>
    public static Intent IntentFor(Context context, Channel channel, MediaKind kind, IReadOnlyList<Channel> playlist)
    {
        PlayerPlaylist.Set(kind, playlist);
        var request = PlayerRequest.For(channel, kind);
        var intent = new Intent(context, typeof(PlayerActivity)).PutExtra(PlayerRequest.ExtraUrls, request.Urls)!;
        foreach (var (key, value) in request.Texts())
            intent.PutExtra(key, value);
        return intent;
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_player);

        _view = FindViewById<PlayerView>(Resource.Id.player)!;
        var overlay = FindViewById<View>(Resource.Id.channelOverlay)!;
        _error = FindViewById<TextView>(Resource.Id.error)!;
        _channelTitle = FindViewById<TextView>(Resource.Id.channelName)!;
        _epgInfo = FindViewById<TextView>(Resource.Id.epgInfo)!;
        _epgDesc = FindViewById<TextView>(Resource.Id.epgDesc)!;
        _btnFavorite = FindViewById<ImageView>(Resource.Id.btn_player_favorite)!;

        var request = PlayerRequest.Read(key => Intent?.GetStringExtra(key), key => Intent?.GetStringArrayExtra(key));
        _presenter = PlayerPresenter.For(this, new SharedPreferencesStore(this, UserPreferences.PrefsName), CacheDir!.AbsolutePath, request);

        _btnFavorite.Click += (_, _) => _presenter.ToggleFavorite();

        if (_presenter.PlaysInBackground)
        {
            // Solo se oye: la pantalla se puede apagar, el movil se puede girar y los controles y el
            // nombre de la emisora se quedan a la vista (no hay video que tapar).
            FindViewById<View>(Resource.Id.player_root)!.KeepScreenOn = false;
            RequestedOrientation = ScreenOrientation.Unspecified;
            _view.ControllerShowTimeoutMs = 0;
            _view.ControllerHideOnTouch = false;
            overlay.Visibility = ViewStates.Visible;
        }
        else
        {
            // Enlazar visibilidad de overlay con los controles del reproductor
            _view.SetControllerVisibilityListener(new ControllerVisibility(overlay));
        }

        _ = _presenter.CreateAsync();
    }

    public override bool OnKeyDown([Android.Runtime.GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
        _presenter.KeyDown((int)keyCode) || base.OnKeyDown(keyCode, e);

    /// <summary>
    /// CANAL+ y CANAL- (y avance/retroceso de pagina) se atienden antes de que lleguen al PlayerView,
    /// que con los controles a la vista se queda las teclas del mando.
    /// </summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is not null && PlayerPresenter.IsChannelKey((int)e.KeyCode))
        {
            if (e.Action == KeyEventActions.Down)
                _presenter.KeyDown((int)e.KeyCode);
            return true;
        }

        return base.DispatchKeyEvent(e);
    }

    protected override void OnStart()
    {
        base.OnStart();
        // La radio que sigue sonando desde antes de salir no se vuelve a empezar.
        if (_player is not null)
            return;

        _player = BuildPlayer();
        _player.AddListener(new Listener(this));
        _view.Player = _player;

        _ = _presenter.StartAsync();
    }

    /// <summary>
    /// ExoPlayer con las redirecciones de https a http permitidas: muchas emisoras de radio (y algun
    /// canal) dan una direccion que redirige a su servidor de emision por http, y por defecto ExoPlayer
    /// no las sigue. En la radio, ademas, se queda con el foco de audio (se calla si suena otra app) y
    /// mantiene la wifi despierta con la pantalla apagada.
    /// </summary>
    private IExoPlayer BuildPlayer()
    {
        _http = new AndroidX.Media3.DataSource.DefaultHttpDataSource.Factory().SetAllowCrossProtocolRedirects(true)!;
        var sources = new AndroidX.Media3.ExoPlayer.Source.DefaultMediaSourceFactory(
            new AndroidX.Media3.DataSource.DefaultDataSource.Factory(this, _http));
        // Los decodificadores en modo sincrono: con el asincrono (el de Android 12 en adelante) algunos
        // moviles (Redmi A1 y Redmi 12) dejaban una excepcion de MediaCodec sin atender en un hilo del
        // sistema y la aplicacion se cerraba sin pasar por el gestor de errores (Play, 2026.12.01.0).
        var renderers = new DefaultRenderersFactory(this).ForceDisableMediaCodecAsynchronousQueueing()!;
        var player = new ExoPlayerBuilder(this, renderers).SetMediaSourceFactory(sources)!.Build()!;

        if (_presenter.PlaysInBackground)
        {
            var audio = new AudioAttributes.Builder()
                .SetUsage(C.UsageMedia)!
                .SetContentType(C.AudioContentTypeMusic)!
                .Build()!;
            player.SetAudioAttributes(audio, true);
            player.SetWakeMode(C.WakeModeNetwork);
        }

        return player;
    }

    protected override void OnStop()
    {
        // La radio sigue sonando con la aplicacion en segundo plano; se para al cerrar el reproductor.
        if (!_presenter.PlaysInBackground)
            ReleasePlayer();
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        ReleasePlayer();
        base.OnDestroy();
    }

    private void ReleasePlayer()
    {
        if (_player is null)
            return;

        _presenter.Stop();
        _view.Player = null;
        _player.Release();
        _player = null;
    }

    // =====================================================================
    //  IPlayerView
    // =====================================================================

    public bool HasPlayer => _player is not null;

    public void RunOnUi(Action action) => RunOnUiThread(action);

    public void SetTitle(string name) => _channelTitle.Text = name;

    public void SetFavorite(bool isFavorite) =>
        _btnFavorite.SetImageResource(isFavorite ? Resource.Drawable.ic_star_filled : Resource.Drawable.ic_star_outline);

    public void ShowMessage(string text) => Toast.MakeText(this, text, ToastLength.Short)?.Show();

    public void ShowProgram(string info, string? description)
    {
        _epgInfo.Text = info;
        _epgInfo.Visibility = ViewStates.Visible;
        if (description is null)
            return;

        _epgDesc.Text = description;
        _epgDesc.Visibility = ViewStates.Visible;
    }

    public void ClearProgram()
    {
        _epgInfo.Visibility = ViewStates.Gone;
        _epgDesc.Visibility = ViewStates.Gone;
    }

    /// <summary>El nombre del canal un momento: el rotulo va con los controles, que se ocultan solos.</summary>
    public void ShowChannelBanner() => _view.ShowController();

    public void ShowError(string? text)
    {
        _error.Visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (text is not null)
            _error.Text = text;
    }

    public void ShowArtwork(string? logoUrl) => _ = ShowArtworkAsync(logoUrl);

    private async Task ShowArtworkAsync(string? logoUrl)
    {
        var bitmap = await new LogoLoader(CacheDir!.AbsolutePath).GetAsync(logoUrl);
        if (bitmap is null)
            return;

        RunOnUiThread(() =>
        {
            _view.ArtworkDisplayMode = PlayerView.ArtworkDisplayModeFit;
            _view.DefaultArtwork = new Android.Graphics.Drawables.BitmapDrawable(Resources, bitmap);
        });
    }

    public void PlayUrl(string url)
    {
        // Cada canal con su nombre (cdnmedia.tv solo abre a teles inteligentes): la fabrica lo lee al
        // crear cada conexion, asi que basta con cambiarlo antes de preparar, tambien con CANAL+/-.
        _http!.SetUserAgent(StreamUserAgent.For(url));
        _player!.SetMediaItem(MediaItem.FromUri(url));
        _player.PlayWhenReady = true;
        _player.Prepare();
    }

    private sealed class Listener(PlayerActivity owner) : Java.Lang.Object, IPlayerListener
    {
        public void OnPlayerError(PlaybackException? error) => owner.RunOnUiThread(() => _ = owner._presenter.PlaybackFailedAsync());
    }

    private sealed class ControllerVisibility(View overlay) : Java.Lang.Object, PlayerView.IControllerVisibilityListener
    {
        public void OnVisibilityChanged(int visibility) => overlay.Visibility = (ViewStates)visibility;
    }
}
