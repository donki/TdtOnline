using Android.Runtime;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;

namespace TdtOnline.Platform;

/// <summary>
/// Se entera de los errores del reproductor con <c>PlayerErrorListener.java</c>. No usar nunca un
/// <see cref="IPlayerListener"/> escrito en C#: recibe todos los avisos y cada lista del canal (miles de objetos cada
/// pocos segundos) se queda en memoria hasta cerrar la aplicacion (cierres en Play, 2026.12.13.0).
/// </summary>
public static class PlayerErrors
{
    public static void Listen(IExoPlayer player, Action onError)
    {
        var type = JNIEnv.FindClass("com/socratic/tdtonline/PlayerErrorListener");
        try
        {
            // Sin «using»: es codigo de C# al que Java llama mas tarde; al liberarlo aqui, el aviso no llegaria nunca.
            var callback = new Java.Lang.Runnable(onError);
            var constructor = JNIEnv.GetMethodID(type, "<init>", "(Ljava/lang/Runnable;)V");
            var handle = JNIEnv.NewObject(type, constructor, new JValue(callback));
            using var listener = Java.Lang.Object.GetObject<Java.Lang.Object>(handle, JniHandleOwnership.TransferLocalRef)!;
            player.AddListener(listener.JavaCast<IPlayerListener>());
        }
        finally
        {
            JNIEnv.DeleteGlobalRef(type);
        }
    }
}
