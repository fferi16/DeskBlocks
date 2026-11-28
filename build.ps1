# Az Asztalfiok forditasa a Windows beepitett .NET Framework forditojaval (nem kell hozza semmit telepiteni).
# Hasznalat:  powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw   = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc  = Join-Path $fw "csc.exe"
$ico  = Join-Path $root "app.ico"
$out  = Join-Path $root "Asztalfiok.exe"

# --- ikon (csak ha meg nincs): kek, lekerekitett negyzet 2x2 feher ponttal ---
if (-not (Test-Path -LiteralPath $ico)) {
    Add-Type -AssemblyName System.Drawing
    function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $r * 2
        $p.AddArc($x, $y, $d, $d, 180, 90)
        $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
        $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
        $p.CloseFigure()
        return $p
    }
    $sizes = 16, 24, 32, 48, 64, 256
    $pngs = @()
    foreach ($s in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap $s, $s
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)
        $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 47, 111, 235))
        $m = [single]($s * 0.04)
        $path = New-RoundedPath $m $m ($s - 2 * $m) ($s - 2 * $m) ($s * 0.24)
        $g.FillPath($bg, $path)
        $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
        $dot = [single]($s * 0.25); $gap = [single]($s * 0.08)
        $start = [single](($s - 2 * $dot - $gap) / 2)
        foreach ($ix in 0, 1) { foreach ($iy in 0, 1) {
            $dp = New-RoundedPath ($start + $ix * ($dot + $gap)) ($start + $iy * ($dot + $gap)) $dot $dot ($dot * 0.28)
            $g.FillPath($white, $dp)
        } }
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $pngs += , $ms.ToArray()
    }
    $fs = [System.IO.File]::Create($ico)
    $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]
        $dim = if ($s -ge 256) { 0 } else { $s }
        $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
        $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $bw.Write($p) }
    $bw.Close(); $fs.Close()
    Write-Host "ikon elkeszult: $ico"
}

# --- forditas ---
$src = Get-ChildItem -LiteralPath (Join-Path $root "src") -Filter *.cs | ForEach-Object { $_.FullName }
$cscArgs = @(
    "/nologo", "/target:winexe", "/platform:x64", "/optimize+", "/codepage:65001", "/utf8output",
    "/out:$out", "/win32icon:$ico",
    "/lib:$fw\WPF",
    "/r:PresentationFramework.dll", "/r:PresentationCore.dll", "/r:WindowsBase.dll", "/r:System.Xaml.dll",
    "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Web.Extensions.dll",
    "/r:System.dll", "/r:System.Core.dll", "/r:Microsoft.VisualBasic.dll"
) + $src
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { Write-Host "FORDITASI HIBA (exit $LASTEXITCODE)"; exit $LASTEXITCODE }
Write-Host ("kesz: {0}  ({1:N0} KB)" -f $out, ((Get-Item -LiteralPath $out).Length / 1KB))
