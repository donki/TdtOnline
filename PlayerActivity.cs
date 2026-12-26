using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.Session;
using AndroidX.Media3.UI;
using TdtOnline.Localization;
using TdtOnline.Models;
using TdtOnline.Platform;
using TdtOnline.Services;

namespace TdtOnline;

/// <summary>
/// Reproduce un canal en directo a pantalla completa con ExoPlayer (Media3).
/// </summary>
/// <remarks>
/// Que direccion probar, el favorito, la guia, las cifras del mando y el temporizador los lleva
/// <see cref="PlayerPresenter"/> (probado sin dispositivo); aqui solo estan ExoPlayer y las vistas.
/// En la tele el mando maneja el PlayerView (pausa/reanudar con OK); atras vuelve a la lista.
///
/// La tele tiene su ExoPlayer aqui, con una sesion de medios propia (los auriculares y los botones de
/// la imagen en ventana). Al salir al inicio con un canal puesto, se queda en una ventana pequeña
/// (imagen en ventana) donde el sistema la admite.
///
/// La radio no vive aqui: suena en <see cref="RadioEngine"/>, con su servicio
/// (<see cref="PlaybackService"/>), y esta pantalla solo se engancha a ella para verla. Asi sigue
/// sonando con la pantalla apagada o en otra app, con sus controles en la notificacion, la pantalla
/// de bloqueo, los auriculares y Android Auto. Atras (o el temporizador) la para.
/// </remarks>
[Activity(
    Label = "TDT Online",
    Theme = "@style/AppTheme.Player",
    LaunchMode = LaunchMode.SingleTop,
    SupportsPictureInPicture = true,
    ResizeableActivity = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize,
    ScreenOrientation = ScreenOrientation.SensorLandscape)]
public sealed class PlayerActivity : AppCompatActivity, IPlayerView
{
    /// <summary>Extra de la notificacion de la radio: engancharse a la que suena, sin pedir otra.</summary>
    public const string ExtraAttach = "attach_radio";

    // La tele: su reproductor y su sesion.
    private IExoPlayer? _exo;
    private ChannelPlayer? _player;
    private DefaultHttpDataSource.Factory? _http;
    private MediaSession? _session;
    private PlayerPresenter? _tvPresenter;

    // La radio: la del proceso.
    private RadioEngine? _radio;

    private PlayerView _view = null!;
    private View _overlay = null!;
    private TextView _error = null!;
    private TextView _channelTitle = null!;
    private TextView _epgInfo = null!;
    private TextView _epgDesc = null!;
    private TextView _numberEntry = null!;
    private TextView _sleepStatus = null!;
    private ImageView _btnFavorite = null!;
    private ImageView _btnPip = null!;

    private readonly Handler _handler = new(Looper.MainLooper!);
    private Java.Lang.Runnable _numberTimeout = null!;
    private Java.Lang.Runnable _sleepCheck = null!;
    private Java.Lang.Runnable _hideBanner = null!;

    /// <summary>Lo que se ve el rotulo del canal al cambiar, sin los controles.</summary>
    private const int BannerMs = 4000;

    /// <summary>El rotulo esta puesto por un cambio de canal: que los controles acaben de irse no lo quita.</summary>
    private bool _bannerShown;

    /// <summary>Se ha pasado a la ventanita y no se ha vuelto a pantalla completa.</summary>
    private bool _wentToPip;

    private bool IsRadio => _radio is not null;

