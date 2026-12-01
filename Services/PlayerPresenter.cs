using TdtOnline.Localization;
using TdtOnline.Models;

namespace TdtOnline.Services;

/// <summary>Lo que el reproductor tiene que pintar o hacer en Android; lo implementa <c>PlayerActivity</c>.</summary>
public interface IPlayerView
{
    /// <summary>Hay reproductor (entre OnStart y OnStop).</summary>
    bool HasPlayer { get; }

    void RunOnUi(Action action);

    void SetTitle(string name);

    void SetFavorite(bool isFavorite);

    void ShowMessage(string text);

    /// <summary>El programa en emision y su descripcion (null = sin descripcion).</summary>
    void ShowProgram(string info, string? description);

    /// <summary>El aviso sobre el video; null = oculto.</summary>
    void ShowError(string? text);

    void PlayUrl(string url);

    /// <summary>La radio: el logotipo de la emisora en vez del video.</summary>
    void ShowArtwork(string? logoUrl);
}

/// <summary>
/// El reproductor sin ExoPlayer, para probarlo (General 8.6): el canal, el favorito, la guia y que
/// direccion probar cuando una falla (con <see cref="StreamFailover"/>).
/// </summary>
/// <remarks>
/// Un canal trae varias direcciones (la principal y alguna alternativa): si la que suena falla, se
/// pasa a la siguiente sin que el usuario tenga que hacer nada. Solo cuando se acaban se enseña el
/// aviso. Las cadenas que dan la direccion al ir a verlas (DMAX) se le piden a su servicio.
/// </remarks>
public sealed class PlayerPresenter
{
    private readonly IPlayerView _view;
    private readonly UserPreferences _prefs;
    private readonly EpgService _epg;
    private readonly Func<string, CancellationToken, Task<string[]>> _resolve;
    private readonly Func<DateTime> _utcNow;

    private readonly string? _epgId;
    private readonly string? _resolver;
    private readonly MediaKind _kind;
    private readonly string? _logoUrl;
    // Que direccion probar y que hacer al fallar (incluidas las cadenas que la dan al ir a verlas, DMAX).
    private readonly StreamFailover _streams;
    private CancellationTokenSource? _resolving;

    /// <param name="kind">En la radio se enseña el logotipo y sigue sonando con la app en segundo plano.</param>
    public PlayerPresenter(IPlayerView view, UserPreferences prefs, EpgService epg,
        string? name, string[]? urls, string? epgId, string? resolver,
        Func<string, CancellationToken, Task<string[]>>? resolve = null, Func<DateTime>? utcNow = null,
        MediaKind kind = MediaKind.Tv, string? logoUrl = null)
    {
        _kind = kind;
        _logoUrl = logoUrl;
        _view = view;
        _prefs = prefs;
        _epg = epg;
        _resolve = resolve ?? ((spec, token) => SonicLive.ResolveAsync(spec, token));
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        ChannelName = name ?? string.Empty;
        _epgId = epgId;
        _resolver = resolver;
        _streams = new StreamFailover(urls ?? [], resolver);
    }

    /// <summary>El reproductor de lo que llega en el intent.</summary>
    public static PlayerPresenter For(IPlayerView view, IPreferenceStore store, string cacheDirectory, PlayerRequest request) =>
        new(view, UserPreferences.For(store, request.Kind), EpgService.Shared(cacheDirectory, request.Kind),
            request.Name, request.Urls, request.EpgId, request.Resolver, kind: request.Kind, logoUrl: request.LogoUrl);

    public string ChannelName { get; }

    /// <summary>La radio sigue sonando al salir de la aplicacion (inicio, pantalla apagada); la tele no.</summary>
    public bool PlaysInBackground => _kind == MediaKind.Radio;

    /// <summary>Al crear la pantalla: titulo, favorito, guia y apuntarlo como ultimo canal visto.</summary>
    public Task CreateAsync()
    {
        _view.SetTitle(ChannelName);
        _view.SetFavorite(_prefs.IsFavorite(ChannelName));
        if (_kind == MediaKind.Radio)
        {
            _view.ShowArtwork(_logoUrl);
            // Que siga sonando al salir se explica una vez: si no, parece que la app no se cierra.
            if (!_prefs.RadioTipShown)
            {
                _prefs.RadioTipShown = true;
                _view.ShowMessage(Loc.Get("RadioBackground"));
            }
        }

        var epg = LoadEpgAsync();

        if (!string.IsNullOrWhiteSpace(ChannelName))
            _prefs.LastChannel = ChannelName;
        return epg;
    }

    public void ToggleFavorite()
    {
        var added = _prefs.ToggleFavorite(ChannelName);
        _view.SetFavorite(_prefs.IsFavorite(ChannelName));
        _view.ShowMessage(HomeLogic.FavoriteToggledText(ChannelName, added));
    }

    private async Task LoadEpgAsync()
    {
        if (string.IsNullOrWhiteSpace(_epgId))
            return;

        await _epg.LoadAsync().ConfigureAwait(false);

        _view.RunOnUi(() =>
        {
            if (_epg.GetCurrentProgram(_epgId) is { } current)
            {
                _view.ShowProgram($"{current.TimeRange} · {current.Title}",
                    string.IsNullOrWhiteSpace(current.Description) ? null : current.Description);
            }
        });
    }

    /// <summary>Teclas amarillas / de favoritos en mandos de TV; true = atendida.</summary>
    public bool KeyDown(int keyCode)
    {
        if (keyCode is KeyCodes.ProgYellow or KeyCodes.ButtonY)
        {
            ToggleFavorite();
            return true;
        }

        return false;
    }

    /// <summary>Ya hay reproductor (OnStart): a la primera direccion o a pedirla.</summary>
    public Task StartAsync() => Do(_streams.Start());

    /// <summary>Se va el reproductor (OnStop): lo que se estuviera pidiendo ya no hace falta.</summary>
    public void Stop()
    {
        _resolving?.Cancel();
        _resolving = null;
    }

    /// <summary>Falla la emision: a la siguiente direccion, si queda alguna.</summary>
    public Task PlaybackFailedAsync()
    {
        var (step, trying) = _streams.Failed(_utcNow());
        if (trying && step != StreamStep.Resolve)
            _view.ShowError(Loc.Get("Trying"));

        return Do(step);
    }

    private Task Do(StreamStep step)
    {
        if (step == StreamStep.Resolve)
            return ResolveAndPlayAsync();

        PlayCurrent();
        return Task.CompletedTask;
    }

    /// <summary>Pide la direccion de hoy al servicio de la cadena y, con ella, reproduce.</summary>
    private async Task ResolveAndPlayAsync()
    {
        _resolving?.Cancel();
        var cts = _resolving = new CancellationTokenSource();

        _view.ShowError(Loc.Get("Trying"));

        var urls = await _resolve(_resolver!, cts.Token);
        if (cts.IsCancellationRequested || !_view.HasPlayer)
            return;

        await Do(_streams.Resolved(urls, _utcNow()));
    }

    private void PlayCurrent()
    {
        if (!_view.HasPlayer || _streams.CurrentUrl is not { } url)
        {
            _view.ShowError(Loc.Get(Loc.For("PlayFailed", _kind)));
            return;
        }

        _view.ShowError(null);
        _view.PlayUrl(url);
    }
}
