$ErrorActionPreference = 'Stop'
$root = 'E:\SilverPalaceModManager'
$src  = Join-Path $root 'Source'
$fx   = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpf  = Join-Path $fx 'WPF'
$csc  = Join-Path $fx 'csc.exe'

# ---------- 1) 生成应用图标 app.ico ----------
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 256, 256
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 52; $w = 256; $h = 256; $d = $r * 2
$path.AddArc(0, 0, $d, $d, 180, 90)
$path.AddArc($w - $d, 0, $d, $d, 270, 90)
$path.AddArc($w - $d, $h - $d, $d, $d, 0, 90)
$path.AddArc(0, $h - $d, $d, $d, 90, 90)
$path.CloseFigure()

$rect = New-Object System.Drawing.Rectangle 0, 0, 256, 256
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 28, 35, 54), [System.Drawing.Color]::FromArgb(255, 11, 14, 23), 55.0)
$g.FillPath($bgBrush, $path)

$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 232, 180, 76)), 7
$g.DrawPath($pen, $path)

$font = New-Object System.Drawing.Font('Segoe UI', 88, ([System.Drawing.FontStyle]::Bold -bor [System.Drawing.FontStyle]::Italic), [System.Drawing.GraphicsUnit]::Pixel)
$textBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle 0, 60, 256, 140), [System.Drawing.Color]::FromArgb(255, 250, 218, 140), [System.Drawing.Color]::FromArgb(255, 210, 148, 46), 90.0)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$g.DrawString('SP', $font, $textBrush, (New-Object System.Drawing.RectangleF 0, 52, 256, 160), $sf)

$pngStream = New-Object System.IO.MemoryStream
$bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $pngStream.ToArray()
$g.Dispose(); $bmp.Dispose()

$icoPath = Join-Path $src 'app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]1)   # ICONDIR
$bw.Write([Byte]0); $bw.Write([Byte]0); $bw.Write([Byte]0); $bw.Write([Byte]0)
$bw.Write([UInt16]1); $bw.Write([UInt16]32)
$bw.Write([UInt32]$pngBytes.Length); $bw.Write([UInt32]22)
$bw.Write($pngBytes)
$bw.Close(); $fs.Close()

# ---------- 2) 编译 ----------
$refs = @(
  'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Web.Extensions.dll',
  'Microsoft.VisualBasic.dll', 'System.Windows.Forms.dll', 'System.Xaml.dll',
  'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Net.Http.dll'
) | ForEach-Object { '/r:' + (Join-Path $fx $_) }
$refs += @('PresentationCore.dll', 'PresentationFramework.dll', 'WindowsBase.dll', 'System.Windows.Presentation.dll') | ForEach-Object { '/r:' + (Join-Path $wpf $_) }

$sources = @('Models.cs', 'ModService.cs', 'OnlineService.cs', 'TranslationService.cs', 'OnlineWindow.cs', 'PreviewWindow.cs', 'MainWindow.cs', 'Program.cs') | ForEach-Object { Join-Path $src $_ }

$outExe = Join-Path $root '白银之城Mod管理器.exe'
$cscArgs = @(
  '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
  ('/out:' + $outExe),
  ('/win32icon:' + $icoPath),
  ('/win32manifest:' + (Join-Path $src 'app.manifest')),
  ('/resource:' + (Join-Path $src 'UI.xaml') + ',UI.xaml'),
  ('/resource:' + (Join-Path $src 'OnlineUI.xaml') + ',OnlineUI.xaml')
) + $refs + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw ('csc 编译失败，退出码 ' + $LASTEXITCODE) }
Write-Host ('BUILD OK -> ' + $outExe)