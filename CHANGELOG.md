# Changelog — TDT Online

## 2026.12.26.6 (2026122606)

### Corregido
- **El foco saltaba a los botones de arriba** al bajar por la lista con el mando, cuando llegaba la guía o entraban
  canales nuevos. Ahora sigue en el mismo canal.
- **Filtro por idioma**: con el mando no se veía en qué línea se estaba. Ahora esa línea va en claro con la letra
  oscura, y el idioma elegido lleva una marca ✓.
- **La aplicación se cerraba tras un rato viendo la tele** (Play Console: 3,43 % de cierres y 0,57 % de
  «no responde», la mayoría en teles, Chromecast y proyectores). El aviso de errores del reproductor estaba en C# y
  .NET recibía con él todos los avisos de ExoPlayer: en cada refresco de la lista del canal quedaba en
  memoria una copia entera de ella. Medido con el canal 24h en el emulador de Android TV: antes la
  memoria de Java pasaba de 14 a 34 MB en 4 minutos; ahora se queda en 11,6 MB. El oyente es ahora
  `Platform/Java/PlayerErrorListener.java`, que solo avisa de los errores.
- El vídeo que se guarda por adelantado tiene un tope según la memoria del dispositivo (24 a 64 MB; antes,
  hasta unos 144 MB).

### Añadido
- **La emisión en los botones de los canales** (Ajustes, solo en la tele), sin sonido y en lugar del logotipo: en
  ninguno, en el que se está (de fábrica) o en todos. Con todos, el del foco va en directo y los demás se renuevan
  por turnos con su última imagen puesta.
- **▲ y ▼ cambian de canal** cuando no se ven los controles, para los mandos sin CANAL+ ni CANAL-. OK,
  ◄ y ► enseñan los controles. Al cambiar sale solo el rótulo del canal, sin los controles.
- **El rótulo lleva el número del canal** al cambiar en la tele, el mismo que en su tarjeta. Se queda sus 4 segundos
  aunque los controles estén acabando de irse.
- **Radio en segundo plano**: suena en un servicio con notificación, pantalla de bloqueo, botones de los
  auriculares y **Android Auto** (favoritas y categorías).
- **Avisos de la parrilla**: manteniendo pulsado un programa que aún no ha empezado, avisa cuando empiece.
- **Temporizador de apagado**: 15, 30, 60 o 90 minutos, en la tele y en la radio.
- **Imagen en imagen**, **búsqueda por voz** y elección de audio y subtítulos cuando la emisión los trae.
- **Número de canal** con las cifras del mando, el mismo que sale en su tarjeta.
- **Widget de favoritos**, accesos directos en el icono y fila de favoritos en la pantalla de inicio de Android TV.
- Opción de **empezar con el último canal visto**, como una tele al encenderla.

### English
- Live preview on the channel buttons (off, the one you are on, or all), ▲/▼ to change channel, radio in the
  background with Android Auto, programme reminders, sleep timer, picture in picture, voice search, channel
  numbers, favourites widget. Fixed: crashes after watching for a while, and focus jumping to the top buttons.

## 2026.12.13.0 (2026121300)

### Cambiado
- **Código DEX reducido con R8** (aviso de Google Play del 2026-12-10: más de 10 MB de DEX sin
  optimizar, plazo 15-2-2027): `AndroidLinkTool=r8` en Release y reglas propias en `proguard.cfg`.
  El DEX pasa de 13,4 MB a 5,7 MB. Probada en un móvil real con Android 16 (lista de canales,
  reproducir una tele en directo, parrilla, radio sonando y giro): sin cierres.

## 2026.12.06.0 — Menos cierres (logotipos y reproductor) y banco de pruebas en el dispositivo

- **Logotipos enormes**: algunas listas traen logotipos de miles de píxeles; decodificados enteros
  pasaban del límite de Android para pintar una imagen y la aplicación se cerraba al mostrar la
  tarjeta (visto en dos tabletas). Ahora se decodifican reducidos a 512 px como mucho.
- **Cierres al reproducir en algunos móviles**: el decodificador de vídeo del sistema fallaba en su
  hilo propio (modo asíncrono de MediaCodec) y cerraba la aplicación de golpe, a veces desde el
  propio arranque de .NET al recoger el error. El reproductor vuelve al modo síncrono, el de siempre.
