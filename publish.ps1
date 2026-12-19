# Builds JavonixPOS for every platform and the Windows installer.
#   .\publish.ps1                  # all platforms + installer
#   .\publish.ps1 -Only win-x64    # just Windows
param([string]$Only = "")

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$app  = Join-Path $root "src\JavonixPOS.App\JavonixPOS.App.csproj"
$rids = @("win-x64", "osx-arm64", "osx-x64", "linux-x64")
if ($Only) { $rids = @($Only) }

dotnet test (Join-Path $root "tests\JavonixPOS.Tests") -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

foreach ($rid in $rids) {
    $out = Join-Path $root "publish\$rid"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    dotnet publish $app -c Release -r $rid --self-contained true -o $out -p:DebugType=none -p:PublishReadyToRun=true
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $rid." }
    if ($rid -ne "win-x64") {
        Compress-Archive -Path "$out\*" -DestinationPath (Join-Path $root "publish\JavonixPOS-$rid.zip") -Force
    }
}

if ($rids -contains "win-x64") {
    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $iscc) {
        & $iscc (Join-Path $root "installer\JavonixPOS.iss")
        Write-Host "Installer: installer\Output\JavonixPOS-Setup.exe"
    } else {
        Write-Warning "Inno Setup 6 isn't installed (https://jrsoftware.org/isinfo.php); skipped the installer."
    }
}
