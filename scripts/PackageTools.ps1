function Find-WindowsSdkTool([string]$Name) {
    $kit = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $tool = Get-ChildItem -LiteralPath $kit -Directory | Where-Object { $_.Name -match '^\d+(\.\d+){3}$' } |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\$Name" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    if (-not $tool) { throw "Install the Windows SDK with $Name (x64)." }
    $tool
}

function Write-PackageAssets([string]$IconPath, [string]$Directory) {
    Add-Type -AssemblyName System.Drawing
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    $icon = [Drawing.Icon]::new($IconPath)
    $source = $icon.ToBitmap()
    try {
        $sizes = @{ 'StoreLogo.png' = 50; 'Square150x150Logo.png' = 150; 'Square44x44Logo.png' = 44 }
        foreach ($name in $sizes.Keys) {
            $size = $sizes[$name]
            $bitmap = [Drawing.Bitmap]::new($source, $size, $size)
            try { $bitmap.Save((Join-Path $Directory $name), [Drawing.Imaging.ImageFormat]::Png) }
            finally { $bitmap.Dispose() }
        }
    } finally {
        $source.Dispose()
        $icon.Dispose()
    }
}
