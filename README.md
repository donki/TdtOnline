# TDT Online

Los canales de la TDT por internet, en el móvil, la tablet y **Android TV**: lista de canales
por categoría con buscador y favoritos, logotipos, guía de programación y reproducción en directo.

## Dónde conseguirla

- **Google Play:** https://play.google.com/store/apps/details?id=com.socratic.tdtonline
- **Releases de GitHub** (APK / EXE / MSIX de cada versión): https://github.com/donki/TdtOnline/releases

## Cómo funciona

- **De dónde salen los canales.** De [donki/tdt-canales](https://github.com/donki/tdt-canales)
  (`canales.json`), una lista propia que `build.py` genera a partir de
  [TDTChannels](https://github.com/LaQuay/TDTChannels) (Apache 2.0; las emisiones **oficiales** de
  cada cadena) y del grupo «Spain» de [Free-TV/IPTV](https://github.com/Free-TV/IPTV), comprobada
  dirección a dirección desde España. La aplicación se la baja **cada vez que arranca** (con copia
  para cuando no hay red) y no aloja ni reemite nada: abre lo que cada cadena publica.
- **Ajustes.** Se pueden añadir más listas (JSON de tdt-canales, JSON de TDTChannels o M3U/M3U8),
  quitarlas, volver a descargarlas ahora mismo o restaurar la lista por defecto. La primera lista
  manda en el orden de categorías; las demás añaden canales y emisiones de repuesto.
- **DMAX.** Su web no publica dirección fija: la pide a la plataforma de la cadena en cada
  reproducción (un token anónimo y la información de reproducción del canal; sin cuenta y sin DRM).
  La app hace esas mismas dos peticiones al ir a verlo (`Services/SonicLive.cs`). Solo aparece si la
  comprobación de arranque ve el directo encendido; la cadena lo tiene apagado en su web desde al
  menos septiembre de 2026, así que de momento no sale.
- **Lo que no está.** Antena 3, laSexta, Neox, Nova, Mega, Telecinco, Cuatro, FDF, Energy, Divinity,
  Be Mad y Boing no publican emisión abierta en ninguna lista pública: solo se ven en sus propias
  plataformas (Atresplayer, Mitele), con registro y DRM. Por eso no salen.
- **Parrilla.** Una fila por canal con lo que emite ahora y lo que viene después (guía de
  TDTChannels); OK sobre el canal o sobre un programa lo abre. Se abre con el botón de rejilla de la
  cabecera o con el botón rojo del mando.
- **Reproductor.** ExoPlayer (Media3) con HLS. Si la dirección principal de un canal falla, se
  prueba la siguiente antes de dar el aviso.
- **Una sola interfaz** para móvil y tele: categorías en pastillas y canales en rejilla; en la tele
  se navega con la cruceta del mando (foco con borde de marca), en el móvil se toca. El APK lleva el
  `LEANBACK_LAUNCHER` y el banner para el lanzador de Android TV, y declara que ni la pantalla
  táctil ni Leanback son obligatorias.
- Es **.NET para Android** sin MAUI: en una tele el foco tiene que ir de tarjeta en tarjeta y los
  controles nativos lo hacen solos.

## Google Play

`com.socratic.tdtonline` · pista de **pruebas cerradas (`alpha`)** · dada de alta el 2026-09-13.

**La clave de subida es propia de esta app**, igual que en Task Manager: Play rechazó el primer
bundle firmado con la clave compartida (`403 APK signed with a key that is also used to sign an
APK that is delivered to users`), tres veces seguidas, así que se creó
`Mobile\Shared\socratic-tdtonline-upload.keystore` (alias `tdtonline`, SHA1
`9F:F6:1D:92:96:17:6A:66:5C:29:1C:67:ED:0B:51:AF:FD:F0:25:A5`, la misma contraseña que la
compartida, fuera del repositorio). Una vez entró el primer bundle, esa clave quedó fijada. Lo que
se instala por USB sigue firmado con la compartida (`Shared\signing.props`).

```powershell
$pass = (Get-Content D:\sOCProjects\password.txt -Raw).Trim()
dotnet publish -c Release -f net10.0-android36.0 -p:AndroidPackageFormat=aab `
  -p:AndroidSigningKeyStore="D:\sOCProjects\Mobile\Shared\socratic-tdtonline-upload.keystore" `
  -p:AndroidSigningKeyAlias=tdtonline -p:AndroidSigningStorePass=$pass -p:AndroidSigningKeyPass=$pass
pwsh ..\Hiker\Hiker\publish_aab_to_play.ps1 -PackageName com.socratic.tdtonline -AabPath <aab> `
  -Track alpha -Status draft -SkipStoreListing -SkipStoreIcon -AssumeYes
```

La ficha (textos, icono, gráfico destacado, banner de TV y capturas de teléfono, tablet y TV)
vive en `Mobile\GooglePlayConsole\TdtOnline\` y se sube con `python _COMUN/subir_ficha.py TdtOnline`.
Mientras la app esté en borrador en la consola, las releases solo se pueden crear como `draft`.

## Compilar y probar

```
dotnet build -c Debug -f net10.0-android36.0 -p:AndroidKeyStore=true -p:AndroidSigningStorePass=<pass> -p:AndroidSigningKeyPass=<pass>
adb install -r bin\Debug\net10.0-android36.0\com.socratic.tdtonline-Signed.apk
```

Emulador de Android TV (el SDK trae las imágenes):

```
sdkmanager "system-images;android-34;android-tv;x86_64"
avdmanager create avd -n tv -k "system-images;android-34;android-tv;x86_64" -d tv_1080p
emulator -avd tv
```

## Pruebas

`TdtOnline.Tests` (xUnit, net10.0) enlaza los ficheros puros de la app (listas, guía, búsqueda,
favoritos, textos, DMAX, preferencias, el cambio de dirección del reproductor en `StreamFailover`,
el registro de errores y el gestor global de excepciones en `ErrorReporter`, la copia de los
logotipos en `LogoStore`) y el estado de cada pantalla: desde 2026-11-27 las actividades solo pintan
y pasan los toques a un presentador sin Android (`HomePresenter`, `PlayerPresenter`,
`GuidePresenter`, `SettingsPresenter`; «Acerca de» en `AboutLogic`). Todo se prueba sin red externa
ni Android: lo que sale a la red (listas, guía, logotipos y el servicio de DMAX) va contra un
servidor local en 127.0.0.1. Estado a 2026-11-27: **224 pruebas** (todas pasan), **100 %** del
código instrumentado (1 323 líneas) y **67,8 %** sobre toda la app con la medida común
(`Mobile/Shared/cobertura-app.py`, General §8.6: 1 323 de 1 952 líneas ejecutables; antes 46,0 %).
Entre ellas, las de `InlineIcons`: ningún texto, diseño ni código de la app lleva emoji
(General §6.2). Lo que queda sin probar es solo el enlace con Android (inflar vistas, adaptadores de
RecyclerView, foco de la cruceta, ExoPlayer, `IconText`, decodificar los logotipos, las
SharedPreferences y los ganchos de `TdtApplication`): solo se puede medir con un banco en el
dispositivo, que coverlet no mide. El banco tarda **≈ 1 s** (≈ 4 s con el arranque de `dotnet test`
y la cobertura).
```
dotnet test TdtOnline.Tests --collect:"XPlat Code Coverage"
dotnet tool restore
dotnet tool run reportgenerator -reports:"TdtOnline.Tests/TestResults/*/coverage.cobertura.xml" -targetdir:coverage -reporttypes:TextSummary
```

## Funcionalidades completadas (v2026.09.12.1)

- Canales favoritos con pulsación larga / tecla de mando y categoría inicial dinámica «Favoritos» (con la estrella dibujada, sin emoji desde la v2026.11.16.0).
- Guía de programación (EPG) en directo desde TDTChannels (`TV.json`), visible en tarjetas y reproductor.
- Persistencia de último canal visto para reanudación rápida.
- Diálogo canónico «Acerca de» (autor Josep Solà, Socratic, licencia MIT, transparencia de emisiones abiertas).
- Ficha oficial para Google Play redactada en `Mobile/GooglePlayConsole/TdtOnline/ficha.md`.

## Pendiente

- Probar en un Android TV real o en el emulador con la cruceta del mando a distancia.
- Generar capturas de pantalla de la interfaz de Android TV para la ficha de Google Play.
