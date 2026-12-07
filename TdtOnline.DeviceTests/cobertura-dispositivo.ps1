# Cobertura de toda la app con los dos bancos (General 8.6): el de net10.0 (TdtOnline.Tests) y el
# del dispositivo (este), juntados por el script comun Mobile/Shared/cobertura-app.py.
#
#   pwsh TdtOnline.DeviceTests/cobertura-dispositivo.ps1 -Serial emulator-5554 [-Detalle] [-SinBancoComun]
#
# El del dispositivo: se compila el APK de pruebas, coverlet.console (MIT, herramienta local del
# repo) instrumenta su ensamblado en obj (donde lo recoge el empaquetado de Android) y lanza
# ejecutar-en-dispositivo.ps1, que empaqueta sin recompilar, pasa el banco en el dispositivo y deja
# los aciertos donde coverlet los espera. coverlet escribe el informe cobertura y restaura el
# ensamblado sin instrumentar. Por defecto en el emulador de Android TV (android-x86).
param(
    [Parameter(Mandatory)] [string]$Serial,
    [string]$RuntimeIdentifier = 'android-x86',
    [switch]$Detalle,
    [switch]$SinBancoComun
)

$ErrorActionPreference = 'Stop'
$bench = $PSScriptRoot
$repo = Split-Path $bench
$results = Join-Path $bench 'TestResults'
if (Test-Path $results) { Remove-Item $results -Recurse -Force }
New-Item -ItemType Directory -Force $results | Out-Null

dotnet build (Join-Path $bench 'TdtOnline.DeviceTests.csproj') -p:RuntimeIdentifier=$RuntimeIdentifier -m:1 -nodeReuse:false -p:UseSharedCompilation=false -v:q -nologo | Out-Host
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$dll = Get-ChildItem (Join-Path $bench "obj\Debug\net10.0-android36.0\$RuntimeIdentifier") -Filter 'TdtOnline.DeviceTests.dll' | Select-Object -First 1
$report = Join-Path $results 'coverage.android.cobertura.xml'
$runner = Join-Path $bench 'ejecutar-en-dispositivo.ps1'

Push-Location $repo
try {
    dotnet tool restore | Out-Null
    dotnet coverlet $dll.FullName --include-test-assembly --include '[TdtOnline.DeviceTests]*' `
        --exclude-by-file '**/TdtOnline.DeviceTests/*.cs' --exclude-by-file '**/obj/**/*.cs' `
        --exclude-by-attribute GeneratedCodeAttribute --exclude-by-attribute CompilerGeneratedAttribute `
        --target pwsh --targetargs "-NoProfile -File `"$runner`" -Serial $Serial -RuntimeIdentifier $RuntimeIdentifier -Results `"$results`"" `
        --format cobertura --output $report | Out-Host
    $code = $LASTEXITCODE
} finally { Pop-Location }

$reports = @('--report', $report, '--defines', 'ANDROID')
if (-not $SinBancoComun) {
    # El banco comun; su informe se junta con el del dispositivo.
    $commonResults = Join-Path $repo 'TdtOnline.Tests\TestResults'
    if (Test-Path $commonResults) { Remove-Item $commonResults -Recurse -Force }
    dotnet test (Join-Path $repo 'TdtOnline.Tests') --collect:"XPlat Code Coverage" -nologo | Out-Host
    $common = Get-ChildItem $commonResults -Recurse -Filter coverage.cobertura.xml | Select-Object -First 1
    $reports = @('--report', $common.FullName, '--defines', '') + $reports
}

$pyArgs = @('--app', $repo, '--excluir', 'TdtOnline.Tests', '--excluir', 'TdtOnline.DeviceTests') + $reports
if ($Detalle) { $pyArgs += '--detalle' }
python (Join-Path $repo '..\Shared\cobertura-app.py') @pyArgs
exit $code