- **Banco de pruebas en el dispositivo** (`TdtOnline.DeviceTests`): 31 pruebas que abren las
  pantallas de verdad en el emulador de Android TV, con la cruceta, las teclas del mando, el
  reproductor, la radio, la parrilla, Ajustes y «Acerca de», contra un servidor local con datos
  inventados. Con el banco común, la cobertura de toda la app pasa del 69,5 % al **99,3 %**
  (2 475 de 2 492 líneas).

## 2026.12.04.0 — Canales de todo el mundo y filtro por idioma

- **Canales de todo el mundo**: la lista pasa de 435 a más de 7.000 canales, con canales de fuera de
  España en categorías «Mundo · …» (Noticias, Deportes, Infantiles, Música, Cine y series…). Solo
  entran los que se pueden ver desde España.
- **Filtro** (botón del embudo, arriba): elige **tele o radio** y el **idioma**, con cuántos canales
  hay en cada uno. Con un idioma elegido solo se ven sus canales (también en la búsqueda y con
  CANAL+ y CANAL-), el botón queda marcado y el recuento lo dice: «41 canales · Catalán». El idioma
  vale para la tele y para la radio.

## 2026.12.03.1 — Tele o radio, de un vistazo

- **Cada ficha lleva arriba a la izquierda un icono pequeño** (como la estrella de favoritos, a la
  derecha) que dice si es un canal de tele o una emisora de radio.

## 2026.12.03.0 — Vuelven los 101TV y otras teles locales

- **101TV Sevilla, Málaga, Granada, Cádiz, Antequera, Costa del Sol y sus canales cofrades**, y
  también Lleida TV, TV Costa Brava, Penedès TV, RTV El Vendrell, BDN Badalona TV, RTV Cardedeu,
  etv y tres canales colombianos, daban error al abrirlos: su servidor (cdnmedia.tv) ahora solo
  deja ver a las teles inteligentes. El reproductor se presenta como una de ellas **solo en esos
  servidores**; los demás canales siguen igual. Probado con 101TV Sevilla en la tablet.

## 2026.12.02.0 — La parrilla, también durante el fútbol; CANAL+ y CANAL- en el mando

