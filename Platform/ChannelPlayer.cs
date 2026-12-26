using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>
/// ExoPlayer tal como lo ven los demas (el PlayerView, la sesion de medios, la notificacion, los
/// auriculares, Android Auto): «siguiente» y «anterior» son CANAL+ y CANAL-, y no hay velocidad de
/// reproduccion (es en directo).
/// </summary>
/// <remarks>
/// ExoPlayer va con «repetir todo» y un solo elemento: asi el mismo dice que hay siguiente y
/// anterior, la sesion los ofrece y los mandos los pintan; aqui se cogen antes de que lleguen a
/// el. De paso, una emisora que se corta (fin de la emision) vuelve a empezar sola.
/// Lo que pide Android Auto (un elemento con el identificador de una emisora) va a
/// <paramref name="playStation"/>: la direccion la pone el reproductor, con su cambio de direccion.
/// </remarks>
public sealed class ChannelPlayer : ForwardingPlayer
{
    private readonly Action<int> _step;
    private readonly Func<string, bool>? _playStation;

    public ChannelPlayer(IExoPlayer inner, Action<int> step, Func<string, bool>? playStation = null) : base(inner)
    {
        Inner = inner;
        _step = step;
        _playStation = playStation;
        inner.RepeatMode = ForwardingPlayer.InterfaceConsts.RepeatModeAll;
    }

    public IExoPlayer Inner { get; }

    public override bool IsCommandAvailable(int command) =>
        command != InterfaceConsts.CommandSetSpeedAndPitch && base.IsCommandAvailable(command);

    public override PlayerCommands? AvailableCommands =>
        base.AvailableCommands?.BuildUpon()?.Remove(InterfaceConsts.CommandSetSpeedAndPitch)?.Build();

    public override void SeekToNext() => _step(1);

    public override void SeekToNextMediaItem() => _step(1);

    public override void SeekToPrevious() => _step(-1);

    public override void SeekToPreviousMediaItem() => _step(-1);

    public override void SetMediaItem(MediaItem? mediaItem)
    {
        if (!Station(mediaItem))
            base.SetMediaItem(mediaItem);
    }

    public override void SetMediaItem(MediaItem? mediaItem, bool resetPosition)
    {
        if (!Station(mediaItem))
            base.SetMediaItem(mediaItem, resetPosition);
    }

    public override void SetMediaItem(MediaItem? mediaItem, long startPositionMs)
    {
        if (!Station(mediaItem))
            base.SetMediaItem(mediaItem, startPositionMs);
    }

    public override void SetMediaItems(IList<MediaItem>? mediaItems)
    {
        if (!Station(First(mediaItems, 0)))
            base.SetMediaItems(mediaItems);
    }

    public override void SetMediaItems(IList<MediaItem>? mediaItems, bool resetPosition)
    {
        if (!Station(First(mediaItems, 0)))
            base.SetMediaItems(mediaItems, resetPosition);
    }

    public override void SetMediaItems(IList<MediaItem>? mediaItems, int startIndex, long startPositionMs)
    {
        if (!Station(First(mediaItems, startIndex)))
            base.SetMediaItems(mediaItems, startIndex, startPositionMs);
    }

    private static MediaItem? First(IList<MediaItem>? items, int index) =>
        items is { Count: > 0 } ? items[Math.Clamp(index, 0, items.Count - 1)] : null;

    /// <summary>Si es una emisora de la biblioteca, se la pasa a la radio; true = atendido.</summary>
    private bool Station(MediaItem? item) =>
        _playStation is not null && MediaLibraryTree.StationName(item?.MediaId) is { } name && _playStation(name);
}
