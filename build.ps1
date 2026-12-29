<#
.SYNOPSIS
    Builds SessionRestore.exe and SessionRestoreSetup.exe.

.DESCRIPTION
    Uses the C# compiler that ships with the .NET Framework, so nothing has to be
    installed to build this. The result runs on any Windows 10/11 as-is.

    The application is embedded inside the setup as a resource, so a single
    SessionRestoreSetup.exe is all a user needs.
#>
param([switch]$SkipIcon)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = $PSScriptRoot
$appDir = Join-Path $root 'app'
$outDir = Join-Path $root 'dist'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) { throw "C# compiler not found: $csc" }
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

# ------------------------------------------------------------------------ icon
function New-AppIcon {
    param([string]$Path)

    # A window with a "bring back" arrow in it. Drawn on a 32-unit grid at eight times
    # the size and scaled down, so that small sizes come out clean.
    function New-Layer {
        param([int]$Size)
        $big = $Size * 8
        $u = $big / 32.0
        $canvas = New-Object System.Drawing.Bitmap($big, $big,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($canvas)
        $g.SmoothingMode = 'AntiAlias'
        $g.PixelOffsetMode = 'HighQuality'
        $g.Clear([System.Drawing.Color]::Transparent)

        $accent = [System.Drawing.Color]::FromArgb(255, 37, 99, 235)
        $blue = New-Object System.Drawing.SolidBrush $accent
        $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)

        # Edges are moved to whole pixels of the final size: a window is all straight
        # lines, and half-covered pixels would blur every one of them.
        function Get-Edge { param([double]$V) [Math]::Round($V * $Size / 32.0) * 8 }
        function Add-Window {
            param($Brush, [double]$Left, [double]$Top, [double]$Right, [double]$Bottom, [double]$R)
            $d = [float](2 * $R * $u)
            $l = [float](Get-Edge $Left); $t = [float](Get-Edge $Top)
            $x2 = [float]((Get-Edge $Right) - $d); $y2 = [float]((Get-Edge $Bottom) - $d)
            $path = New-Object System.Drawing.Drawing2D.GraphicsPath
            $path.AddArc($l, $t, $d, $d, 180, 90)
            $path.AddArc($x2, $t, $d, $d, 270, 90)
            $path.AddArc($x2, $y2, $d, $d, 0, 90)
            $path.AddArc($l, $y2, $d, $d, 90, 90)
            $path.CloseFigure()
            $g.FillPath($Brush, $path)
            $path.Dispose()
        }

        # Tiny sizes get a heavier arrow and no title bar dots, which would only blur.
        $small = $Size -le 24
        Add-Window $blue 1 2.6 31 29.4 4
        Add-Window $white 3 9.4 29 27.4 $(if ($small) { 1.8 } else { 2.4 })
        if (-not $small) {
            foreach ($i in 0..2) {
                $g.FillEllipse($white, [float]((4.8 + $i * 3.1) * $u), [float](5 * $u), [float](2 * $u), [float](2 * $u))
            }
        }

        $cx = 16.2; $cy = 18.5
        $radius = if ($small) { 5.4 } else { 5.6 }
        $thick = if ($small) { 2.8 } else { 2.3 }
        $half = if ($small) { 3.8 } else { 3.3 }
        $long = if ($small) { 4.4 } else { 4.0 }
        $pen = New-Object System.Drawing.Pen $accent, ([float]($thick * $u))
        $pen.StartCap = 'Round'
        $box = New-Object System.Drawing.RectangleF ([float](($cx - $radius) * $u)), ([float](($cy - $radius) * $u)),
            ([float](2 * $radius * $u)), ([float](2 * $radius * $u))
        $g.DrawArc($pen, $box, 130, -290)

        # The arrow head sits where the arc ends and follows its direction.
        $angle = (130 - 290) * [Math]::PI / 180
        $hx = $cx + $radius * [Math]::Cos($angle); $hy = $cy + $radius * [Math]::Sin($angle)
        $dx = [Math]::Sin($angle); $dy = -[Math]::Cos($angle)
        $points = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF ([float](($hx + $dx * $long) * $u)), ([float](($hy + $dy * $long) * $u))),
            (New-Object System.Drawing.PointF ([float](($hx - $dy * $half) * $u)), ([float](($hy + $dx * $half) * $u))),
            (New-Object System.Drawing.PointF ([float](($hx + $dy * $half) * $u)), ([float](($hy - $dx * $half) * $u)))
        )
        $g.FillPolygon($blue, $points)

        $bmp = New-Object System.Drawing.Bitmap($Size, $Size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $out = [System.Drawing.Graphics]::FromImage($bmp)
        $out.InterpolationMode = 'HighQualityBicubic'
        $out.PixelOffsetMode = 'HighQuality'
        $out.CompositingMode = 'SourceCopy'
        $edge = New-Object System.Drawing.Imaging.ImageAttributes
        $edge.SetWrapMode('TileFlipXY')
        $whole = New-Object System.Drawing.Rectangle(0, 0, $Size, $Size)
        $out.DrawImage($canvas, $whole, 0, 0, $big, $big, 'Pixel', $edge)

        $edge.Dispose(); $out.Dispose(); $pen.Dispose(); $white.Dispose(); $blue.Dispose()
        $g.Dispose(); $canvas.Dispose()
        return $bmp
    }

    # Build a multi-size .ico by hand: PNG payloads, which Windows Vista+ accepts.
    $sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
    $payloads = @()
    foreach ($size in $sizes) {
        $bmp = New-Layer -Size $size
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $payloads += , $ms.ToArray()
        $ms.Dispose(); $bmp.Dispose()
    }

    $stream = [System.IO.File]::Create($Path)
    $writer = New-Object System.IO.BinaryWriter($stream)
    $writer.Write([uint16]0)                 # reserved
    $writer.Write([uint16]1)                 # type: icon
    $writer.Write([uint16]$sizes.Count)

    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension)      # width
        $writer.Write([byte]$dimension)      # height
        $writer.Write([byte]0)               # palette
        $writer.Write([byte]0)               # reserved
        $writer.Write([uint16]1)             # colour planes
        $writer.Write([uint16]32)            # bits per pixel
        $writer.Write([uint32]$payloads[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $payloads[$i].Length
    }
    foreach ($payload in $payloads) { $writer.Write($payload) }
    $writer.Flush(); $writer.Close(); $stream.Dispose()
}

