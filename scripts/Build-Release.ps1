param(
    [Parameter(Mandatory)][ValidatePattern('^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')][string]$Version,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SigningThumbprint,
    [ValidatePattern('^[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+$')][string]$Repository = 'EvanStrange27/GetSMSCode',
    [uri]$TimestampServer
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PackageTools.ps1')
$root = Split-Path -Parent $PSScriptRoot
$manifest = [xml](Get-Content -Raw -LiteralPath (Join-Path $root 'packaging\AppxManifest.xml'))
$identity = $manifest.Package.Identity
$msixVersion = [version]"$Version.0"
if ($msixVersion.Major -lt 1 -or ($msixVersion.ToString().Split('.') | Where-Object { [int]$_ -gt 65535 })) {
    throw 'MSIX requires a positive major version and components no greater than 65535.'
}
$identity.Version = $msixVersion.ToString()
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$SigningThumbprint"
if (-not $cert.HasPrivateKey -or $cert.Subject -cne $identity.Publisher -or
    $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date)) {
    throw "Select a current signing certificate with a private key for $($identity.Publisher)."
}
$makeAppx = Find-WindowsSdkTool 'makeappx.exe'
$signTool = Find-WindowsSdkTool 'signtool.exe'
$releaseRoot = Join-Path $root 'artifacts'
$output = Join-Path $releaseRoot "v$Version"
if (Test-Path -LiteralPath $output) { throw "Release directory already exists: $output" }
$scratchRoot = Join-Path $root 'obj\public-release'
$work = Join-Path $scratchRoot ([guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'package'
$assets = Join-Path $work 'delivery'
$built = Join-Path $work 'publish'
$packageName = 'GetSMSCode-x64.msix'

try {
    [IO.Directory]::CreateDirectory($assets) | Out-Null
    [IO.Directory]::CreateDirectory($payload) | Out-Null
    $properties = @('-p:ReleasePackage=true', "-p:Version=$Version", '-p:DebugType=None', '-p:DebugSymbols=false',
                    '-p:IncludeSourceRevisionInInformationalVersion=false', '-p:PublishDocumentationFiles=false')
    dotnet publish (Join-Path $root 'GetSMSCode.csproj') -c Release -r win-x64 --self-contained false -o $built @properties
    if ($LASTEXITCODE) { throw 'Release build failed.' }
    $files = @('GetSMSCode.exe', 'GetSMSCode.dll', 'GetSMSCode.deps.json', 'GetSMSCode.runtimeconfig.json',
               'Microsoft.Windows.SDK.NET.dll', 'WinRT.Runtime.dll')
    foreach ($file in $files) {
        Copy-Item -LiteralPath (Join-Path $built $file) -Destination $payload
    }
    $test = Start-Process -FilePath (Join-Path $payload 'GetSMSCode.exe') -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
    if ($test.ExitCode -ne 0) { throw "Packaged executable self-test failed ($($test.ExitCode))." }

    Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $payload
    Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination $payload -Recurse
    Write-PackageAssets (Join-Path $root 'GetSMSCode.ico') (Join-Path $payload 'Assets')
    $manifest.Save((Join-Path $payload 'AppxManifest.xml'))
    $package = Join-Path $assets $packageName
    & $makeAppx pack /d $payload /p $package
    if ($LASTEXITCODE) { throw 'MSIX packaging or manifest validation failed.' }
    $timestamp = @()
    if ($TimestampServer) { $timestamp = @('/tr', $TimestampServer.AbsoluteUri, '/td', 'SHA256') }
    & $signTool sign /fd SHA256 /s My /sha1 $cert.Thumbprint @timestamp $package
    if ($LASTEXITCODE) { throw 'MSIX signing failed.' }
    Export-Certificate -Cert $cert -FilePath (Join-Path $assets 'GetSMSCode.cer') | Out-Null

    $releases = "https://github.com/$Repository/releases"
    $feed = [xml]@"
<AppInstaller xmlns="http://schemas.microsoft.com/appx/appinstaller/2018" Version="$msixVersion" Uri="$releases/latest/download/GetSMSCode.appinstaller">
  <MainPackage Name="$($identity.Name)" Publisher="$($identity.Publisher)" Version="$msixVersion" ProcessorArchitecture="$($identity.ProcessorArchitecture)" Uri="$releases/download/v$Version/$packageName" />
  <UpdateSettings>
    <OnLaunch HoursBetweenUpdateChecks="0" />
    <AutomaticBackgroundTask />
  </UpdateSettings>
</AppInstaller>
"@
    $feed.Save((Join-Path $assets 'GetSMSCode.appinstaller'))
    $checksums = Get-ChildItem -LiteralPath $assets -File | Sort-Object Name | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name
    }
    [IO.File]::WriteAllLines((Join-Path $assets 'SHA256SUMS.txt'), [string[]]$checksums, [Text.Encoding]::ASCII)
    [IO.Directory]::CreateDirectory($releaseRoot) | Out-Null
    [IO.Directory]::Move($assets, $output)
    Write-Host "Release assets: $output"
} finally {
    if ((Test-Path -LiteralPath $work) -and ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($work)) -eq [IO.Path]::GetFullPath($scratchRoot))) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
