using Android.Content;
using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// La radio, fuera de la pantalla: un solo ExoPlayer para todo el proceso, con el mismo
/// <see cref="PlayerPresenter"/> que la tele (cambio de direccion, guia, favoritos, CANAL+ y
/// CANAL-, cifras y temporizador). La pantalla del reproductor se engancha para verla; la sesion de
/// medios (<see cref="PlaybackService"/>) la saca a la notificacion, la pantalla de bloqueo, los
/// auriculares y Android Auto. Asi sigue sonando con la pantalla apagada, girada o en otra app.
/// </summary>
/// <remarks>
/// Todo en el hilo de la interfaz (como ExoPlayer). Lo que el presentador pide pintar se guarda
/// para la pantalla que se enganche despues (al volver desde la notificacion) y se le pasa a la que
/// este enganchada.
/// </remarks>
public sealed class RadioEngine : IPlayerView
{
    private static RadioEngine? _instance;

    private readonly Context _context;
    private readonly IExoPlayer _exo;
    private readonly DefaultHttpDataSource.Factory _http;
    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly SleepTimer _sleep = new();
    private readonly Java.Lang.Runnable _numberTimeout;
    private readonly Java.Lang.Runnable _sleepCheck;

    private IPlayerView? _ui;
    private string _title = string.Empty;
    private bool _favorite;
    private (string Info, string? Description)? _program;
    private string? _error;
    private string? _logo;
    private string? _sleepText;
    private string? _url;

    private Task<IReadOnlyList<Category>>? _catalog;
    private DateTime _catalogAtUtc;
    private readonly Dictionary<string, IReadOnlyList<Channel>> _browsed = new(StringComparer.OrdinalIgnoreCase);

    private RadioEngine(Context context)
    {
        _context = context.ApplicationContext ?? context;
        _exo = PlayerFactory.Build(_context, MediaKind.Radio, out _http);
        PlayerErrors.Listen(_exo, () => { if (Presenter is { } p) _ = p.PlaybackFailedAsync(); });
        Player = new ChannelPlayer(_exo, step => { if (Presenter is { } p) _ = p.ChangeChannelAsync(step); }, PlayStation);
        _numberTimeout = new Java.Lang.Runnable(() => Presenter?.NumberTimeout());
        _sleepCheck = new Java.Lang.Runnable(() => Presenter?.CheckSleep());
    }

    /// <summary>La radio del proceso (se crea la primera vez; hilo de la interfaz).</summary>
    public static RadioEngine Get(Context context) => _instance ??= new RadioEngine(context);

    /// <summary>La de ahora, si ya se creo (para las pruebas y el servicio).</summary>
    public static RadioEngine? Current => _instance;

    /// <summary>El reproductor tal como lo ven la pantalla, la sesion y los mandos.</summary>
    public ChannelPlayer Player { get; }

    /// <summary>La emisora que suena (null = parada).</summary>
    public PlayerPresenter? Presenter { get; private set; }

    public bool IsActive => Presenter is not null;

    /// <summary>Se ha parado (atras, el temporizador): el servicio se va.</summary>
    public event Action? Stopped;

    /// <summary>
    /// Pone una emisora. Si ya es la que suena no se vuelve a empezar (se vuelve a ella desde la
    /// notificacion o desde la lista).
    /// </summary>
    /// <param name="playlist">Por la que se mueven siguiente y anterior; null = la de la pantalla o todas.</param>
    public void Play(PlayerRequest request, IReadOnlyList<Channel>? playlist)
    {
        if (Presenter is { } current && string.Equals(current.ChannelName, request.Name, StringComparison.OrdinalIgnoreCase)
            && _exo.PlaybackState != ForwardingPlayer.InterfaceConsts.StateIdle)
        {
            return;
        }

        Presenter?.Stop();
        var presenter = PlayerPresenter.For(this, Store(), CacheDir, request, playlist, _sleep);
        Presenter = presenter;
        _ = presenter.CreateAsync();
        _ = presenter.StartAsync();
        StartService();
    }

    /// <summary>Una pantalla que quiere verla: se le pinta lo que hay.</summary>
    public void Attach(IPlayerView ui)
    {
        _ui = ui;
        if (Presenter is null)
            return;

        ui.SetTitle(_title);
        ui.SetFavorite(_favorite);
        if (_program is { } program)
            ui.ShowProgram(program.Info, program.Description);
        else
            ui.ClearProgram();
        ui.ShowError(_error);
        ui.ShowArtwork(_logo);
        ui.ShowSleepStatus(_sleepText);
    }

    public void Detach(IPlayerView ui)
    {
        if (ReferenceEquals(_ui, ui))
            _ui = null;
    }

