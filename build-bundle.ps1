$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

dotnet build "$Root\src\TXToolkit\TXToolkit.csproj" -c Release -p:Platform=x64
dotnet run --project "$Root\tests\TXToolkit.Tests\TXToolkit.Tests.csproj" -c Release

$Bin = Join-Path $Root 'src\TXToolkit\bin\x64\Release\net10.0-windows'
if (-not (Test-Path $Bin)) { $Bin = Join-Path $Root 'src\TXToolkit\bin\Release\net10.0-windows' }
$Dst = Join-Path $Root 'TXToolkit.bundle\Contents'
if (Test-Path $Dst) { Remove-Item -Recurse -Force $Dst }
New-Item -ItemType Directory -Force -Path "$Dst\Resources", "$Dst\runtimes\win-x64\native" | Out-Null

Copy-Item "$Bin\*.dll" "$Dst\" -Force
if (Test-Path "$Bin\TXToolkit.deps.json") { Copy-Item "$Bin\TXToolkit.deps.json" "$Dst\" -Force }
$HostDlls = @('AcCoreMgd','AcDbMgd','AcMgd','AcWindows','AdWindows','AcCui','AcDx','AcMr','AcTcMgd','Autodesk.AutoCAD.Interop','Autodesk.AutoCAD.Interop.Common')
foreach ($h in $HostDlls) {
    $p = Join-Path $Dst "$h.dll"
    if (Test-Path $p) { Remove-Item $p -Force }
}
$Wv = Join-Path $Bin 'runtimes\win-x64\native\WebView2Loader.dll'
if (Test-Path $Wv) {
    Copy-Item $Wv "$Dst\runtimes\win-x64\native\" -Force
    Copy-Item $Wv "$Dst\" -Force
}
Copy-Item "$Root\src\TXToolkit\Resources\*" "$Dst\Resources\" -Force

$Zip = Join-Path $Root 'TXToolkit.bundle.zip'
if (Test-Path $Zip) { Remove-Item $Zip -Force }
Compress-Archive -Path (Join-Path $Root 'TXToolkit.bundle') -DestinationPath $Zip
Write-Host "Built $Dst and $Zip"
