using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// La emision, sin sonido, en los botones de los canales en lugar del logotipo (Ajustes): en el que
/// tiene el foco o en todos los que se ven (<see cref="PreviewMode"/>).
/// </summary>
/// <remarks>
/// SIEMPRE por software, nunca con el decodificador de la tele: abrirlo y cerrarlo al ir de boton en
/// boton agota la memoria de su controlador de video, y entonces no se ve nada en ninguna aplicacion
/// hasta reiniciarla (Xiaomi MiTV, 2026-12-26). En «todos», el del foco va en directo y los demas se
/// renuevan por turnos (<see cref="PreviewTurns"/>), con la ultima imagen puesta mientras esperan. El
/// logotipo se queda hasta la primera imagen y si el canal falla.
/// </remarks>
/// <param name="visible">Los botones que se ven ahora, con su canal.</param>
public sealed class CardPreviews(Context context, Func<IReadOnlyList<(View Card, Channel Channel)>> visible)
{
    /// <summary>Lo que hay que quedarse en un boton para que empiece: no se abre cada canal por el que se pasa.</summary>
    private static readonly TimeSpan FocusDelay = TimeSpan.FromMilliseconds(800);

    private const long TickMs = 400;

    /// <summary>Imagenes que se guardan: varias pantallas, de unos 60 KB cada una.</summary>
    private const int MaxStills = 60;

    private readonly Android.OS.Handler _handler = new(Android.OS.Looper.MainLooper!);
    private readonly PreviewTurns _turns = new();
    private readonly List<CardPlayer> _rotating = [];
    private CardPlayer? _live;
    private readonly Dictionary<string, Bitmap> _stills = new(StringComparer.Ordinal);
    private readonly Queue<string> _stillOrder = new();
    private Java.Lang.Runnable? _tick;
    private int _limit;
    private View? _focused;
    private DateTime _focusedAt;

    public PreviewMode Mode { get; private set; }

    /// <summary>Al volver a la pantalla. True si ha cambiado el modo y hay que repintar los botones.</summary>
    public bool Start(PreviewMode mode)
    {
        Release();
        var changed = Mode != mode;
        Mode = mode;
        if (changed)
        {
            _stills.Clear();
            _stillOrder.Clear();
            _turns.Clear();
        }

        var lowMemory = (context.GetSystemService(Context.ActivityService) as Android.App.ActivityManager)?.IsLowRamDevice ?? false;
        _limit = PreviewTurns.Rotating(mode, lowMemory);
        if (mode != PreviewMode.Off)
        {
            _tick = new Java.Lang.Runnable(Tick);
            _handler.PostDelayed(_tick, TickMs);
        }

        return changed;
    }

    /// <summary>Se sale de la pantalla: suelta los decodificadores, que los necesita el reproductor.</summary>
    public void Release()
    {
        if (_tick is not null)
            _handler.RemoveCallbacks(_tick);
        _tick = null;
        foreach (var player in Players())
        {
            Stop(player);
            player.Release();
        }

        _rotating.Clear();
        _live = null;
    }

    private List<CardPlayer> Players() => _live is null ? [.. _rotating] : [_live, .. _rotating];

    public void Focus(View card)
    {
        _focused = card;
        _focusedAt = DateTime.UtcNow;
    }

    public void Unfocus(View card)
    {
        if (card.Equals(_focused))
            _focused = null;
        if (Mode == PreviewMode.Focused)
            Recycle(card);
    }

    /// <summary>La lista pinta ese boton: con la ultima imagen de su canal si la hay; si no, el logotipo.</summary>
    public void Bind(View card, Channel channel)
    {
        Recycle(card);
        ShowStill(card, Mode == PreviewMode.All ? _stills.GetValueOrDefault(channel.Name) : null);
    }

    /// <summary>La lista recicla ese boton: su reproductor queda libre.</summary>
    public void Recycle(View card)
    {
        foreach (var player in Players())
        {
            if (card.Equals(player.Card))
                Stop(player);
        }
    }

