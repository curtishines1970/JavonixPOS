<#
  Builds a signed JavonixPOS release and the automatic-update feed - the same way Citadel is released.

      .\Build-Release.ps1 -Version 1.0.1 -Notes "Faster imports." `
          -SignParams "/sha1 103F2FF0C31138AEEE33EB8640C0324C8FF7E7FC /fd sha256 /tr http://ts.ssl.com /td sha256"

      .\Build-Release.ps1 -Version 1.0.2 -Notes "Important fix." -Required -SignParams "..."   # registers must install it
      .\Build-Release.ps1 -Version 1.0.3 -Notes "..." -SignParams "..." -AllPlatforms         # also Mac and Linux zips

  What it does
    1. runs the tests
    2. publishes the Windows app (version stamped into JavonixPOS.exe)
    3. signs JavonixPOS.exe and our own DLLs with your code-signing certificate (signtool, SSL.com timestamp)
    4. builds the installer with Inno Setup - the setup and the uninstaller are signed too
    5. checks the signatures (signtool verify)
    6. writes latest.json (version, url, sha256, notes, signature) signed with the Citadel signing key
       (C:\Secure\Citadel\citadel-signing-private.pem by default) - registers refuse a feed that isn't signed with it

  Result:  .\release\pos\   <- upload EVERYTHING in this folder to  <server>\updates\pos\
           Upload the installer first and latest.json last, so no register sees the new version before the file is there.

  One-time setup on this PC
    - Inno Setup 6            https://jrsoftware.org/isinfo.php
    - Windows SDK signtool    (comes with Visual Studio; or point -SignTool at signtool.exe)
    - your code-signing certificate installed (the same one you use for Javonixone and Citadel)
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notes = "",
    [switch]$Required,
    # e.g. "/sha1 <thumbprint> /fd sha256 /tr http://ts.ssl.com /td sha256". Leave empty for an UNSIGNED test build.
    [string]$SignParams = "",
    # Sign only JavonixPOS.exe (fewer eSigner signatures). By default our own JavonixPOS.*.dll files are signed too.
    [switch]$SignExesOnly,
    [string]$SignTool = "",
    [string]$KeyPath = "C:\Secure\Citadel\citadel-signing-private.pem",
    [string]$FeedBase = "https://api.javonixone.com/updates/pos",
    [switch]$AllPlatforms,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$root = $PSScriptRoot

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Use a version like 1.0.1 (three numbers)." }
if (-not (Test-Path $KeyPath)) { throw "The Citadel signing key isn't at $KeyPath. Pass -KeyPath." }

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) { $iscc = "$env:ProgramFiles\Inno Setup 6\ISCC.exe" }
if (-not (Test-Path $iscc)) { throw "Inno Setup 6 isn't installed (https://jrsoftware.org/isinfo.php)." }

function Find-SignTool {
    if ($SignTool) { if (Test-Path $SignTool) { return $SignTool } else { throw "signtool not found at $SignTool" } }
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    $found = Get-ChildItem $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
             Where-Object { $_.DirectoryName -match '\\x64$' } | Sort-Object FullName -Descending | Select-Object -First 1
    if ($found) { return $found.FullName }
    throw "signtool.exe wasn't found. Install the Windows SDK, or pass -SignTool 'C:\path\signtool.exe'."
}

$sign = [bool]$SignParams
if ($sign) { $signtool = Find-SignTool; $signArgs = $SignParams -split '\s+' | Where-Object { $_ } }

function Sign-Files([string[]]$files) {
    foreach ($f in $files) {
        & $signtool sign @signArgs $f
        if ($LASTEXITCODE -ne 0) { throw "Signing failed: $f" }
    }
}

$publish = Join-Path $root "publish\win-x64"
$out     = Join-Path $root "release\pos"
$innoOut = Join-Path $root "release\inno"
foreach ($d in @($publish, $out, $innoOut)) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
New-Item -ItemType Directory -Force -Path $out, $innoOut | Out-Null

if (-not $SkipTests) {
    Write-Host "1/6  Running tests..." -ForegroundColor Cyan
    dotnet test (Join-Path $root "tests\JavonixPOS.Tests") -c Release
    if ($LASTEXITCODE -ne 0) { throw "Tests failed." }
} else { Write-Host "1/6  Tests skipped." -ForegroundColor Yellow }

Write-Host "2/6  Publishing JavonixPOS $Version for Windows..." -ForegroundColor Cyan
$app = Join-Path $root "src\JavonixPOS.App\JavonixPOS.App.csproj"
dotnet publish $app -c Release -r win-x64 --self-contained true -o $publish `
    -p:Version=$Version -p:DebugType=none -p:DebugSymbols=false -p:PublishReadyToRun=true
