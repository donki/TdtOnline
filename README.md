# TDT Online

Los canales de la TDT y las **emisoras de radio** por internet, en el móvil, la tablet y
**Android TV**: lista de canales y de emisoras por categoría con buscador y favoritos, logotipos,
guía de programación de varios días y reproducción en directo (la radio, también en segundo plano).

## Dónde conseguirla

- **Google Play:** https://play.google.com/store/apps/details?id=com.socratic.tdtonline
- **Releases de GitHub** (APK / EXE / MSIX de cada versión): https://github.com/donki/TdtOnline/releases

## Cómo funciona

- **De dónde salen los canales.** De [donki/tdt-canales](https://github.com/donki/tdt-canales)
  (`canales.json`), una lista propia que `build.py` genera a partir de
  [TDTChannels](https://github.com/LaQuay/TDTChannels) (Apache 2.0; las emisiones **oficiales** de
  cada cadena) y del grupo «Spain» de [Free-TV/IPTV](https://github.com/Free-TV/IPTV), comprobada
  dirección a dirección desde España, y de la base de datos de
  [iptv-org](https://github.com/iptv-org/database) (dominio público) para los **canales del resto del
  mundo** (categorías «Mundo · …») y el **idioma de cada canal**. La aplicación se la baja **cada vez
  que arranca** (con copia para cuando no hay red) y no aloja ni reemite nada: abre lo que cada
  cadena publica.
- **Emisión en los botones** (solo tele, en Ajustes): ninguno, el del canal en el que se está (de fábrica) o todos.
  Va sin sonido y en lugar del logotipo. Con todos, el del foco va en directo y los demás se renuevan por
  turnos con su última imagen puesta, siempre por software, sin gastar el decodificador de la tele
  (`Platform/CardPreview.cs`, `Services/CardPreviews.cs`).
- **Filtro** (botón del embudo de la cabecera): tele o radio y el idioma de los canales, con su
  recuento (`LanguageFilter`). El idioma se guarda y vale para las dos; con uno elegido el botón queda
  marcado y el recuento lo dice («41 canales · Catalán»).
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
- **Parrilla.** Una fila por canal con toda la guía que hay (la de TDTChannels, unos cuatro días:
  el día delante de los programas que no son de hoy); debajo, el programa con el foco y su
  descripción. OK sobre el canal o sobre un programa lo abre. Se abre con el botón de rejilla de la
  cabecera o con el botón rojo del mando.
- **Radio.** El botón de radio de la cabecera abre las emisoras (`radio.json` de tdt-canales,
  generado desde la lista de radio de TDTChannels y comprobado desde España; si no baja, la de
  TDTChannels directamente). Misma pantalla que los canales (`RadioActivity` hereda de
  `MainActivity`), favoritos y última emisora aparte, guía de radio (`RADIO.json` de TDTChannels).
  Suena en un servicio en primer plano (`PlaybackService`, Media3 Session): notificación, pantalla de
  bloqueo, auriculares y **Android Auto**, con la biblioteca de favoritas y categorías (`MediaLibraryTree`).
- **Avisos de la parrilla**: mantener pulsado un programa que aún no ha empezado pone un aviso
  (`ProgramReminders`, `ReminderScheduler`; se reprograman al encender el dispositivo).
- **Temporizador de apagado** (15, 30, 60 o 90 minutos), **imagen en imagen**, **búsqueda por voz**,
  **número de canal** marcado con el mando y opción de empezar con el último canal visto.
- **Fuera de la app**: widget de favoritos, accesos directos del icono y fila de favoritos en la
  pantalla de inicio de Android TV (`HomeSurfaces`, `TvHomeChannel`); abren el canal con `tdtonline://play/…`.
- **La Séptima y La 7 (Murcia).** No están: La Séptima solo emite por su web y por YouTube, y La 7
  solo en su web con una dirección protegida por token. Ninguna publica emisión abierta.
- **Reproductor.** ExoPlayer (Media3) con HLS, DASH y, en la radio, aac/mp3/Icecast; sigue las
  redirecciones de https a http. Si la dirección principal de un canal falla, se prueba la
  siguiente antes de dar el aviso.
- **Una sola interfaz** para móvil y tele: categorías en pastillas y canales en rejilla; en la tele
  se navega con la cruceta del mando (foco con borde de marca), en el móvil se toca. El APK lleva el
  `LEANBACK_LAUNCHER` y el banner para el lanzador de Android TV, y declara que ni la pantalla
  táctil ni Leanback son obligatorias.
- Es **.NET para Android** sin MAUI: en una tele el foco tiene que ir de tarjeta en tarjeta y los
  controles nativos lo hacen solos.

## Google Play

`com.socratic.tdtonline` · en **producción** · dada de alta el 2026-09-13.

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
  -Track production -Status completed -SkipStoreListing -SkipStoreIcon -AssumeYes
```

La ficha (textos, icono, gráfico destacado, banner de TV y capturas de teléfono, tablet y TV)
vive en `Mobile\GooglePlayConsole\TdtOnline\` y se sube con `python _COMUN/subir_ficha.py TdtOnline`.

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
`GuidePresenter`, `SettingsPresenter`; «Acerca de» en `AboutLogic`; lo que se le pasa al
reproductor en `PlayerRequest`). Todo se prueba sin red externa
ni Android: lo que sale a la red (listas, guía, logotipos y el servicio de DMAX) va contra un
servidor local en 127.0.0.1. Estado a 2026-12-26: **325 pruebas** (todas pasan); cobertura del 2026-12-06: **100 %** del
código instrumentado salvo el constructor de Android de `UserPreferences`. Entre ellas, las de
`InlineIcons`: ningún texto, diseño ni código de la app lleva emoji (General §6.2). El banco tarda
**≈ 1 s** (≈ 4 s con el arranque de `dotnet test` y la cobertura).

```
dotnet test TdtOnline.Tests --collect:"XPlat Code Coverage"
dotnet tool restore
dotnet tool run reportgenerator -reports:"TdtOnline.Tests/TestResults/*/coverage.cobertura.xml" -targetdir:coverage -reporttypes:TextSummary
```

### En el dispositivo

`TdtOnline.DeviceTests` (xUnit, `net10.0-android36.0`, paquete `com.socratic.tdtonline.devicetests`)
enlaza el código y los recursos de la app y lo prueba en un Android de verdad (el emulador de
Android TV, `android-x86`): un `Instrumentation` propio (`TestRunner`) pasa xUnit dentro del
proceso, abre las pantallas y las maneja con la cruceta y las teclas del mando (Info, rojo,
amarillo, Menú, CANAL+/-), reproduce con ExoPlayer (la radio con un audio de silencio) y lo
comprueba todo contra un servidor local con listas, guías y logotipos inventados. 40 pruebas,
**≈ 95 s** en el emulador. Con los dos bancos juntos (`Mobile/Shared/cobertura-app.py`, General
§8.6) la app está en el **99,3 %** (2 475 de 2 492 líneas ejecutables; antes del banco del
dispositivo, 69,5 %).

```
pwsh TdtOnline.DeviceTests/ejecutar-en-dispositivo.ps1 -Serial emulator-5554 [-Filtro PlayerTests]
pwsh TdtOnline.DeviceTests/cobertura-dispositivo.ps1 -Serial emulator-5554 [-Detalle]
```

## Funcionalidades completadas (v2026.09.12.1)

- Canales favoritos con pulsación larga / tecla de mando y categoría inicial dinámica «Favoritos» (con la estrella dibujada, sin emoji desde la v2026.11.16.0).
- Guía de programación (EPG) en directo desde TDTChannels (`TV.json`), visible en tarjetas y reproductor. Desde la v2026.12.02.0 se baja de la copia de tdt-canales en GitHub Pages (`donki.github.io/tdt-canales/epg/`) y, si no contesta, de `tdtchannels.com`: en España este último deja de contestar durante los partidos de fútbol.
- CANAL+ / CANAL- (y Av Pág / Re Pág) del mando en el reproductor: canal siguiente o anterior de la lista desde la que se abrió (v2026.12.02.0).
- En la tele, arriba y abajo de la rueda del mando hacen lo mismo cuando no se ven los controles, para los mandos sin CANAL+ / CANAL-. Al cambiar sale unos segundos el rótulo con el número y el nombre del canal (v2026.12.26.6).
- Persistencia de último canal visto para reanudación rápida.
- Diálogo canónico «Acerca de» (autor Josep Solà, Socratic, licencia MIT, transparencia de emisiones abiertas).
- Ficha oficial para Google Play redactada en `Mobile/GooglePlayConsole/TdtOnline/ficha.md`.

## Pendiente

- Probar en un Android TV real o en el emulador con la cruceta del mando a distancia.
- Generar capturas de pantalla de la interfaz de Android TV para la ficha de Google Play.
