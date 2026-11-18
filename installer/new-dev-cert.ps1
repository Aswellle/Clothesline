# Create a self-signed code-signing certificate for local installer builds.
#
# The certificate lives in CurrentUser\My (subject CN=Clothesline) and is also
# exported as a PFX under artifacts/signing for CI use. It is NOT a publicly
# trusted certificate: the signature is cryptographically valid, but Windows
# SmartScreen will still show "Unknown publisher" until the certificate (or a
# CA-issued replacement) is trusted locally, or a commercial code-signing
# certificate is used instead.
#
# For public distribution, obtain an OV/EV code-signing certificate and pass
# its thumbprint (or PFX) to build-installer.ps1; no script change is needed.

[CmdletBinding()]
param(
    [string]$Subject = "CN=Clothesline, O=Clothesline contributors",
    [int]$Years = 5,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$outDir = Join-Path $repo "artifacts\signing"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$existing = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
    Where-Object { $_.Subject -eq $Subject } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1
if ($existing -and -not $Force) {
    Write-Host ("Using existing certificate: {0}" -f $existing.Thumbprint)
    $cert = $existing
} else {
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $Subject `
        -KeyUsage DigitalSignature `
        -FriendlyName "Clothesline installer signing (self-signed)" `
        -CertStoreLocation Cert:\CurrentUser\My `
        -NotAfter (Get-Date).AddYears($Years) `
        -KeyExportPolicy Exportable
    Write-Host ("Created certificate: {0}" -f $cert.Thumbprint)
}

$pfxPath = Join-Path $outDir "clothesline-dev.pfx"
$passwordFile = Join-Path $outDir "clothesline-dev.password.txt"
if (-not (Test-Path $passwordFile)) {
    $bytes = New-Object byte[] 24
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    [Convert]::ToBase64String($bytes) | Set-Content -Path $passwordFile -NoNewline -Encoding ascii
}
$plain = Get-Content $passwordFile -Raw
$secure = ConvertTo-SecureString -String $plain -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $secure | Out-Null
$cerPath = Join-Path $outDir "clothesline-dev.cer"
Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null

Write-Host ""
Write-Host ("thumbprint: {0}" -f $cert.Thumbprint)
Write-Host ("pfx:        {0}" -f $pfxPath)
Write-Host ("cer:        {0}" -f $cerPath)
Write-Host ("password:   {0}" -f $passwordFile)
Write-Host ""
Write-Host "The certificate is not trusted by Windows yet. Local trust (optional,"
Write-Host "for testing the SmartScreen experience) can be added with:"
Write-Host ('  Import-Certificate -FilePath "{0}" -CertStoreLocation Cert:\CurrentUser\TrustedPublisher' -f $cerPath)
Write-Host "A publicly trusted OV/EV certificate is required for distribution"
Write-Host "without an unknown-publisher warning."