if ($LASTEXITCODE -ne 0) { throw "Publishing failed." }

if ($sign) {
    Write-Host "3/6  Signing JavonixPOS.exe$(if (-not $SignExesOnly) { ' and our DLLs' })..." -ForegroundColor Cyan
    $files = @(Join-Path $publish "JavonixPOS.exe")
    if (-not $SignExesOnly) { $files += (Get-ChildItem $publish -Filter "JavonixPOS.*.dll").FullName }
    Sign-Files $files
} else {
    Write-Host "3/6  Signing is OFF (no -SignParams). Don't upload this build." -ForegroundColor Yellow
}

Write-Host "4/6  Building the installer..." -ForegroundColor Cyan
$iss = Join-Path $root "installer\JavonixPOS.iss"
# Inno replaces $q with a quote and $f with the quoted file name, so the signtool path can contain spaces.
$isccArgs = "/Q `"/DAppVersion=$Version`" `"/O$innoOut`""
if ($sign) { $isccArgs += " /DSign `"/Sjxpsign=`$q$signtool`$q sign $SignParams `$f`"" }
$isccArgs += " `"$iss`""
$p = Start-Process -FilePath $iscc -ArgumentList $isccArgs -NoNewWindow -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Inno Setup failed (exit $($p.ExitCode))." }

$setupName = "JavonixPOS-Setup-$Version.exe"
$setup = Join-Path $out $setupName
Copy-Item (Join-Path $innoOut $setupName) $setup

if ($sign) {
    Write-Host "5/6  Checking signatures..." -ForegroundColor Cyan
    foreach ($f in @($setup, (Join-Path $publish "JavonixPOS.exe"))) {
        & $signtool verify /pa /q $f
        if ($LASTEXITCODE -ne 0) { throw "Signature check failed: $f" }
    }
    $who = (Get-AuthenticodeSignature $setup).SignerCertificate.Subject
    Write-Host "     Signed by: $who" -ForegroundColor Green
} else { Write-Host "5/6  (unsigned build - skipped)" -ForegroundColor Yellow }

if ($AllPlatforms) {
    foreach ($rid in @("osx-arm64", "osx-x64", "linux-x64")) {
        Write-Host "     Publishing $rid..." -ForegroundColor Cyan
        $dir = Join-Path $root "publish\$rid"
        if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
        dotnet publish $app -c Release -r $rid --self-contained true -o $dir -p:Version=$Version -p:DebugType=none -p:DebugSymbols=false
        if ($LASTEXITCODE -ne 0) { throw "Publishing failed for $rid." }
        Compress-Archive -Path "$dir\*" -DestinationPath (Join-Path $out "JavonixPOS-$rid-$Version.zip") -Force
    }
}

Write-Host "6/6  Writing the signed update feed (latest.json)..." -ForegroundColor Cyan
$tool = Join-Path $root "tools\JavonixPOS.ReleaseTool\JavonixPOS.ReleaseTool.csproj"
$pub  = Join-Path $root "src\JavonixPOS.Infrastructure\Licensing\licensing-public.pem"
$toolArgs = @("run", "--project", $tool, "-c", "Release", "--", "manifest",
              "--installer", $setup, "--version", $Version, "--url", "$FeedBase/$setupName",
              "--key", $KeyPath, "--expect-public", $pub, "--out", (Join-Path $out "latest.json"))
if ($Notes) { $toolArgs += @("--notes", $Notes) }
if ($Required) { $toolArgs += "--mandatory" }
& dotnet @toolArgs
if ($LASTEXITCODE -ne 0) { throw "Writing latest.json failed." }

Write-Host ""
Write-Host "Done. Upload everything in:" -ForegroundColor Green
Write-Host "   $out" -ForegroundColor Green
Write-Host "to the server folder  updates\pos\  (installer first, latest.json last)." -ForegroundColor Green
Write-Host "Registers pick it up within 4 hours (or Back office -> License -> Check for updates)."
Get-ChildItem $out | Format-Table Name, @{n="MB"; e={[math]::Round($_.Length / 1MB, 1)}} -AutoSize