$iconPath = Join-Path $appDir 'app.ico'
if (-not $SkipIcon -or -not (Test-Path $iconPath)) {
    Write-Host '  Drawing the icon...'
    New-AppIcon -Path $iconPath
}

# --------------------------------------------------------------------- compile
$core = @(
    'Native.cs', 'Lang.cs', 'Models.cs', 'Storage.cs', 'SnssReader.cs', 'BrowserScanner.cs',
    'WindowScanner.cs', 'SnapshotStore.cs', 'Restorer.cs', 'Ui.cs', 'Autostart.cs'
) | ForEach-Object { Join-Path $appDir $_ }

$appFiles = $core + (@(
    'ShellIcons.cs', 'CheckList.cs', 'TimePicker.cs', 'MainForm.cs', 'SettingsForm.cs', 'TrayAgent.cs', 'AppMain.cs', 'AssemblyInfo.App.cs'
) | ForEach-Object { Join-Path $appDir $_ })

$setupFiles = $core + (@(
    'Installer.cs', 'SetupForm.cs', 'AssemblyInfo.Setup.cs'
) | ForEach-Object { Join-Path $appDir $_ })

$refs = @(
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Management.dll',
    '/r:System.Web.Extensions.dll'
)
# The codepage is explicit because the sources hold Russian and Chinese text, which
# the compiler would otherwise read in whatever encoding the system prefers.
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/codepage:65001',
            "/resource:$iconPath,SessionRestore.app.ico",
            "/win32icon:$iconPath", "/win32manifest:$(Join-Path $appDir 'app.manifest')")

$appExe = Join-Path $outDir 'SessionRestore.exe'
$setupExe = Join-Path $outDir 'SessionRestoreSetup.exe'

Write-Host '  Building SessionRestore.exe...'
& $csc @common "/out:$appExe" '/main:SessionRestore.AppMain' $refs $appFiles
if ($LASTEXITCODE -ne 0) { throw 'Could not build SessionRestore.exe' }

Write-Host '  Building SessionRestoreSetup.exe...'
& $csc @common "/out:$setupExe" '/main:SessionRestore.SetupMain' `
    "/resource:$appExe,SessionRestore.App.exe" $refs $setupFiles
if ($LASTEXITCODE -ne 0) { throw 'Could not build SessionRestoreSetup.exe' }

Write-Host ''
foreach ($file in @($appExe, $setupExe)) {
    $info = Get-Item $file
    Write-Host ('  {0,-26} {1,8:N0} bytes' -f $info.Name, $info.Length)
}
Write-Host ''
Write-Host 'Done. Run dist\SessionRestoreSetup.exe' -ForegroundColor Green
