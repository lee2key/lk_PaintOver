$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($size / 64.0, $size / 64.0)
    $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(46, 46, 46))
    $white = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(224, 224, 224), 5)
    $red = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(71, 114, 179), 4)
    $white.StartCap = $white.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $red.StartCap = $red.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $tile = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(0, 0, 14, 14, 180, 90)
    $tile.AddArc(50, 0, 14, 14, 270, 90)
    $tile.AddArc(50, 50, 14, 14, 0, 90)
    $tile.AddArc(0, 50, 14, 14, 90, 90)
    $tile.CloseFigure()
    $g.FillPath($background, $tile)
    $tile.Dispose()
    $g.DrawBezier($red, 14, 44, 22, 27, 25, 53, 40, 39)
    $g.DrawLine($white, 31, 31, 47, 15)
    $g.DrawLine($red, 28, 34, 30, 32)
    $stream = [System.IO.MemoryStream]::new()
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += ,$stream.ToArray()
    $stream.Dispose(); $g.Dispose(); $bitmap.Dispose()
    $background.Dispose(); $white.Dispose(); $red.Dispose()
}
$file = [System.IO.File]::Create((Join-Path $PSScriptRoot 'PaintOver.ico'))
$writer = [System.IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
} finally { $writer.Dispose() }