    private void Tick()
    {
        if (_tick is not { } tick)
            return;

        var now = DateTime.UtcNow;
        var cards = visible();
        var focused = cards.FirstOrDefault(c => c.Card.Equals(_focused));

        foreach (var player in Players())
        {
            if (player.Card is null)
                continue;

            if (player.Failed)
            {
                _turns.Failed(player.Channel!.Name, now);
                Stop(player);
            }
            else if (!cards.Any(c => c.Card.Equals(player.Card)) || (player == _live && !player.Card.Equals(_focused)))
            {
                Stop(player);
            }
        }

        if (focused.Card is not null && now - _focusedAt >= FocusDelay && !focused.Card.Equals(_live?.Card)
            && !_turns.HasFailed(focused.Channel.Name, now))
        {
            Recycle(focused.Card); // si se estaba renovando por turnos
            Play(_live ??= new CardPlayer(context), focused.Card, focused.Channel, now);
        }

        if (_limit > 0)
            Rotate([.. cards.Where(c => !c.Card.Equals(_focused))], now);

        _handler.PostDelayed(tick, TickMs);
    }

    private void Rotate(IReadOnlyList<(View Card, Channel Channel)> cards, DateTime now)
    {
        // Uno por vuelta: abrir varios a la vez se notaria al moverse con el mando.
        var playing = _rotating.Where(p => p.Channel is not null).Select(p => p.Channel!.Name).ToHashSet();
        if (_turns.Next(cards.Select(c => c.Channel.Name), playing, now) is not { } next)
            return;

        var player = _rotating.Find(p => p.Card is null);
        if (player is null && _rotating.Count < _limit)
        {
            player = new CardPlayer(context);
            _rotating.Add(player);
        }

        if (player is null)
        {
            player = _rotating.Find(p => PreviewTurns.GivesWay(p.StartedAt, p.LiveSince, now));
            if (player is null)
                return;
            if (player.LiveSince is null)
                _turns.Failed(player.Channel!.Name, now);
        }

        var (card, channel) = cards.First(c => c.Channel.Name == next);
        Play(player, card, channel, now);
    }

    private void Play(CardPlayer player, View card, Channel channel, DateTime now)
    {
        Stop(player);
        player.Play(card, channel, now);
    }

    /// <summary>Para ese reproductor; en «todos» su boton se queda con la ultima imagen.</summary>
    private void Stop(CardPlayer player)
    {
        if (player.Card is not { } card || player.Channel is not { } channel)
            return;

        if (Mode == PreviewMode.All && player.LiveSince is not null)
        {
            _turns.Shown(channel.Name, DateTime.UtcNow);
            if (player.Capture() is { } still)
                Keep(channel.Name, still);
        }

        player.Stop();
        ShowStill(card, Mode == PreviewMode.All ? _stills.GetValueOrDefault(channel.Name) : null);
    }

    private void Keep(string name, Bitmap still)
    {
        // Las que se sustituyen las recoge la memoria: puede que un boton aun las este pintando.
        if (!_stills.ContainsKey(name))
            _stillOrder.Enqueue(name);
        _stills[name] = still;
        if (_stillOrder.Count > MaxStills)
            _stills.Remove(_stillOrder.Dequeue());
    }

    private static void ShowStill(View card, Bitmap? still)
    {
        var view = card.FindViewById<ImageView>(Resource.Id.still)!;
        view.SetImageBitmap(still);
        view.Visibility = still is null ? ViewStates.Gone : ViewStates.Visible;
        card.FindViewById<ImageView>(Resource.Id.logo)!.Visibility = still is null ? ViewStates.Visible : ViewStates.Invisible;
    }
}

/// <summary>Un reproductor pequeño y sin sonido que pinta en el boton de un canal.</summary>
internal sealed class CardPlayer
{
    private readonly Context _context;
    private readonly Android.OS.Handler _handler = new(Android.OS.Looper.MainLooper!);
    private readonly DefaultHttpDataSource.Factory _http;
    private readonly IExoPlayer _exo;
    private StreamFailover? _streams;
    private TextureView? _video;

    /// <summary>Cambia con cada canal: lo que llega tarde de uno anterior no se atiende.</summary>
    private int _turn;

    public CardPlayer(Context context)
    {
        _context = context;
        _exo = PlayerFactory.BuildPreview(context, out _http);
        PlayerErrors.Listen(_exo, OnError);
    }

    public View? Card { get; private set; }

    public Channel? Channel { get; private set; }

    public DateTime StartedAt { get; private set; }

    /// <summary>Cuando llego la primera imagen; null si aun no.</summary>
    public DateTime? LiveSince { get; private set; }