- **La guía ya no se queda vacía.** La guía de programación sale de TDTChannels
  (`tdtchannels.com`), que va detrás de Cloudflare; desde España los operadores cortan las IP de
  Cloudflare durante los partidos de fútbol y la parrilla se quedaba con los canales y sin ningún
  programa. Ahora la app baja primero una **copia** que [donki/tdt-canales](https://github.com/donki/tdt-canales)
  publica cada tres horas en GitHub Pages (`https://donki.github.io/tdt-canales/epg/TV.json` y
  `RADIO.json`) desde los servidores de GitHub, que no están en España; si la copia no contesta,
  va a la original. La copia va primero porque github.io no pasa por Cloudflare y contesta
  siempre, y la guía cubre varios días: tres horas de retraso no se notan, mientras que al revés
  cada carga durante el bloqueo esperaría a que venciera la conexión con la original.
- **Menos espera.** Si una fuente no contesta en **8 s** se pasa a la siguiente (antes se esperaban
  25 s y luego nada); la descarga de la guía entera tiene hasta 60 s. La copia en disco sigue de
  último recurso, y solo se guarda una guía que se ha podido leer y trae canales: una respuesta
  vacía o rota ya no borra la que había.
- **«Cargando la guía…» para siempre.** Si no llega guía de ningún sitio ni hay copia, la parrilla
  dice que ahora no hay guía en vez de seguir «cargando».
- **CANAL+ / CANAL- del mando** en el reproductor: pasan al canal siguiente o anterior de la lista
  desde la que se abrió (la categoría, Favoritos, la búsqueda o la parrilla), dando la vuelta en los
  extremos; si no hay lista (el último canal, o Android cerró la app), la de todos los canales.
  También **Av Pág / Re Pág**. Al cambiar se ve un momento el nombre del canal con su programa,
  y queda como «último canal»; al volver, el foco va a la tarjeta del último canal visto.
- **Privacidad** (Acerca de, en español e inglés): dice de dónde salen las guías.
- 284 pruebas; cobertura de toda la app 69,2 % (1 594 de 2 305 líneas; antes 67,8 %).

## 2026.12.01.0 — Radio y guía completa

- **Radio.** Botón nuevo en la cabecera (icono de radio) que abre las **emisoras de radio**
  españolas: 930 emisoras en 24 categorías (populares, musicales, deportivas, infantiles, una por
  comunidad e internacionales), con la misma pantalla que los canales: pastillas, rejilla, buscador
  («Buscar emisora…»), favoritos propios (los de la tele no se mezclan), última emisora, la cruceta
  del mando y las teclas de siempre (rojo = guía de radio, Info = «Acerca de», Menú = recargar).
  Atrás sin buscador abierto, o el botón de la tele, vuelve a los canales. En Android TV se recorre
  entera con el mando.
- **De dónde salen.** De `radio.json` de [donki/tdt-canales](https://github.com/donki/tdt-canales),
  que `build.py --probe` genera desde TDTChannels (Apache 2.0) comprobando cada dirección desde
  España; si no se puede bajar ni hay copia guardada, la app usa directamente la lista de radio de
  TDTChannels. Se aceptan aac, mp3, HLS y las emisiones Icecast/Shoutcast; webs y YouTube no.
- **Reproductor de radio.** El mismo reproductor, con el logotipo de la emisora en lugar del vídeo
  y los controles siempre a la vista. **Sigue sonando en segundo plano** (botón de inicio, otra
  aplicación o pantalla apagada) hasta que se vuelve y se pulsa atrás; se dice una vez con un aviso.
  Se calla si otra aplicación pide el audio. Sin servicio en primer plano ni notificación (nada que
  declarar en Play); permiso nuevo `WAKE_LOCK` (normal, no se pide) para que la wifi no se duerma
  con la pantalla apagada.
- **Redirecciones.** El reproductor sigue las redirecciones de https a http (muchas emisoras y algún
  canal las usan); antes ExoPlayer las cortaba y la emisión fallaba.
- **Guía completa.** La parrilla ya no corta en 12 programas: enseña **toda la guía que hay** de
  cada canal (la de TDTChannels llega a unos cuatro días, ~60 programas por canal), con el día
  delante de los programas que no son de hoy («mié 2 · 21:00 - 22:30»). Debajo, el programa que
  tiene el foco con su hora, título y **descripción**. Lo mismo para la **guía de radio** (la
  `RADIO.json` de TDTChannels, 87 emisoras con programación).
- **Lista de canales al día** (tdt-canales regenerada el 2026-12-01): 435 canales (antes 429). La
  Séptima y La 7 de la Región de Murcia **no** entran: la primera solo emite por su web y YouTube y
  la segunda solo en su web con una dirección protegida por token; ninguna publica emisión abierta.
- **Pruebas:** 254 (antes 224): la lista de radio y la de repuesto, los formatos de audio, los
  favoritos y la última emisora aparte, los textos de «emisoras», atrás en la radio, el reproductor
  que sigue sonando, la guía de varios días y su detalle, lo que se le pasa al reproductor
  (`PlayerRequest`) y los logotipos decodificados en memoria (`LogoStore`). Cobertura de toda la app
  con la medida común: **67,8 %** (1 466 de 2 162 líneas; antes 1 323 de 1 952).

#### English
- New **radio** section: 930 Spanish stations with the same screen as TV (categories, search,
  separate favorites, remote navigation), a radio guide, and playback that keeps going in the
  background until you come back and press back. The **programme guide** now shows everything
  available (about four days) with the day and the focused programme's description. Channel list
  refreshed (435 channels). 254 tests; whole-app coverage 67.8 %.

### También en esta versión: las pantallas, en presentadores sin Android (2026-11-27)

Refactorización para las pruebas (General §8.6); **no cambia nada de lo que se ve**.

- Cada actividad solo pinta y pasa los toques; su estado vive en un presentador sin Android:
  `HomePresenter` (categorías, rejilla, buscador, último canal, atrás, teclas del mando y tarjetas),
  `PlayerPresenter` (canal, favorito, guía y qué dirección probar al fallar, también la de DMAX),
  `GuidePresenter`, `SettingsPresenter` y `AboutLogic`. El foco de la cruceta y el teclado siguen en
  `MainActivity` como antes.
- El gestor global de excepciones pasa a `ErrorReporter` (registrar, avisar sin cerrar, no lanzar
  nunca) y la copia en disco y la descarga de los logotipos a `LogoStore`; `TdtApplication` y
  `LogoLoader` solo los enganchan a Android.
- El servicio de DMAX y la guía admiten otra dirección para las pruebas, que van contra un servidor
  local (127.0.0.1): token, emisión, token caducado, directo apagado y comprobación en segundo plano.
- **Pruebas:** 224 (antes 170); 100 % del código instrumentado y 67,8 % de toda la app con la medida
  común (antes 46,0 %). Lo que falta es solo el enlace con las vistas de Android.

#### English
- Refactoring only, nothing visible changes: each screen's state now lives in an Android-free
  presenter, tested without a device. 224 tests (was 170); 67.8 % of the whole app (was 46.0 %).

## 2026.11.16.0 — Fuera los emoji: iconos planos

- **Sin emoji en la interfaz** (General §6.2): la pastilla «⭐ Favoritos» pasa a ser «Favoritos» con
  una **estrella dibujada** de línea; los botones de idioma de «Acerca de» llevan la **bandera
  dibujada** (España, EE. UU.) en vez del emoji de bandera; el aviso legal, un **triángulo de aviso**
  blanco en vez de «⚠️», y la ayuda de Ajustes enseña los **mismos iconos** de los botones de
  descargar y restaurar en vez de «↻» y «↶». Los dibujos son vectoriales (`ic_star`, `ic_flag_es`,
  `ic_flag_us`, `ic_warning_w`), crecen con la letra del sistema y se ven igual en todos los
  teléfonos y teles. La pastilla sigue siendo la misma vista enfocable: la cruceta del mando la
  recorre igual que antes.
- Los textos llevan la marca `{icon:nombre}` donde va un dibujo (`Services/InlineIcons.cs`, sin
  Android) y la pantalla la cambia por el icono (`Services/IconText.cs`).
- **Pruebas:** 170 (antes 144). Ningún texto en los dos idiomas, ningún diseño y ningún código de la
  app lleva emoji; cada marca tiene su dibujo y es la misma en español e inglés; la pastilla de
  Favoritos es la única marcada con la estrella.

### English
- No emoji left in the interface: the Favorites tab, the language buttons, the legal warning and
  the Settings hint now use flat vector icons (star, flags, warning, refresh/restore) that scale with
  the system font and look the same on every phone and TV. 170 tests (was 144).

## 2026.10.02.0 — La lógica de las pantallas, fuera de las actividades

- **Cobertura de toda la app: del 46,0 al 53,0 %** (General §8.6; 144 pruebas, antes 108). Lo que
  hacían las actividades sin tocar vistas sale a clases que se prueban sin Android:
  `Services/ScreenLogic.cs` (pastillas de categoría, categoría a mantener, cruceta en la rejilla,
  atrás con el buscador, columnas, avisos, parrilla con favoritos delante y la barra de «Ahora»,
  añadir y quitar listas), `Services/StreamFailover.cs` (qué dirección probar y cuándo volver a pedir
  la de DMAX) y `Services/ErrorLog.cs` (registro de errores y límite de avisos). Las preferencias
  van sobre `IPreferenceStore` (en Android, las SharedPreferences) y se prueban con un doble en
  memoria. El usuario no ve ningún cambio.

### English
- Screen logic moved out of the activities into testable classes; preferences behind an interface.
  No visible change. 144 tests; whole-app coverage 53.0 % (was 46.0 %).

## 2026.09.30.0 — Pruebas automatizadas y dos fallos de lectura

- **Pruebas:** nuevo proyecto `TdtOnline.Tests` (xUnit) con la lógica de la app: los tres formatos de
  lista, la unión de listas, la carga sin red desde la copia guardada, la guía, la búsqueda, los
  favoritos, las listas de Ajustes, los textos es/en y la versión. La búsqueda, los favoritos y la
  validación de listas pasan a `Services/ChannelLists.cs` (mismo comportamiento) para poder probarlas.
- **M3U:** un canal con coma en el nombre («Canal 4, Madrid») salía como «Madrid»: el nombre se
  cortaba por la última coma. Ahora va tras la primera coma que sigue a los atributos.
- **Guía:** un solo programa con la hora mal escrita (en texto o con decimales) hacía perder la guía
  de todos los canales. Ahora se salta ese programa y el resto se lee.

*English:* new automated test project. M3U channel names containing a comma are no longer cut, and
a single guide entry with a malformed time no longer wipes the whole programme guide.

## 2026.09.29.0 — Letra grande y cruceta en la tele

- **Letra grande del sistema (145 %):** la cabecera ya no parte palabras («TDT Onli / ne», «Last
  watch / ed: …»). El título va en una línea con los botones y encoge la letra si no cabe; debajo,
  el último canal (recortado con «…») y el recuento de canales. Además: la pantalla principal, la
  parrilla y «Acerca de» vuelven a tener margen a los lados (el logo iba pegado al borde); las filas
  de la parrilla crecen con la letra y el título del programa ya no sale cortado; en «Acerca de» el
  correo cabe en una línea y los botones de idioma no se cortan.
- **Idioma:** al cambiarlo en «Acerca de» y volver, el buscador y el recuento también cambian.
- **Mando de la tele:** la fila de categorías se recorre con la cruceta sin que el foco salte solo a
  la rejilla; abajo desde cualquier categoría va a las tarjetas; en los bordes de la rejilla el
  foco ya no se escapa a otra categoría, y arriba desde la primera fila vuelve a la categoría que se
  está viendo. El «último canal» muestra el foco.

*English:* with the system's large font (145 %) the header no longer splits words: the title stays
on one line and shrinks if needed, and the last watched channel and the channel count go on the
line below. Side margins are back, TV guide rows grow with the font, the About e-mail and language
buttons are no longer cut. Changing the language now also updates the search box and the count.
On the TV remote, the category row can be walked with the D-pad, down from any category goes to the
channel cards, and focus no longer escapes the grid into another category.

## 2026.09.28.0 — Errores que no cierran y botón de atrás

- **Gestor global de excepciones** (constitución general 6.12): un error inesperado ya no cierra la
  aplicación. Se registra con su traza (logcat y `files/errors.log`), sale un aviso breve en el
  idioma elegido («Algo ha fallado. Queda registrado.») y se sigue. Ganchos
  en una clase `Application` propia (`TdtApplication`): `AndroidEnvironment.UnhandledExceptionRaiser`,
  `AppDomain.UnhandledException` y `TaskScheduler.UnobservedTaskException`.
- **Botón de atrás** (constitución mobile 7), igual con el gesto, el botón del móvil y el del mando:
  reproductor, parrilla, ajustes y acerca de vuelven a la lista; en la lista, si el buscador tiene
  texto o foco, primero se cierra; si no, la aplicación se oculta (`MoveTaskToBack`) sin cerrarse.
  `android:enableOnBackInvokedCallback="false"` para que Android 16 (targetSdk 36) no se salte la
  lógica con el «atrás predictivo».

*English:* unexpected errors no longer close the app: they are logged with their stack trace and a
short notice is shown in the user's language. The back button (gesture, phone button or TV remote)
goes from the player, guide, settings and about screens back to the list; on the list it first
clears the search and otherwise hides the app instead of closing it.

## 2026.09.13.2 — Parrilla al instante y foco al volver del reproductor

- **Parrilla:** se abre con la guía ya puesta. Cada pantalla creaba su propia guía y volvía a leer
  y analizar los 3,7 MB; en la tele Xiaomi la parrilla decía «no hay guía» durante un minuto largo.
  Ahora la guía es una sola para toda la aplicación, y mientras carga dice «Cargando la guía…».
- **Foco:** al volver del reproductor, el foco vuelve a la tarjeta del canal que se estaba viendo,
  en vez de irse a la primera de la rejilla.

## 2026.09.13.0 — Ya no se cierra al moverse con el mando

- **Corregido:** al pasar la cruceta por las categorías la aplicación se cerraba
  (`IllegalStateException: Cannot call this method while RecyclerView is computing a layout or
  scrolling`): la categoría se abría dentro del propio cambio de foco, en mitad del pase de layout
  de la lista, y avisar de cambios ahí está prohibido. Ahora se abre en el siguiente ciclo. Visto
  en la tele Xiaomi y reproducido en el emulador de Android TV.

## 2026.09.12.4 — Lista propia en GitHub y ajustes

- **Lista propia:** los canales se descargan cada vez que arranca la app de
  [donki/tdt-canales](https://github.com/donki/tdt-canales) (`canales.json`), generada con
  `build.py` a partir de TDTChannels y de Free-TV ya comprobada. La comprobación de direcciones
  deja de hacerse en el dispositivo; solo queda la del directo de DMAX.
- **Ajustes** (rueda dentada en la cabecera): listas de canales con «+» para añadir direcciones
  (JSON de tdt-canales, JSON de TDTChannels o M3U/M3U8; se reconocen por el contenido), papelera
  para quitarlas, ↻ para volver a descargarlas ahora y ↶ para restaurar la lista por defecto. La
  primera lista manda en el orden; las demás añaden canales y emisiones de repuesto.
- Si una lista no baja y no hay copia, se avisa y se sigue con las demás.

## 2026.09.12.3 — Parrilla de programación

- **Parrilla** (botón de rejilla en la cabecera, o el botón rojo del mando): una fila por canal con
  el programa en curso (con barra de progreso) y los siguientes; favoritos delante. Con la cruceta
  se baja de canal en canal y se recorre cada fila; OK sobre el canal o sobre un programa lo abre.
- Probado en un emulador de Android TV (API 28, 1080p) además de la tablet.

## 2026.09.12.2 — Todos, buscador, Free-TV

- **Grupo «Todos»:** todos los canales en una sola rejilla, después de Favoritos.
- **Buscador:** filtra por nombre entre todos los canales, sin acentos ni mayúsculas; con el mando,
  «Buscar» en el teclado cierra el teclado y pasa el foco a los resultados.
- **Favoritos siempre visible:** el grupo sale aunque esté vacío, con una nota de cómo se llena; la
  estrella de cada tarjeta se ve siempre (apagada o encendida) y se toca para marcar.
- **Segunda lista, Free-TV/IPTV:** se toma su grupo «Spain» y se mezcla con TDTChannels (las
  direcciones oficiales van primero). Antes de entrar, cada dirección se comprueba en segundo plano
  y solo se enseñan las que responden: la lista trae muchas muertas o que exigen sesión. Aporta
  Paramount Network, Negocios, 3/24, TVE Internacional… y repuestos para otros canales.
- **DMAX por su propio servicio:** su web no publica dirección fija; la pide a la plataforma de la
  cadena (dos peticiones públicas, sin cuenta, sin DRM) y la app hace lo mismo al ir a verlo
  (`SonicLive`). Solo aparece si la comprobación de arranque ve el directo encendido: en septiembre
  de 2026 la cadena lo tiene apagado en la web (la lista maestra contesta, los vídeos dan 404),
  así que hoy no sale; saldrá solo cuando lo enciendan.
- **Lo que no hay:** Antena 3, laSexta, Neox, Nova, Mega, Telecinco, Cuatro, FDF, Energy, Divinity,
  Be Mad y Boing no publican emisión abierta en ninguna lista; solo se ven en sus propias
  plataformas (Atresplayer, Mitele), con registro y DRM. No se pueden ofrecer.

## 2026.09.12.1 — Favoritos, Guía EPG, Último canal y Acerca de

- **Canales favoritos:** posibilidad de marcar/desmarcar canales (con pulsación larga en tarjeta/mando o desde el reproductor con tecla de favoritos) y categoría dinámica inicial «⭐ Favoritos».
- **Guía de programación (EPG):** integración con el servicio EPG de TDTChannels (`TV.json`), mostrando el programa en emisión actual tanto en las tarjetas de canal como en el reproductor a pantalla completa con rango horario y descripción.
- **Persistencia de último canal:** recuerda el canal reproducido previamente y permite reanudarlo directamente desde la cabecera.
- **Pantalla «Acerca de» canónica:** diálogo sOCratic adaptado para móvil y Android TV accesible mediante botón en cabecera o tecla `Info` del mando, con versión, autor Josep Solà (`jsoladelarosa@gmail.com`), licencia MIT y aviso de privacidad y emisiones abiertas.
- **Ficha de Play Store y aclaración de catálogo:** redactada la ficha oficial en `GooglePlayConsole/TdtOnline/ficha.md` con política de transparencia sobre canales abiertos (exclusión de plataformas con DRM cerrado).

## 2026.09.11.1 — Primera versión

- Lista de canales de TDTChannels (Apache 2.0) por categorías, con logotipos y caché de un día.
- Reproducción en directo con ExoPlayer (Media3, HLS), con paso automático a la siguiente
  dirección si la principal falla.
- Misma interfaz para móvil, tablet y Android TV (foco con la cruceta, `LEANBACK_LAUNCHER`,
  banner).
