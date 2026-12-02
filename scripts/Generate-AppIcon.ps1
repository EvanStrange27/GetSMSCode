$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;

public static class NativeIconMethods
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);
}
"@

$root = Split-Path -Parent $PSScriptRoot
$iconPath = Join-Path $root "GetSMSCode.ico"

$bitmap = [System.Drawing.Bitmap]::new(32, 32)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.Clear([System.Drawing.Color]::Transparent)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

$blue = [System.Drawing.Color]::FromArgb(32, 110, 220)
$background = [System.Drawing.SolidBrush]::new($blue)
$graphics.FillEllipse($background, 1, 1, 30, 30)

$envelopeFill = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
$envelopePen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 2)
$flapPen = [System.Drawing.Pen]::new($blue, 2)

$envelope = [System.Drawing.Rectangle]::new(7, 10, 18, 13)
$graphics.FillRectangle($envelopeFill, $envelope)
$graphics.DrawRectangle($envelopePen, $envelope)
$graphics.DrawLine($flapPen, 8, 11, 16, 17)
$graphics.DrawLine($flapPen, 24, 11, 16, 17)
$graphics.DrawLine($flapPen, 8, 22, 14, 16)
$graphics.DrawLine($flapPen, 24, 22, 18, 16)

$handle = $bitmap.GetHicon()
try {
    $icon = [System.Drawing.Icon]::FromHandle($handle)
    $stream = [System.IO.File]::Create($iconPath)
    try {
        $icon.Save($stream)
    } finally {
        $stream.Dispose()
        $icon.Dispose()
    }
} finally {
    [NativeIconMethods]::DestroyIcon($handle) | Out-Null
    $flapPen.Dispose()
    $envelopePen.Dispose()
    $envelopeFill.Dispose()
    $background.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}

Write-Host "Generated $iconPath"