    /// <summary>El de la tele o el de la emisora que suena (null si la radio se ha parado).</summary>
    private PlayerPresenter? Presenter => _radio is not null ? _radio.Presenter : _tvPresenter;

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
        _overlay = FindViewById<View>(Resource.Id.channelOverlay)!;
        _error = FindViewById<TextView>(Resource.Id.error)!;
        _channelTitle = FindViewById<TextView>(Resource.Id.channelName)!;
        _epgInfo = FindViewById<TextView>(Resource.Id.epgInfo)!;
        _epgDesc = FindViewById<TextView>(Resource.Id.epgDesc)!;
        _numberEntry = FindViewById<TextView>(Resource.Id.numberEntry)!;
        _sleepStatus = FindViewById<TextView>(Resource.Id.sleepStatus)!;
        _btnFavorite = FindViewById<ImageView>(Resource.Id.btn_player_favorite)!;
        _btnPip = FindViewById<ImageView>(Resource.Id.btn_pip)!;
        _numberTimeout = new Java.Lang.Runnable(() => Presenter?.NumberTimeout());
        _sleepCheck = new Java.Lang.Runnable(() => Presenter?.CheckSleep());
        _hideBanner = new Java.Lang.Runnable(() =>
        {
            _bannerShown = false;
            if (!IsRadio && !_view.IsControllerFullyVisible)
                _overlay.Visibility = ViewStates.Gone;
        });

        _btnFavorite.Click += (_, _) => Presenter?.ToggleFavorite();
        FindViewById<View>(Resource.Id.btn_sleep)!.Click += (_, _) => ShowSleepChoices();
        _btnPip.Click += (_, _) => EnterPip();
        // Audio en otro idioma y subtitulos, cuando el canal los trae (el engranaje y el boton CC del control).
        _view.SetShowSubtitleButton(true);

        var attach = Intent?.GetBooleanExtra(ExtraAttach, false) == true;
        var request = PlayerRequest.Read(key => Intent?.GetStringExtra(key), key => Intent?.GetStringArrayExtra(key));
        if (attach || request.Kind == MediaKind.Radio)
        {
            _radio = RadioEngine.Get(this);
            _radio.Attach(this);
            if (!attach)
                _radio.Play(request, PlayerPlaylist.Get(MediaKind.Radio));
            else if (!_radio.IsActive)
            {
                // La notificacion de una radio que ya se paro: nada que ver.
                Finish();
                return;
            }

            // Solo se oye: la pantalla se puede apagar, el movil se puede girar y los controles y el
            // nombre de la emisora se quedan a la vista (no hay video que tapar), con siguiente y anterior.
            FindViewById<View>(Resource.Id.player_root)!.KeepScreenOn = false;
            RequestedOrientation = ScreenOrientation.Unspecified;
            _view.ControllerShowTimeoutMs = 0;
            _view.ControllerHideOnTouch = false;
            _view.SetShowNextButton(true);
            _view.SetShowPreviousButton(true);
            _view.Player = _radio.Player;
            _overlay.Visibility = ViewStates.Visible;
            return;
        }

