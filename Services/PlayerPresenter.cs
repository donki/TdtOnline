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

    /// <summary>Oculta el programa (se ha cambiado a un canal que aun no lo tiene).</summary>
    void ClearProgram();

    /// <summary>Enseña un momento el nombre del canal (al cambiar con CANAL+ / CANAL-).</summary>
    void ShowChannelBanner();

    /// <summary>El aviso sobre el video; null = oculto.</summary>
    void ShowError(string? text);

    void PlayUrl(string url);

    /// <summary>La radio: el logotipo de la emisora en vez del video.</summary>
    void ShowArtwork(string? logoUrl);

    /// <summary>Lo que se va marcando con las cifras del mando («12»); null = oculto.</summary>
    void ShowNumberEntry(string? typed);

    /// <summary>Que llame a <see cref="PlayerPresenter.NumberTimeout"/> pasado ese tiempo (sustituye al anterior).</summary>
    void ScheduleNumberTimeout(TimeSpan after);

    /// <summary>Que llame a <see cref="PlayerPresenter.CheckSleep"/> pasado ese tiempo; null = quitar lo programado.</summary>
    void ScheduleSleep(TimeSpan? after);

    /// <summary>«Se apaga en 28 min» junto al nombre del canal; null = oculto.</summary>
    void ShowSleepStatus(string? text);

    /// <summary>Se acabo el temporizador: parar y cerrar el reproductor.</summary>
    void SleepFinished();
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

    private string? _epgId;
    private string? _resolver;
    private readonly MediaKind _kind;
    private string? _logoUrl;
    // Que direccion probar y que hacer al fallar (incluidas las cadenas que la dan al ir a verlas, DMAX).
    private StreamFailover _streams;
    private CancellationTokenSource? _resolving;

    // CANAL+ / CANAL-: la lista desde la que se abrio y, si no hay, como cargar la completa.
    private readonly IReadOnlyList<Channel>? _playlist;
    private readonly Func<Task<IReadOnlyList<Channel>>>? _loadAll;
    private Task<IReadOnlyList<Channel>>? _all;

    private readonly DigitEntry _digits = new();

    /// <param name="kind">En la radio se enseña el logotipo y sigue sonando con la app en segundo plano.</param>
    /// <param name="playlist">La lista desde la que se abrio (CANAL+ / CANAL- se mueven por ella); null = ninguna.</param>
    /// <param name="loadAll">Todos los canales, para CANAL+ / CANAL- cuando no hay lista o el canal no esta en ella.</param>
    public PlayerPresenter(IPlayerView view, UserPreferences prefs, EpgService epg,
        string? name, string[]? urls, string? epgId, string? resolver,
        Func<string, CancellationToken, Task<string[]>>? resolve = null, Func<DateTime>? utcNow = null,
        MediaKind kind = MediaKind.Tv, string? logoUrl = null,
        IReadOnlyList<Channel>? playlist = null, Func<Task<IReadOnlyList<Channel>>>? loadAll = null,
        SleepTimer? sleep = null)
    {
        _kind = kind;
        _playlist = playlist;
        _loadAll = loadAll;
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
        // La radio pasa el suyo: dura lo que el servicio, aunque se cambie de emisora desde el coche.
        Sleep = sleep ?? new SleepTimer(_utcNow);
    }

    /// <summary>El temporizador para apagar (15, 30, 60 o 90 minutos).</summary>
    public SleepTimer Sleep { get; }

    /// <summary>La radio o la tele.</summary>
    public MediaKind Kind => _kind;

    /// <summary>El reproductor de lo que llega en el intent.</summary>
    public static PlayerPresenter For(IPlayerView view, IPreferenceStore store, string cacheDirectory, PlayerRequest request,
        IReadOnlyList<Channel>? playlist = null, SleepTimer? sleep = null)
    {
        var prefs = UserPreferences.For(store, request.Kind);
        return new(view, prefs, EpgService.Shared(cacheDirectory, request.Kind),
            request.Name, request.Urls, request.EpgId, request.Resolver, kind: request.Kind, logoUrl: request.LogoUrl,
            playlist: playlist ?? PlayerPlaylist.Get(request.Kind), sleep: sleep,
            loadAll: async () => ChannelNumbers.Numbered(await ChannelCatalog.For(request.Kind, cacheDirectory, prefs).LoadAsync().ConfigureAwait(false), prefs.ChannelLanguage));
    }

    /// <summary>El canal que se esta viendo (cambia con CANAL+ / CANAL-).</summary>
    public string ChannelName { get; private set; }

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
        var epgId = _epgId;
        if (string.IsNullOrWhiteSpace(epgId))
            return;

        await _epg.LoadAsync().ConfigureAwait(false);

        _view.RunOnUi(() =>
        {
            // Si mientras tanto se ha cambiado de canal, este programa ya no toca.
            if (epgId != _epgId)
                return;

            if (_epg.GetCurrentProgram(epgId) is { } current)
            {
                _view.ShowProgram($"{current.TimeRange} · {current.Title}",
                    string.IsNullOrWhiteSpace(current.Description) ? null : current.Description);
            }
        });
    }

    /// <summary>CANAL+ / CANAL- y avance / retroceso de pagina: cambian de canal.</summary>
    public static bool IsChannelKey(int keyCode) =>
        keyCode is KeyCodes.ChannelUp or KeyCodes.ChannelDown or KeyCodes.PageUp or KeyCodes.PageDown;

    /// <summary>
    /// Arriba y abajo de la cruceta cambian de canal en la tele mientras no se ven los controles:
    /// muchos mandos (los de las cajas y sticks de Android TV) no tienen CANAL+ / CANAL- ni cifras. Con los
    /// controles a la vista, la cruceta sirve para moverse por ellos; en la radio se ven siempre.
    /// </summary>
    public static bool IsZapKey(int keyCode, MediaKind kind, bool controlsVisible) =>
        kind == MediaKind.Tv && !controlsVisible && keyCode is (KeyCodes.DpadUp or KeyCodes.DpadDown);

    /// <summary>
    /// Teclas del mando: amarilla / Y (favorito), CANAL+ / CANAL- y, en la tele, arriba y abajo (la
    /// pantalla solo las manda aqui sin controles a la vista); true = atendida.
    /// </summary>
    public bool KeyDown(int keyCode)
    {
        if (keyCode is KeyCodes.ProgYellow or KeyCodes.ButtonY)
        {
            ToggleFavorite();
            return true;
        }

        if (IsChannelKey(keyCode) || IsZapKey(keyCode, _kind, controlsVisible: false))
        {
            _ = ChangeChannelAsync(keyCode is KeyCodes.ChannelUp or KeyCodes.PageUp or KeyCodes.DpadUp ? 1 : -1);
            return true;
        }

        if (ChannelNumbers.DigitOf(keyCode) is var digit and >= 0)
        {
            _ = DigitAsync(digit);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Una cifra del mando: se va enseñando lo marcado y, con todas las cifras (o al pasar un momento
    /// sin mas), se pasa a ese canal de «Todos». Un numero que no existe no cambia nada.
    /// </summary>
    public async Task DigitAsync(int digit)
    {
        var list = await AllChannelsAsync().ConfigureAwait(false);
        var done = new TaskCompletionSource();
        _view.RunOnUi(() =>
        {
            var number = _digits.Push(digit, list.Count);
            if (number is { } complete)
                GoToNumber(list, complete);
            else if (_digits.IsActive)
            {
                _view.ShowNumberEntry(_digits.Typed);
                _view.ScheduleNumberTimeout(DigitEntry.Timeout);
            }

            done.SetResult();
        });
        await done.Task.ConfigureAwait(false);
    }

    /// <summary>Paso el momento sin mas cifras: al canal marcado (hilo de la interfaz).</summary>
    public void NumberTimeout()
    {
        if (_digits.Finish() is { } number && _all is { IsCompletedSuccessfully: true } all)
            GoToNumber(all.Result, number);
        else
            _view.ShowNumberEntry(null);
    }

    private void GoToNumber(IReadOnlyList<Channel> list, int number)
    {
        _view.ShowNumberEntry(null);
        if (ChannelNumbers.At(list, number) is { } channel && !string.Equals(channel.Name, ChannelName, StringComparison.OrdinalIgnoreCase))
            SwitchTo(channel);
        else if (ChannelNumbers.At(list, number) is null)
            _view.ShowMessage(Loc.Format("NoChannelNumber", number));
    }

    /// <summary>Pone el temporizador (0 = quitarlo) y lo dice junto al nombre del canal.</summary>
    public void SetSleep(int minutes)
    {
        Sleep.Set(minutes);
        _view.ScheduleSleep(Sleep.Remaining);
        _view.ShowSleepStatus(Sleep.StatusText());
        _view.ShowMessage(minutes == 0 ? Loc.Get("SleepCancelled") : Loc.Format("SleepSet", minutes));
    }

    /// <summary>
    /// Toca mirar el temporizador: si se ha acabado, se para; si no (el aviso llego antes), se
    /// vuelve a programar lo que falta y se pone al dia el texto.
    /// </summary>
    public void CheckSleep()
    {
        if (!Sleep.IsSet)
            return;

        if (Sleep.IsDue)
        {
            Sleep.Cancel();
            _view.ScheduleSleep(null);
            _view.ShowSleepStatus(null);
            _view.SleepFinished();
            return;
        }

        // Un aviso por minuto basta para el texto y para no pasarse de la hora.
        var left = Sleep.Remaining!.Value;
        _view.ScheduleSleep(left < TimeSpan.FromMinutes(1) ? left : TimeSpan.FromMinutes(1));
        _view.ShowSleepStatus(Sleep.StatusText());
    }

    /// <summary>
    /// Pasa al canal siguiente (+1) o anterior (-1) de la lista desde la que se abrio el
    /// reproductor, dando la vuelta en los extremos. Si no hay lista, o el canal no esta en ella,
    /// se usa la de todos los canales.
    /// </summary>
    public async Task ChangeChannelAsync(int step)
    {
        var list = _playlist is { } playlist && PlayerLogic.IndexOf(playlist, ChannelName) >= 0
            ? playlist
            : await AllChannelsAsync().ConfigureAwait(false);

        if (PlayerLogic.Step(list, ChannelName, step) is not { } next)
            return;

        var done = new TaskCompletionSource();
        _view.RunOnUi(() =>
        {
            SwitchTo(next);
            done.SetResult();
        });
        await done.Task.ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Channel>> AllChannelsAsync()
    {
        if (_loadAll is null)
            return [];

        try
        {
            return await (_all ??= _loadAll()).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Sin lista (ni red ni copia): se vuelve a intentar en la siguiente pulsacion.
            _all = null;
            return [];
        }
    }

    /// <summary>El reproductor pasa a otro canal: titulo, favorito, guia, ultimo canal y su emision.</summary>
    public void SwitchTo(Channel channel)
    {
        Stop();
        ChannelName = channel.Name;
        _epgId = string.IsNullOrWhiteSpace(channel.EpgId) ? null : channel.EpgId;
        _resolver = channel.Resolver;
        _logoUrl = string.IsNullOrWhiteSpace(channel.LogoUrl) ? null : channel.LogoUrl;
        _streams = new StreamFailover([.. channel.StreamUrls], channel.Resolver);

        _view.SetTitle(ChannelName);
        _view.SetFavorite(_prefs.IsFavorite(ChannelName));
        _view.ClearProgram();
        if (_kind == MediaKind.Radio)
            _view.ShowArtwork(_logoUrl);
        _view.ShowChannelBanner();
        _ = ShowNumberAsync(channel);
        _prefs.LastChannel = ChannelName;

        _ = LoadEpgAsync();
        if (_view.HasPlayer)
            _ = StartAsync();
    }

    /// <summary>
    /// El numero del canal delante del nombre, en la tele: el mismo de su tarjeta y del que se marca con
    /// las cifras. Si la lista entera aun no esta cargada, el nombre sale ya y el numero en cuanto llega.
    /// </summary>
    private async Task ShowNumberAsync(Channel channel)
    {
        if (_kind != MediaKind.Tv || _loadAll is null)
            return;

        // La primera vez hay que leer la lista: fuera del hilo de la interfaz, para no frenar el cambio.
        var all = _all is { IsCompletedSuccessfully: true } loaded ? loaded.Result : await Task.Run(AllChannelsAsync).ConfigureAwait(false);
        var title = HomeLogic.NumberedName(ChannelNumbers.NumberOf(all, channel.Name), channel.Name);
        _view.RunOnUi(() =>
        {
            // Si mientras tanto se ha cambiado de canal, este numero ya no toca.
            if (ChannelName == channel.Name)
                _view.SetTitle(title);
        });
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

/// <summary>Moverse por la lista del reproductor con CANAL+ / CANAL-, sin Android.</summary>
public static class PlayerLogic
{
    /// <summary>
    /// Al salir al inicio, el canal se queda en una ventanita: solo la tele (la radio ya sigue
    /// sonando sola), solo con algo puesto y solo si el sistema lo admite.
    /// </summary>
    public static bool AutoPip(MediaKind kind, bool supported, bool playing) => kind == MediaKind.Tv && supported && playing;

    /// <summary>Posicion del canal con ese nombre (sin mirar mayusculas), o -1.</summary>
    public static int IndexOf(IReadOnlyList<Channel> channels, string name) => HomeLogic.IndexOf(channels, name);

    /// <summary>
    /// El canal <paramref name="step"/> puestos mas alla del actual, dando la vuelta en los extremos;
    /// si el actual no esta, el primero (hacia delante) o el ultimo (hacia atras). Null si la lista
    /// esta vacia o el unico canal es el que se ve.
    /// </summary>
    public static Channel? Step(IReadOnlyList<Channel> channels, string current, int step)
    {
        var count = channels.Count;
        if (count == 0 || step == 0)
            return null;

        var index = IndexOf(channels, current);
        var next = index < 0
            ? (step > 0 ? 0 : count - 1)
            : (((index + step) % count) + count) % count;

        return index == next ? null : channels[next];
    }
}
