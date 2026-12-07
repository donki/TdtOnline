# Empaqueta, instala y pasa el banco del dispositivo (lo llama cobertura-dispositivo.ps1 como
# «target» de coverlet.console, con el ensamblado ya instrumentado). Se puede lanzar solo para pasar
# las pruebas sin cobertura.
#
#   pwsh TdtOnline.DeviceTests/ejecutar-en-dispositivo.ps1 -Serial emulator-5554 [-Results <carpeta>] [-Filtro T01]
#
# 1. Empaqueta el APK sin recompilar (para no pisar el ensamblado instrumentado) y lo instala.
# 2. Lo lanza con «am instrument -w»: la Instrumentation (TestRunner) pasa las pruebas con xUnit
#    dentro de la app, abriendo las pantallas y pulsando las teclas del mando, contra un servidor
#    local dentro de la propia app (sin red externa).
# 3. Trae resultados.txt, fin.txt y los aciertos de coverlet (que deja donde coverlet.console los
#    espera) y desinstala la app de pruebas. La app TDT Online del dispositivo no se toca: es otro paquete.
param(
    [Parameter(Mandatory)] [string]$Serial,
    [string]$Results = (Join-Path $PSScriptRoot 'TestResults'),
    [string]$RuntimeIdentifier = 'android-x86',
    [string]$Filtro = '',
    [int]$TimeoutMinutes = 20,
    [switch]$NoPackage
)

$ErrorActionPreference = 'Stop'
$adb = Join-Path ($env:ANDROID_HOME ?? 'D:\dev\android-sdk') 'platform-tools\adb.exe'
$package = 'com.socratic.tdtonline.devicetests'
$project = Join-Path $PSScriptRoot 'TdtOnline.DeviceTests.csproj'
New-Item -ItemType Directory -Force $Results | Out-Null

function Invoke-Adb { & $adb -s $Serial @args }

if ((Invoke-Adb shell dumpsys window) -match 'isKeyguardShowing=true|mShowingLockscreen=true') {
    throw "El dispositivo $Serial esta bloqueado: hay que desbloquearlo a mano."
}

# --- 1. Paquete e instalacion
if (-not $NoPackage) {
    # Sin compilar: el ensamblado ya esta (instrumentado, si se viene de coverlet) en obj y bin.
    dotnet build $project -t:SignAndroidPackage --no-restore -p:RuntimeIdentifier=$RuntimeIdentifier -m:1 -nodeReuse:false -p:UseSharedCompilation=false -v:q -nologo | Out-Host
    if ($LASTEXITCODE) { throw 'No se ha podido empaquetar el APK de pruebas.' }
}
$apk = Get-ChildItem (Join-Path $PSScriptRoot "bin\Debug\net10.0-android36.0\$RuntimeIdentifier") -Filter "$package-Signed.apk" | Select-Object -First 1
Invoke-Adb uninstall $package 2>$null | Out-Null
Invoke-Adb install -r -g $apk.FullName | Out-Host
if ($LASTEXITCODE) { throw "No se ha podido instalar $($apk.FullName)." }

# --- 2. Pruebas
Invoke-Adb logcat -c
Invoke-Adb shell svc power stayon true | Out-Null
Invoke-Adb shell input keyevent KEYCODE_WAKEUP | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$extra = if ($Filtro) { @('-e', 'filtro', $Filtro) } else { @() }
$job = Start-Job -ScriptBlock {
    param($adb, $serial, $package, $extra)
    & $adb -s $serial shell am instrument -w @extra "$package/tdtonline.devicetests.TestRunner"
} -ArgumentList $adb, $Serial, $package, $extra
if (-not (Wait-Job $job -Timeout ($TimeoutMinutes * 60))) {
    Stop-Job $job
    Invoke-Adb logcat -d | Set-Content (Join-Path $Results 'logcat.txt')
    throw "El banco no ha terminado en $TimeoutMinutes minutos (logcat en $Results)."
}
Receive-Job $job | Out-Host
$watch.Stop()
Invoke-Adb logcat -d | Set-Content (Join-Path $Results 'logcat.txt')

# --- 3. Resultados
$remote = 'files/resultados'
foreach ($name in 'fin.txt', 'resultados.txt', 'hits-path.txt') {
    Invoke-Adb shell "run-as $package cat $remote/$name 2>/dev/null" | Set-Content (Join-Path $Results $name)
}

$hitsPath = (Get-Content (Join-Path $Results 'hits-path.txt') -Raw -ErrorAction SilentlyContinue)?.Trim()
if ($hitsPath) {
    # Binario: por exec-out para que no lo toque la consola.
    $psi = [Diagnostics.ProcessStartInfo]::new($adb, "-s $Serial exec-out run-as $package cat $remote/hits.bin")
    $psi.RedirectStandardOutput = $true
    $psi.UseShellExecute = $false
    $p = [Diagnostics.Process]::Start($psi)
    $buffer = [IO.MemoryStream]::new()
    $p.StandardOutput.BaseStream.CopyTo($buffer)
    $p.WaitForExit()
    [IO.File]::WriteAllBytes($hitsPath, $buffer.ToArray())
    "Aciertos de coverlet: {0:N0} bytes en {1}" -f $buffer.Length, $hitsPath
}

Invoke-Adb uninstall $package | Out-Null
Invoke-Adb shell svc power stayon false | Out-Null
"Tiempo del banco en el dispositivo: {0:N1} s" -f $watch.Elapsed.TotalSeconds
Get-Content (Join-Path $Results 'fin.txt')
if ((Get-Content (Join-Path $Results 'fin.txt') -TotalCount 1) -notmatch 'falladas=0 ') { exit 1 }
exit 0
