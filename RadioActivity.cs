using Android.Content.PM;
using TdtOnline.Models;

namespace TdtOnline;

/// <summary>
/// La radio: la misma pantalla que la de los canales (<see cref="MainActivity"/>), con la lista de
/// emisoras, la guia de la radio y sus propios favoritos. Se abre con el boton de la radio de la
/// cabecera; atras (sin buscador abierto) o el boton de la tele vuelven a los canales.
/// </summary>
[Activity(
    Label = "TDT Online",
    Exported = false,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public sealed class RadioActivity : MainActivity
{
    protected override MediaKind Kind => MediaKind.Radio;
}
