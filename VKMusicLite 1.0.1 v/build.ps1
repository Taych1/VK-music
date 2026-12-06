# Build script for VK Music Lite (no .NET SDK required, uses the built-in .NET Framework compiler)
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root "src"
$out = Join-Path $root "app"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wvVersion = "1.0.4370.26"
$pkg = Join-Path $env:TEMP "VKMusicLite-build\wv2"

if (-not (Test-Path (Join-Path $pkg "lib\net462\Microsoft.Web.WebView2.WinForms.dll"))) {
    New-Item -ItemType Directory -Force -Path $pkg | Out-Null
    $zip = Join-Path $pkg "wv2.zip"
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$wvVersion/microsoft.web.webview2.$wvVersion.nupkg"
    Write-Host "Downloading WebView2 SDK..."
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $pkg -Force
}

New-Item -ItemType Directory -Force -Path $out | Out-Null

Copy-Item (Join-Path $pkg "lib\net462\Microsoft.Web.WebView2.Core.dll") $out -Force
Copy-Item (Join-Path $pkg "lib\net462\Microsoft.Web.WebView2.WinForms.dll") $out -Force
Copy-Item (Join-Path $pkg "runtimes\win-x64\native\WebView2Loader.dll") $out -Force

# Generate a simple application icon (music note on VK-blue rounded square)
Add-Type -AssemblyName System.Drawing
$icoDir = Join-Path $env:TEMP "VKMusicLite-build"
New-Item -ItemType Directory -Force -Path $icoDir | Out-Null
$icoPath = Join-Path $icoDir "app.ico"
$bitmap = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$rect = New-Object System.Drawing.Rectangle 2, 2, 60, 60
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$d = 28
$path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
$path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
$path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
$path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
$path.CloseFigure()
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(0,119,255)), ([System.Drawing.Color]::FromArgb(0,82,204)), 45.0
$g.FillPath($brush, $path)

$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 5.0
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($pen, 27, 44, 27, 18)
$g.DrawLine($pen, 27, 18, 44, 22)
$g.DrawLine($pen, 44, 22, 44, 36)
$white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
$g.FillEllipse($white, 16, 38, 18, 14)
$g.FillEllipse($white, 33, 30, 18, 14)
$g.Dispose()

$handle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle)
$stream = [System.IO.File]::Create($icoPath)
$icon.Save($stream)
$stream.Close()
$icon.Dispose()
$bitmap.Dispose()

# Compile
$refs = @(
    "/reference:System.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:$(Join-Path $out 'Microsoft.Web.WebView2.Core.dll')",
    "/reference:$(Join-Path $out 'Microsoft.Web.WebView2.WinForms.dll')"
)
$sources = Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName }
$arguments = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/codepage:65001",
    "/out:$(Join-Path $out 'VKMusicLite.exe')",
    "/win32icon:$icoPath"
) + $refs + $sources

Write-Host "Compiling..."
& $csc $arguments
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build complete: $out\VKMusicLite.exe"