    /// <summary>No queda ninguna direccion que probar.</summary>
    public bool Failed { get; private set; }

    public void Play(View card, Channel channel, DateTime now)
    {
        Card = card;
        Channel = channel;
        StartedAt = now;

        var logo = card.FindViewById<ImageView>(Resource.Id.logo)!;
        var still = card.FindViewById<ImageView>(Resource.Id.still)!;
        var frame = (RelativeLayout)logo.Parent!;
        var turn = _turn;
        _video = new TextureView(_context)
        {
            SurfaceTextureListener = new Surfaces(_exo, () =>
            {
                if (turn != _turn)
                    return;
                LiveSince = DateTime.UtcNow;
                logo.Visibility = ViewStates.Invisible;
            }),
        };
        // Encima del logotipo y de la ultima imagen, y debajo de la estrella.
        frame.AddView(_video, frame.IndexOfChild(still) + 1, new RelativeLayout.LayoutParams(still.LayoutParameters!));
        ((RelativeLayout.LayoutParams)_video.LayoutParameters!).AddRule(LayoutRules.CenterInParent);

        _streams = new StreamFailover([.. channel.StreamUrls], channel.Resolver);
        Do(_streams.Start());
    }

    /// <summary>Lo que se esta viendo, en pequeño.</summary>
    public Bitmap? Capture()
    {
        if (_video is not { IsAvailable: true, Width: > 0, Height: > 0 } video)
            return null;

        try
        {
            using var target = Bitmap.CreateBitmap(228, 128, Bitmap.Config.Argb8888!)!;
            video.GetBitmap(target);
            return target.Copy(Bitmap.Config.Rgb565!, false);
        }
        catch (Java.Lang.Throwable)
        {
            return null; // sin memoria o sin imagen: se queda el logotipo
        }
    }

    public void Stop()
    {
        _turn++;
        _streams = null;
        _exo.Stop();
        _exo.ClearMediaItems();
        if (_video is not null)
            (_video.Parent as ViewGroup)?.RemoveView(_video);
        _video = null;
        Card = null;
        Channel = null;
        LiveSince = null;
        Failed = false;
    }

    public void Release() => _exo.Release();

    private void OnError()
    {
        if (_streams is not { } streams)
            return;

        // Un fallo del decodificador (4000-4999) no se arregla con otra direccion.
        if (_exo.PlayerError?.ErrorCode is >= 4000 and < 5000)
            Failed = true;
        else
            Do(streams.Failed(DateTime.UtcNow).Step);
    }

    private void Do(StreamStep step)
    {
        if (step == StreamStep.Resolve)
        {
            _ = ResolveAsync(Channel!.Resolver!, _turn);
        }
        else if (step == StreamStep.Play && _streams?.CurrentUrl is { } url)
        {
            _http.SetUserAgent(StreamUserAgent.For(url));
            _exo.SetMediaItem(PlayerFactory.Item(url, Channel!.Name, null, null));
            _exo.PlayWhenReady = true;
            _exo.Prepare();
        }
        else
        {
            Failed = true;
        }
    }

    private async Task ResolveAsync(string resolver, int turn)
    {
        IReadOnlyList<string> urls;
        try
        {
            urls = await SonicLive.ResolveAsync(resolver, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            urls = [];
        }

        _handler.Post(() =>
        {
            if (turn == _turn && _streams is { } streams)
                Do(streams.Resolved(urls, DateTime.UtcNow));
        });
    }

    /// <summary>Da la superficie al reproductor y avisa con la primera imagen.</summary>
    private sealed class Surfaces(IExoPlayer player, Action onFirst) : Java.Lang.Object, TextureView.ISurfaceTextureListener
    {
        private Surface? _surface;
        private bool _seen;

        public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height)
        {
            _surface = new Surface(surface);
            player.SetVideoSurface(_surface);
        }

        public bool OnSurfaceTextureDestroyed(SurfaceTexture surface)
        {
            if (_surface is not null)
                player.ClearVideoSurface(_surface);
            _surface?.Release();
            _surface = null;
            return true;
        }

        public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height)
        {
        }

        public void OnSurfaceTextureUpdated(SurfaceTexture surface)
        {
            if (_seen)
                return;
            _seen = true;
            onFirst();
        }
    }
}
