using Android.Content;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using TdtOnline.Models;
using TdtOnline.Services;

namespace TdtOnline.Platform;

/// <summary>Crea el ExoPlayer de la tele (en el reproductor) y el de la radio (en el servicio), igual en los dos.</summary>
public static class PlayerFactory
{
    /// <summary>
    /// ExoPlayer con las redirecciones de https a http permitidas: muchas emisoras de radio (y algun
    /// canal) dan una direccion que redirige a su servidor de emision por http, y por defecto ExoPlayer
    /// no las sigue. En la radio, ademas, se queda con el foco de audio (se calla si suena otra app),
    /// se pausa al quitar los auriculares y mantiene la wifi despierta con la pantalla apagada.
    /// </summary>
    /// <param name="http">La fabrica de conexiones: el reproductor le cambia el nombre (User-Agent) por canal.</param>
    public static IExoPlayer Build(Context context, MediaKind kind, out DefaultHttpDataSource.Factory http)
    {
        http = new DefaultHttpDataSource.Factory().SetAllowCrossProtocolRedirects(true)!;
        var sources = Sources(context, http);
        // Los decodificadores en modo sincrono: con el asincrono (el de Android 12 en adelante) algunos
        // moviles (Redmi A1 y Redmi 12) dejaban una excepcion de MediaCodec sin atender en un hilo del
        // sistema y la aplicacion se cerraba sin pasar por el gestor de errores (Play, 2026.12.01.0).
        var renderers = new DefaultRenderersFactory(context).ForceDisableMediaCodecAsynchronousQueueing()!;
        // Tope a lo que se guarda por adelantado: por defecto son unos 144 MB de memoria de Java, y en
        // las teles y sticks la aplicacion entera tiene entre 128 y 200 (cierres por memoria en Play, 2026.12.13.0).
        var memoryMb = (context.GetSystemService(Context.ActivityService) as Android.App.ActivityManager)?.MemoryClass ?? 0;
        var buffer = new DefaultLoadControl.Builder().SetTargetBufferBytes(PlayerBuffer.TargetBytes(memoryMb))!.Build()!;
        var player = new ExoPlayerBuilder(context, renderers).SetMediaSourceFactory(sources)!.SetLoadControl(buffer)!.Build()!;

        if (kind == MediaKind.Radio)
        {
            var audio = new AudioAttributes.Builder()
                .SetUsage(C.UsageMedia)!
                .SetContentType(C.AudioContentTypeMusic)!
                .Build()!;
            player.SetAudioAttributes(audio, true);
            player.SetHandleAudioBecomingNoisy(true);
            player.SetWakeMode(C.WakeModeNetwork);
        }
        else
        {
            // En la tele el audio en el idioma de la aplicacion, si el canal lo trae en varios.
            player.TrackSelectionParameters = player.TrackSelectionParameters!.BuildUpon()!
                .SetPreferredAudioLanguage(Localization.Loc.Language)!
                .Build();
        }

        return player;
    }

    /// <summary>
    /// El de los botones de los canales: sin sonido (ni se baja), con la imagen mas pequeña que ofrezca
    /// el canal, muy poco guardado y siempre por software (ver <see cref="CardPreviews"/>).
    /// </summary>
    public static IExoPlayer BuildPreview(Context context, out DefaultHttpDataSource.Factory http)
    {
        http = new DefaultHttpDataSource.Factory().SetAllowCrossProtocolRedirects(true)!;
        var renderers = new DefaultRenderersFactory(context).ForceDisableMediaCodecAsynchronousQueueing()!.SetMediaCodecSelector(new SoftwareOnly())!;
        var buffer = new DefaultLoadControl.Builder()
            .SetTargetBufferBytes(PlayerBuffer.PreviewBytes)!
            .SetBufferDurationsMs(5000, 10000, 500, 1000)!
            .Build()!;
        var player = new ExoPlayerBuilder(context, renderers).SetMediaSourceFactory(Sources(context, http))!.SetLoadControl(buffer)!.Build()!;
        player.TrackSelectionParameters = player.TrackSelectionParameters!.BuildUpon()!
            .SetTrackTypeDisabled(C.TrackTypeAudio, true)!
            .SetForceLowestBitrate(true)!
            .Build();
        player.Volume = 0;
        return player;
    }

    /// <summary>Solo los decodificadores por software; si no hay para ese formato, no se previsualiza.</summary>
    private sealed class SoftwareOnly : Java.Lang.Object, AndroidX.Media3.ExoPlayer.MediaCodec.IMediaCodecSelector
    {
        public IList<AndroidX.Media3.ExoPlayer.MediaCodec.MediaCodecInfo>? GetDecoderInfos(string? mimeType, bool requiresSecure, bool requiresTunneling) =>
            [.. AndroidX.Media3.ExoPlayer.MediaCodec.IMediaCodecSelector.PreferSoftware!
                .GetDecoderInfos(mimeType, requiresSecure, requiresTunneling)!.Where(d => d.SoftwareOnly)];
    }

    private static AndroidX.Media3.ExoPlayer.Source.DefaultMediaSourceFactory Sources(Context context, DefaultHttpDataSource.Factory http) =>
        new(new DefaultDataSource.Factory(context, http));

    /// <summary>
    /// El elemento a reproducir con su nombre, el programa y el logotipo: es lo que pinta la
    /// notificacion, la pantalla de bloqueo y Android Auto.
    /// </summary>
    public static MediaItem Item(string url, string title, string? program, string? logoUrl)
    {
        var metadata = new MediaMetadata.Builder()
            .SetTitle(title)!
            .SetDisplayTitle(title)!
            .SetStation(title)!
            .SetArtist(program)!
            .SetIsPlayable(Java.Lang.Boolean.True)!
            .SetIsBrowsable(Java.Lang.Boolean.False)!;
        if (logoUrl is not null)
            metadata.SetArtworkUri(Android.Net.Uri.Parse(logoUrl));

        return new MediaItem.Builder()
            .SetUri(url)!
            .SetMediaId(MediaLibraryTree.StationId(title))!
            .SetMediaMetadata(metadata.Build())!
            .Build()!;
    }
}
