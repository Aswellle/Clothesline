# Build the distributable Clothesline installer.
#
# Steps: publish the app self-contained to artifacts/installer/payload,
# optionally sign Clothesline.App.exe, compile installer/Clothesline.iss with
# Inno Setup, then optionally sign the setup executable.
#
# Examples:
#   powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
#   ... -SkipPublish            reuse the existing payload (fast iteration)
#   ... -NoSign                 build unsigned
#   ... -Thumbprint <thumb>     sign with a certificate from CurrentUser\My
#   ... -PfxPath <pfx> -PfxPassword <pw>   sign with a PFX (CI)
#
# Signing defaults to the newest "Clothesline" code-signing certificate in
# CurrentUser\My when one exists (see new-dev-cert.ps1).

[CmdletBinding()]
param(
    [switch]$SkipPublish,
    [switch]$NoSign,
    [string]$Thumbprint = $env:CLOTHESLINE_SIGN_THUMBPRINT,
    [string]$PfxPath = $env:CLOTHESLINE_SIGN_PFX,
    [string]$PfxPassword = $env:CLOTHESLINE_SIGN_PFX_PASSWORD,
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$payload = Join-Path $repo "artifacts\installer\payload"

$setupDir = Join-Path $repo "artifacts\installer"

function Write-Step([string]$message) {
    Write-Host ""
    Write-Host "== $message" -ForegroundColor Cyan
}

function Stop-RunningApp {
    Get-Process Clothesline.App -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
}

function Find-Dotnet {
    if ($env:CLOTHESLINE_DOTNET -and (Test-Path $env:CLOTHESLINE_DOTNET)) {
        return $env:CLOTHESLINE_DOTNET
    }
    $local = Join-Path (Split-Path $repo -Parent) "tools\dotnet-sdk\dotnet.exe"
    if (Test-Path $local) { return $local }
    return "dotnet"
}

function Find-SignTool {
    $kits = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (-not (Test-Path $kits)) { return $null }
    Get-ChildItem $kits -Directory |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\signtool.exe" } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
}

function Find-Iscc {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return $candidate }
    }
    return $null
}

function Resolve-SigningCert {
    if ($NoSign) { return $null }
    if ($PfxPath) {
        # PowerShell drops empty-string arguments for native commands, so a
        # missing password would shift every signtool argument by one and
        # report a misleading signing failure. Fail here with the real cause.
        if ([string]::IsNullOrEmpty($PfxPassword)) {
            throw "PfxPath requires a password: pass -PfxPassword or set CLOTHESLINE_SIGN_PFX_PASSWORD."
        }
        return @{ Kind = "pfx"; Pfx = $PfxPath; Password = $PfxPassword }
    }
    if (-not $Thumbprint) {
        $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
            Where-Object { $_.Subject -like "*Clothesline*" } |
            Sort-Object NotAfter -Descending |
            Select-Object -First 1
        if ($cert) { $Thumbprint = $cert.Thumbprint }
    }
    if ($Thumbprint) {
        return @{ Kind = "store"; Thumbprint = $Thumbprint }
    }
    return $null
}

function Invoke-Sign([string]$file, $signing) {
    if ($null -eq $signing) { return }
    $signTool = Find-SignTool
    if (-not $signTool) { throw "signtool.exe not found under Windows Kits\10\bin." }

    $common = @("sign", "/fd", "SHA256")
    if ($signing.Kind -eq "pfx") {
        $common += @("/f", $signing.Pfx, "/p", $signing.Password)
    } else {
        $common += @("/sha1", $signing.Thumbprint)
    }

    $withTimestamp = $common + @("/tr", $TimestampUrl, "/td", "SHA256", $file)
    & $signTool @withTimestamp | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Timestamping failed; signing without a timestamp." -ForegroundColor Yellow
        $plain = $common + @($file)
        & $signTool @plain | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $file (exit $LASTEXITCODE)." }
    }
    Write-Host "signed: $file"
}

function Show-Signature([string]$file) {
    if (-not (Test-Path $file)) { return }
    $sig = Get-AuthenticodeSignature $file
    $subject = if ($sig.SignerCertificate) { $sig.SignerCertificate.Subject } else { "(none)" }
    Write-Host ("signature: {0}  status={1}" -f $subject, $sig.Status)
}

# The product version has one source: Directory.Build.props at the repo root.
# The installer name and the ISCC define both follow it, so a version bump
# cannot leave a stale setup being signed and reported as the new build.
$propsFile = Join-Path $repo "Directory.Build.props"
$versionMatch = Select-String -Path $propsFile -Pattern '<Version>\s*([^<]+)\s*</Version>' | Select-Object -First 1
if (-not $versionMatch) { throw "No <Version> in $propsFile." }
$appVersion = $versionMatch.Matches[0].Groups[1].Value.Trim()
Write-Step "Product version $appVersion"

$dotnet = Find-Dotnet
$iscc = Find-Iscc
if (-not $iscc) { throw "Inno Setup 6 (ISCC.exe) not found." }
$signing = Resolve-SigningCert
if ($signing) {
    Write-Step "Signing enabled ($($signing.Kind))"
} else {
    Write-Step "Signing disabled (no certificate configured)"
}

if (-not $SkipPublish) {
    Write-Step "Publishing payload"
    Stop-RunningApp
    if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $payload | Out-Null
    & $dotnet publish (Join-Path $repo "src\Clothesline.App\Clothesline.App.csproj") `
        -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o $payload
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }
} else {
    Write-Step "Reusing existing payload"
    if (-not (Test-Path (Join-Path $payload "Clothesline.App.exe"))) {
        throw "Payload missing; run without -SkipPublish first."
    }
}

Write-Step "Trimming unused OCR models"
& (Join-Path $PSScriptRoot "trim-ocr-models.ps1") -Directory $payload

$appExe = Join-Path $payload "Clothesline.App.exe"
Invoke-Sign $appExe $signing
Show-Signature $appExe

Write-Step "Compiling installer"
New-Item -ItemType Directory -Force -Path $setupDir | Out-Null
& $iscc "/DMyAppVersion=$appVersion" (Join-Path $repo "installer\Clothesline.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compile failed (exit $LASTEXITCODE)." }

$setup = Join-Path $setupDir "Clothesline-$appVersion-setup.exe"
if (-not (Test-Path $setup)) { throw "Setup executable was not produced at $setup." }
Invoke-Sign $setup $signing
Show-Signature $setup

$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
$size = (Get-Item $setup).Length
Write-Step "Result"
Write-Host ("setup: {0}" -f $setup)
Write-Host ("size:  {0:N0} bytes ({1:N1} MB)" -f $size, ($size / 1MB))
Write-Host ("sha256: {0}" -f $hash)
