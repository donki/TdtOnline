package com.socratic.tdtonline;

import androidx.media3.common.PlaybackException;
import androidx.media3.common.Player;

/**
 * Avisa solo de los errores del reproductor. Va en Java a proposito: un oyente escrito en C# recibe
 * todos los avisos de ExoPlayer, y cada uno deja retenido en memoria lo que trae (en cada refresco de la lista
 * de un canal en directo, una copia entera de ella) hasta que la aplicacion se cierra por falta de memoria.
 */
public final class PlayerErrorListener implements Player.Listener {
    private final Runnable onError;

    public PlayerErrorListener(Runnable onError) {
        this.onError = onError;
    }

    @Override
    public void onPlayerError(PlaybackException error) {
        onError.run();
    }
}