        _tvPresenter = PlayerPresenter.For(this, new SharedPreferencesStore(this, UserPreferences.PrefsName), CacheDir!.AbsolutePath, request);
        // Enlazar visibilidad de overlay con los controles del reproductor
        _view.SetControllerVisibilityListener(new ControllerVisibility(this));
        _btnPip.Visibility = PipSupported ? ViewStates.Visible : ViewStates.Gone;
        UpdatePipParams();
        _ = _tvPresenter.CreateAsync();
    }

    public override bool OnKeyDown([Android.Runtime.GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
        Presenter?.KeyDown((int)keyCode) == true || base.OnKeyDown(keyCode, e);

    /// <summary>
    /// CANAL+ y CANAL- (y avance/retroceso de pagina) se atienden antes de que lleguen al PlayerView,
    /// que con los controles a la vista se queda las teclas del mando. Sin controles, arriba y abajo
    /// tambien cambian de canal (el PlayerView las usaba para enseñarlos: siguen saliendo con OK y los lados).
    /// </summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is not null && (PlayerPresenter.IsChannelKey((int)e.KeyCode)
            || PlayerPresenter.IsZapKey((int)e.KeyCode, IsRadio ? MediaKind.Radio : MediaKind.Tv, _view.IsControllerFullyVisible)))
        {
            // Con la tecla apretada solo cuenta la primera: si no, se saltarian canales sin querer.
            if (e.Action == KeyEventActions.Down && e.RepeatCount == 0)
                Presenter?.KeyDown((int)e.KeyCode);
            return true;
        }

        return base.DispatchKeyEvent(e);
    }

    protected override void OnStart()
    {
        base.OnStart();
        if (IsRadio || _exo is not null || _tvPresenter is null)
            return;

        _exo = PlayerFactory.Build(this, MediaKind.Tv, out _http);
        PlayerErrors.Listen(_exo, () => { if (_tvPresenter is { } p) _ = p.PlaybackFailedAsync(); });
        _player = new ChannelPlayer(_exo, step => { if (_tvPresenter is { } p) _ = p.ChangeChannelAsync(step); });
        _view.Player = _player;
        // La sesion de la tele: auriculares, mandos Bluetooth y los botones de la imagen en ventana.
        _session = new MediaSession.Builder(this, _player).SetId("tv")!.Build();

        _ = _tvPresenter.StartAsync();
    }

    protected override void OnStop()
    {
        if (!IsRadio)
        {
            ReleasePlayer();
            // Se ha cerrado la ventanita (imagen en ventana): fuera tambien el reproductor. Al cerrarla,
            // Android avisa de que se sale del modo y luego para la pantalla, sin volver a ella.
            if (_wentToPip)
                Finish();
        }

        base.OnStop();
    }

    protected override void OnDestroy()
    {
        _handler.RemoveCallbacks(_numberTimeout);
        _handler.RemoveCallbacks(_sleepCheck);
        _handler.RemoveCallbacks(_hideBanner);
        if (_radio is not null)
        {
            _view.Player = null;
            _radio.Detach(this);
            // Atras: se para. Si es Android quien cierra la pantalla, la radio sigue.
            if (IsFinishing)
                _radio.Stop();
        }
        else
        {
            ReleasePlayer();
        }

        base.OnDestroy();
    }

    private void ReleasePlayer()
    {
        if (_exo is null)
            return;

        _tvPresenter?.Stop();
        _view.Player = null;
        _session?.Release();
        _session = null;
        _exo.Release();
        _exo = null;
        _player = null;
    }

    // =====================================================================
    //  Imagen en ventana (solo la tele)
    // =====================================================================

    /// <summary>El sistema admite la imagen en ventana (Android 8 en adelante y no todos los dispositivos).</summary>
    private bool PipSupported =>
        Build.VERSION.SdkInt >= BuildVersionCodes.O && PackageManager?.HasSystemFeature(PackageManager.FeaturePictureInPicture) == true;

    private Android.App.PictureInPictureParams PipParams()
    {
        var builder = new Android.App.PictureInPictureParams.Builder().SetAspectRatio(new Android.Util.Rational(16, 9))!;
        // Desde Android 12 entra solo al salir al inicio, con una animacion mas suave.
        if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
            builder.SetAutoEnterEnabled(PlayerLogic.AutoPip(MediaKind.Tv, PipSupported, playing: true));
        return builder.Build()!;
    }

    private void UpdatePipParams()
    {
        if (PipSupported)
            SetPictureInPictureParams(PipParams());
    }

    /// <summary>Se sale al inicio u a otra app con un canal puesto: a la ventanita (antes de Android 12).</summary>
    protected override void OnUserLeaveHint()
    {
        base.OnUserLeaveHint();
        if (Build.VERSION.SdkInt < BuildVersionCodes.S && PlayerLogic.AutoPip(IsRadio ? MediaKind.Radio : MediaKind.Tv, PipSupported, _exo is not null))
            EnterPip();
    }

    private void EnterPip()
    {
        if (!PipSupported || IsRadio)
            return;

        try
        {
            EnterPictureInPictureMode(PipParams());
        }
        catch (Java.Lang.IllegalStateException)
        {
            // Algunos dispositivos dicen admitirla y luego no la dejan: se queda a pantalla completa.
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        // De la ventanita a pantalla completa (o sin ventanita): vuelve a ser un reproductor normal.
        if (Build.VERSION.SdkInt < BuildVersionCodes.N || !IsInPictureInPictureMode)
            _wentToPip = false;
    }

    public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, Android.Content.Res.Configuration? newConfig)
    {
        base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);
        if (isInPictureInPictureMode)
            _wentToPip = true;
        // En la ventanita solo el video: sin controles ni rotulo.
        _view.UseController = !isInPictureInPictureMode;
        if (isInPictureInPictureMode)
            _overlay.Visibility = ViewStates.Gone;
    }

    // =====================================================================
    //  Temporizador
    // =====================================================================

    private void ShowSleepChoices()
    {
        if (Presenter is not { } presenter)
            return;

        var choices = SleepTimer.Choices;
        var labels = choices.Select(SleepTimer.ChoiceText).ToArray();
        var selected = Math.Max(0, choices.ToList().IndexOf(presenter.Sleep.SelectedChoice()));
        AndroidX.AppCompat.App.AlertDialog? dialog = null;
        dialog = new AndroidX.AppCompat.App.AlertDialog.Builder(this)
            .SetTitle(Loc.Get("SleepTitle"))!
            .SetSingleChoiceItems(labels, selected, (_, e) =>
            {
                dialog?.Dismiss();
                Presenter?.SetSleep(choices[e.Which]);
            })!
            .Create();
        dialog!.Show();
    }

    // =====================================================================
    //  IPlayerView
    // =====================================================================

    public bool HasPlayer => _exo is not null;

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

    /// <summary>
    /// El nombre del canal un momento, sin sacar los controles: si salieran, la siguiente pulsacion
    /// de arriba o abajo se moveria por ellos en vez de cambiar de canal.
    /// </summary>
    public void ShowChannelBanner()
    {
        if (IsRadio || _view.IsControllerFullyVisible)
        {
            _view.ShowController();
            return;
        }

        if (Build.VERSION.SdkInt >= BuildVersionCodes.N && IsInPictureInPictureMode)
            return;

        _bannerShown = true;
        _overlay.Visibility = ViewStates.Visible;
        _handler.RemoveCallbacks(_hideBanner);
        _handler.PostDelayed(_hideBanner, BannerMs);
    }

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
        _exo!.SetMediaItem(PlayerFactory.Item(url, _tvPresenter?.ChannelName ?? string.Empty, null, null));
        _exo.PlayWhenReady = true;
        _exo.Prepare();
    }

    public void ShowNumberEntry(string? typed)
    {
        _numberEntry.Visibility = typed is null ? ViewStates.Gone : ViewStates.Visible;
        if (typed is not null)
            _numberEntry.Text = typed;
    }

    public void ScheduleNumberTimeout(TimeSpan after)
    {
        _handler.RemoveCallbacks(_numberTimeout);
        _handler.PostDelayed(_numberTimeout, (long)after.TotalMilliseconds);
    }

    public void ScheduleSleep(TimeSpan? after)
    {
        _handler.RemoveCallbacks(_sleepCheck);
        if (after is { } delay)
            _handler.PostDelayed(_sleepCheck, Math.Max(0, (long)delay.TotalMilliseconds));
    }

    public void ShowSleepStatus(string? text)
    {
        _sleepStatus.Visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (text is not null)
            _sleepStatus.Text = text;
    }

    /// <summary>Se acabo el temporizador: la radio ya esta parada; la tele se cierra y la app se aparta, como una tele al apagarse.</summary>
    public void SleepFinished()
    {
        if (!IsRadio)
            MoveTaskToBack(true);
        Finish();
    }

    private sealed class ControllerVisibility(PlayerActivity owner) : Java.Lang.Object, PlayerView.IControllerVisibilityListener
    {
        public void OnVisibilityChanged(int visibility)
        {
            // En la ventanita el rotulo no sale nunca.
            var inPip = Build.VERSION.SdkInt >= BuildVersionCodes.N && owner.IsInPictureInPictureMode;
            // El aviso de que se han ido llega al acabar su animacion: si entretanto se ha cambiado de
            // canal, el rotulo se queda sus segundos.
            var state = (ViewStates)visibility;
            if (!inPip && owner._bannerShown && state != ViewStates.Visible)
                return;
            owner._overlay.Visibility = inPip ? ViewStates.Gone : state;
        }
    }
}