    /// <summary>Para la radio del todo: sin emisora, sin temporizador y sin notificacion.</summary>
    public void Stop()
    {
        Presenter?.Stop();
        Presenter = null;
        _sleep.Cancel();
        _handler.RemoveCallbacks(_sleepCheck);
        _handler.RemoveCallbacks(_numberTimeout);
        _exo.Stop();
        _exo.ClearMediaItems();
        _title = string.Empty;
        _favorite = false;
        _program = null;
        _error = null;
        _logo = null;
        _sleepText = null;
        _url = null;
        Stopped?.Invoke();
    }

    private string CacheDir => _context.CacheDir!.AbsolutePath;

    private SharedPreferencesStore Store() => new(_context, UserPreferences.PrefsName);

    private void StartService()
    {
        try
        {
            _context.StartService(new Intent(_context, typeof(PlaybackService)));
        }
        catch (Exception)
        {
            // Desde segundo plano Android puede no dejar: la radio suena igual, sin notificacion.
        }
    }

    // =====================================================================
    //  La biblioteca (Android Auto)
    // =====================================================================

    /// <summary>Las categorias de la radio en el idioma del filtro (se recargan cada diez minutos).</summary>
    public Task<IReadOnlyList<Category>> CatalogAsync()
    {
        if (_catalog is null || _catalog.IsFaulted || DateTime.UtcNow - _catalogAtUtc > TimeSpan.FromMinutes(10))
        {
            _catalogAtUtc = DateTime.UtcNow;
            var prefs = UserPreferences.For(Store(), MediaKind.Radio);
            _catalog = LoadCatalogAsync(prefs);
        }

        return _catalog;
    }

    private async Task<IReadOnlyList<Category>> LoadCatalogAsync(UserPreferences prefs)
    {
        var raw = await ChannelCatalog.For(MediaKind.Radio, CacheDir, prefs).LoadAsync().ConfigureAwait(false);
        return LanguageFilter.Apply(raw, prefs.ChannelLanguage);
    }

    public ISet<string> Favorites() => UserPreferences.For(Store(), MediaKind.Radio).GetFavorites();

    /// <summary>Se ha abierto una carpeta en el coche: sus emisoras son la lista de siguiente y anterior.</summary>
    public void Browsed(IReadOnlyList<Channel> stations)
    {
        foreach (var station in stations)
            _browsed[station.Name] = stations;
    }

    /// <summary>El coche (o un mando) pide una emisora por su nombre.</summary>
    private bool PlayStation(string name)
    {
        _ = PlayStationAsync(name);
        return true;
    }

    public async Task PlayStationAsync(string name)
    {
        var categories = await CatalogAsync();
        if (HomeLogic.FindChannel(categories, name) is not { } channel)
            return;

        var playlist = _browsed.GetValueOrDefault(channel.Name) ?? ChannelLists.AllChannels(categories);
        RunOnUi(() => Play(PlayerRequest.For(channel, MediaKind.Radio), playlist));
    }

    // =====================================================================
    //  IPlayerView: lo que pide el presentador
    // =====================================================================

    public bool HasPlayer => true;

    public void RunOnUi(Action action)
    {
        if (Looper.MyLooper() == Looper.MainLooper)
            action();
        else
            _handler.Post(action);
    }

    public void SetTitle(string name)
    {
        _title = name;
        _ui?.SetTitle(name);
    }

    public void SetFavorite(bool isFavorite)
    {
        _favorite = isFavorite;
        _ui?.SetFavorite(isFavorite);
    }

    /// <summary>Los avisos breves solo con la pantalla delante; en el coche o con el movil en el bolsillo, no.</summary>
    public void ShowMessage(string text) => _ui?.ShowMessage(text);

    public void ShowProgram(string info, string? description)
    {
        _program = (info, description);
        _ui?.ShowProgram(info, description);
        UpdateMetadata();
    }

    public void ClearProgram()
    {
        _program = null;
        _ui?.ClearProgram();
    }

    public void ShowChannelBanner() => _ui?.ShowChannelBanner();

    public void ShowError(string? text)
    {
        _error = text;
        _ui?.ShowError(text);
    }

    public void ShowArtwork(string? logoUrl)
    {
        _logo = logoUrl;
        _ui?.ShowArtwork(logoUrl);
    }

    public void PlayUrl(string url)
    {
        _url = url;
        _http.SetUserAgent(StreamUserAgent.For(url));
        _exo.SetMediaItem(PlayerFactory.Item(url, _title, _program?.Info, _logo));
        _exo.PlayWhenReady = true;
        _exo.Prepare();
    }

    /// <summary>Llega el programa: la notificacion y el coche lo enseñan sin cortar la emision.</summary>
    private void UpdateMetadata()
    {
        if (_url is null || _exo.MediaItemCount == 0)
            return;

        _exo.ReplaceMediaItem(0, PlayerFactory.Item(_url, _title, _program?.Info, _logo));
    }

    public void ShowNumberEntry(string? typed) => _ui?.ShowNumberEntry(typed);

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
        _sleepText = text;
        _ui?.ShowSleepStatus(text);
    }

    public void SleepFinished()
    {
        var ui = _ui;
        Stop();
        ui?.SleepFinished();
    }
}
