param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PackageTools.ps1')
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root "bin\$Configuration\net8.0-windows10.0.19041.0"
$work = Join-Path $root 'obj\identity\development'
$source = Join-Path $work 'package'
$msix = Join-Path $work 'GetSMSCode.msix'
$publicCert = Join-Path $work 'Development.cer'
$makeAppx = Find-WindowsSdkTool 'makeappx.exe'
$signTool = Find-WindowsSdkTool 'signtool.exe'

dotnet build (Join-Path $root 'GetSMSCode.csproj') -c $Configuration
if ($LASTEXITCODE) { throw 'Build failed. Exit the development tray app before rebuilding.' }
Write-PackageAssets (Join-Path $root 'GetSMSCode.ico') (Join-Path $source 'Assets')
Copy-Item -LiteralPath (Join-Path $root 'AppxManifest.xml') -Destination $source -Force
& $makeAppx pack /o /d $source /nv /p $msix
if ($LASTEXITCODE) { throw 'Development identity packaging failed.' }

$label = 'GetSMSCode local development (store key)'
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq 'CN=GetSMSCode' -and $_.FriendlyName -eq $label -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=GetSMSCode' -FriendlyName $label -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy NonExportable
}
& $signTool sign /fd SHA256 /s My /sha1 $cert.Thumbprint $msix
if ($LASTEXITCODE) { throw 'Development package signing failed.' }

if (-not (Test-Path "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)")) {
    Export-Certificate -Cert $cert -FilePath $publicCert -Force | Out-Null
    $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "Trust the development certificate once in an elevated PowerShell, then rerun this script: Import-Certificate -FilePath '$publicCert' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
    }
    Import-Certificate -FilePath $publicCert -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
}

$old = Get-AppxPackage -Name GetSMSCode | Where-Object { $_.Publisher -eq 'CN=GetSMSCode' }
if ($old) { Remove-AppxPackage -Package $old.PackageFullName }
Add-AppxPackage -Path $msix -ExternalLocation $output
Write-Host "Development identity registered for $output\GetSMSCode.exe"
