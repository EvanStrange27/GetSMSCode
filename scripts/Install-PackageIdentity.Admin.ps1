$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$logPath = Join-Path $root "obj\identity\admin-install.log"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $logPath) | Out-Null

Start-Transcript -Path $logPath -Force
try {
    & (Join-Path $PSScriptRoot "Install-PackageIdentity.ps1")
} finally {
    Stop-Transcript
}
