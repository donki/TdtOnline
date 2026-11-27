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
/// </remarks>
[Activity(
    Label = "TDT Online",
    Theme = "@style/AppTheme.Player",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
    ScreenOrientation = ScreenOrientation.SensorLandscape)]
public sealed class PlayerActivity : AppCompatActivity, IPlayerView
{
    public const string ExtraName = "name";
    public const string ExtraUrls = "urls";
    public const string ExtraEpgId = "epg_id";
    public const string ExtraResolver = "resolver";

    private IExoPlayer? _player;
    private PlayerView _view = null!;
    private TextView _error = null!;
    private TextView _channelTitle = null!;
    private TextView _epgInfo = null!;
    private TextView _epgDesc = null!;
    private ImageView _btnFavorite = null!;

    private PlayerPresenter _presenter = null!;

    /// <summary>El intent que abre este reproductor con un canal: lo usan la lista y la parrilla.</summary>
    public static Intent IntentFor(Context context, Channel channel)
    {
        var intent = new Intent(context, typeof(PlayerActivity));
        intent.PutExtra(ExtraName, channel.Name);
        intent.PutExtra(ExtraUrls, channel.StreamUrls.ToArray());
        if (!string.IsNullOrWhiteSpace(channel.EpgId))
            intent.PutExtra(ExtraEpgId, channel.EpgId);
        if (channel.Resolver is not null)
            intent.PutExtra(ExtraResolver, channel.Resolver);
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

        _presenter = new PlayerPresenter(this, new UserPreferences(this), EpgService.Shared(CacheDir!.AbsolutePath),
            Intent?.GetStringExtra(ExtraName), Intent?.GetStringArrayExtra(ExtraUrls),
            Intent?.GetStringExtra(ExtraEpgId), Intent?.GetStringExtra(ExtraResolver));

        _btnFavorite.Click += (_, _) => _presenter.ToggleFavorite();

        // Enlazar visibilidad de overlay con los controles del reproductor
        _view.SetControllerVisibilityListener(new ControllerVisibility(overlay));

        _ = _presenter.CreateAsync();
    }

    public override bool OnKeyDown([Android.Runtime.GeneratedEnum] Keycode keyCode, KeyEvent? e) =>
        _presenter.KeyDown((int)keyCode) || base.OnKeyDown(keyCode, e);

    protected override void OnStart()
    {
        base.OnStart();
        _player = new ExoPlayerBuilder(this).Build()!;
        _player.AddListener(new Listener(this));
        _view.Player = _player;

        _ = _presenter.StartAsync();
    }

    protected override void OnStop()
    {
        _presenter.Stop();
        _view.Player = null;
        _player?.Release();
        _player = null;
        base.OnStop();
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

    public void ShowError(string? text)
    {
        _error.Visibility = text is null ? ViewStates.Gone : ViewStates.Visible;
        if (text is not null)
            _error.Text = text;
    }

    public void PlayUrl(string url)
    {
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
