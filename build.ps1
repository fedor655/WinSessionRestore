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

if (-not (Test-Path $csc)) { throw "Не найден компилятор C#: $csc" }
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

# ------------------------------------------------------------------------ icon
function New-AppIcon {
    param([string]$Path)

    function New-Layer {
        param([int]$Size)
        $bmp = New-Object System.Drawing.Bitmap($Size, $Size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.Clear([System.Drawing.Color]::Transparent)

        $u = $Size / 32.0
        $back = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 31, 78, 121))
        $g.FillRectangle($back, 0, 0, $Size, $Size)

        # A window: title bar plus body.
        $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
        $bar = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 154, 196, 232))
        $x = [int](5 * $u); $y = [int](7 * $u)
        $w = [int](22 * $u); $h = [int](17 * $u)
        $g.FillRectangle($white, $x, $y, $w, $h)
        $g.FillRectangle($bar, $x, $y, $w, [Math]::Max(1, [int](4 * $u)))

        # A restore arrow sweeping over it.
        $penWidth = [Math]::Max(1.0, 2.6 * $u)
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 76, 217, 123)), $penWidth
        $pen.StartCap = 'Round'
        $inset = [int](9 * $u)
        $rect = New-Object System.Drawing.Rectangle($inset, $inset, ($Size - 2 * $inset), ($Size - 2 * $inset))
        if ($rect.Width -gt 2 -and $rect.Height -gt 2) {
            $g.DrawArc($pen, $rect, 20, 290)
            $tipX = $rect.X + $rect.Width
            $tipY = $rect.Y + [int]($rect.Height / 2)
            $a = [Math]::Max(2.0, 3.4 * $u)
            $points = @(
                (New-Object System.Drawing.PointF ([float]($tipX - $a), [float]($tipY - $a))),
                (New-Object System.Drawing.PointF ([float]($tipX + $a), [float]($tipY - $a * 0.2))),
                (New-Object System.Drawing.PointF ([float]($tipX - $a * 0.4), [float]($tipY + $a)))
            )
            $arrow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 76, 217, 123))
            $g.FillPolygon($arrow, $points)
            $arrow.Dispose()
        }

        $pen.Dispose(); $white.Dispose(); $bar.Dispose(); $back.Dispose(); $g.Dispose()
        return $bmp
    }

    # Build a multi-size .ico by hand: PNG payloads, which Windows Vista+ accepts.
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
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
    Write-Host '  Рисую иконку...'
    New-AppIcon -Path $iconPath
}

# --------------------------------------------------------------------- compile
$core = @(
    'Native.cs', 'Models.cs', 'Storage.cs', 'SnssReader.cs', 'BrowserScanner.cs',
    'WindowScanner.cs', 'SnapshotStore.cs', 'Restorer.cs', 'Ui.cs', 'Autostart.cs'
) | ForEach-Object { Join-Path $appDir $_ }

$appFiles = $core + (@(
    'MainForm.cs', 'SettingsForm.cs', 'TrayAgent.cs', 'AppMain.cs', 'AssemblyInfo.App.cs'
) | ForEach-Object { Join-Path $appDir $_ })

$setupFiles = $core + (@(
    'Installer.cs', 'SetupForm.cs', 'AssemblyInfo.Setup.cs'
) | ForEach-Object { Join-Path $appDir $_ })

$refs = @(
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Management.dll',
    '/r:System.Web.Extensions.dll'
)
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
            "/win32icon:$iconPath", "/win32manifest:$(Join-Path $appDir 'app.manifest')")

$appExe = Join-Path $outDir 'SessionRestore.exe'
$setupExe = Join-Path $outDir 'SessionRestoreSetup.exe'

Write-Host '  Собираю SessionRestore.exe...'
& $csc @common "/out:$appExe" '/main:SessionRestore.AppMain' $refs $appFiles
if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать SessionRestore.exe' }

Write-Host '  Собираю SessionRestoreSetup.exe...'
& $csc @common "/out:$setupExe" '/main:SessionRestore.SetupMain' `
    "/resource:$appExe,SessionRestore.App.exe" $refs $setupFiles
if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать SessionRestoreSetup.exe' }

Write-Host ''
foreach ($file in @($appExe, $setupExe)) {
    $info = Get-Item $file
    Write-Host ('  {0,-26} {1,8:N0} байт' -f $info.Name, $info.Length)
}
Write-Host ''
Write-Host 'Готово. Запустите dist\SessionRestoreSetup.exe' -ForegroundColor Green
