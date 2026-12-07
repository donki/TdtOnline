# TdtOnline.DeviceTests: el banco del dispositivo

Segundo banco de TDT Online (constitución General §8.6): lo que solo se ejecuta en Android —las
actividades con sus vistas y adaptadores, el foco de la cruceta, ExoPlayer, `IconText`,
`LogoLoader`, las SharedPreferences y los ganchos de `TdtApplication`— probado en un dispositivo o
un emulador de verdad, mejor el de **Android TV** (`TV_API28`). Es una app de pruebas aparte,
`com.socratic.tdtonline.devicetests`, con el código y los recursos de la app enlazados (no
copiados) y **xUnit** dentro, lanzado por una `Instrumentation` propia (`TestRunner`) con
`am instrument`: así las pruebas abren las pantallas y pulsan las teclas del mando (cruceta, atrás,
Info, rojo, amarilla, Menú, CANAL+/-) como el usuario. La cobertura la mide **coverlet.console**
(MIT, herramienta local del repo, `dotnet-tools.json`). Nada de esto se distribuye con la app.

Sin red externa: la app de pruebas levanta un servidor local (`LocalServer`) con una lista de
canales, una de radio, sus guías, un logotipo y un audio de silencio, todo inventado (General 1.6),
y la app apunta ahí (`ChannelCatalog.RadioList`, `EpgService.Sources`, las listas de Ajustes).

## Qué prueba

| Clase | Qué comprueba |
|---|---|
| `MainScreenTests` | La principal: arranque con lista, guía y logotipos; la cruceta por las pastillas (cada una se abre al posarse, abajo va a la primera tarjeta), los bordes de la rejilla, favoritos (pulsación larga y estrella), el buscador (filtrar, «Buscar», atrás), el filtro de idioma y de radio, las teclas Info/rojo/Menú y los botones de la cabecera, abrir un canal y volver con el foco en su tarjeta y el último canal, la radio y atrás, ocultar la app y una lista que no baja. |
| `PlayerTests` | El reproductor con ExoPlayer: una dirección que falla pasa a la siguiente, todas fallan, la guía del programa, favorito con la estrella y la tecla amarilla, CANAL+/CANAL-/Av Pág dando la vuelta, la lista entera sin lista, y la radio (logotipo, aviso una vez, sigue sonando con otra pantalla delante) frente a la tele (se para). |
| `OtherScreenTests` | La parrilla (favoritos delante, hora, detalle del programa, abrir canal), la guía de radio, sin guía; Ajustes (añadir con el botón y con «Hecho», quitar, volver a descargar, restaurar, recarga de la principal); «Acerca de» (versión, correo, idioma) y el idioma en la principal. |
| `PlatformTests` | `IconText`, `LogoLoader`, `SharedPreferencesStore` y el gestor global de excepciones (`TdtApplication`). |

## Cómo se lanza

```powershell
# El emulador de Android TV (ver la memoria del proyecto) o cualquier dispositivo desbloqueado
D:\dev\android-sdk\emulator\emulator.exe -avd TV_API28 -gpu auto -no-snapshot-load
# Solo las pruebas (tras dotnet build)
pwsh TdtOnline.DeviceTests/ejecutar-en-dispositivo.ps1 -Serial emulator-5554 [-Filtro T01]
# Pruebas y cobertura de toda la app con los dos bancos (script común Mobile/Shared/cobertura-app.py)
pwsh TdtOnline.DeviceTests/cobertura-dispositivo.ps1 -Serial emulator-5554 [-Detalle]
```

En un dispositivo ARM: `-RuntimeIdentifier android-arm64`. El script instala la app de pruebas, la
lanza, trae los resultados (`TestResults/`) y la **desinstala**; la app TDT Online del dispositivo,
si la hay, no se toca (es otro paquete).

Cómo sale la cobertura: `cobertura-dispositivo.ps1` compila, coverlet instrumenta el ensamblado de
`obj\...\android-x86` y lanza el script anterior, que empaqueta sin recompilar. En Android no llega
`ProcessExit`, así que `TestRunner` lee al acabar los contadores del rastreador que coverlet inyecta
y los guarda con su formato; el script los deja donde coverlet los espera y coverlet escribe el
informe cobertura, que se junta con el del banco común (`--defines ANDROID`).
