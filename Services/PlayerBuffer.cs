namespace TdtOnline.Services;

/// <summary>Cuanto video se guarda por adelantado segun la memoria que Android da a la aplicacion.</summary>
public static class PlayerBuffer
{
    private const int Mb = 1024 * 1024;

    /// <summary>El del boton de un canal: video pequeño y sin sonido.</summary>
    public const int PreviewBytes = 4 * Mb;

    /// <summary>
    /// Un cuarto de la memoria de la aplicacion, entre 24 MB (unos 20 s de un canal en alta
    /// definicion) y 64 MB.
    /// </summary>
    /// <param name="memoryClassMb">Lo que dice <c>ActivityManager.MemoryClass</c>; 0 = no se sabe.</param>
    public static int TargetBytes(int memoryClassMb) => Math.Clamp(memoryClassMb / 4, 24, 64) * Mb;
}
