$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
[xml]$logo = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'lk_PaintOver_logo.svg') -Raw
$rect = $logo.svg.g.rect
$path = $logo.svg.g.path
$tile = [System.Windows.Media.RectangleGeometry]::new([System.Windows.Rect]::new(0,0,500,500),[double]$rect.rx,[double]$rect.rx)
$background = [System.Windows.Media.BrushConverter]::new().ConvertFromString($rect.fill)
$stroke = [System.Windows.Media.BrushConverter]::new().ConvertFromString($path.stroke)
$pen = [System.Windows.Media.Pen]::new($stroke,[double]$path.'stroke-width')
$pen.StartLineCap = $pen.EndLineCap = [System.Windows.Media.PenLineCap]::Round
$pen.LineJoin = [System.Windows.Media.PenLineJoin]::Round
$line = [System.Windows.Media.Geometry]::Parse($path.d)
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $visual = [System.Windows.Media.DrawingVisual]::new()
    $drawing = $visual.RenderOpen()
    try {
        $scale = $size / 500.0
        $drawing.PushTransform([System.Windows.Media.ScaleTransform]::new($scale,$scale))
        $drawing.DrawGeometry($background,$null,$tile)
        $drawing.PushClip($tile)
        $drawing.DrawGeometry($null,$pen,$line)
    } finally { $drawing.Close() }
    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [System.IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        $images += ,$stream.ToArray()
    } finally { $stream.Dispose() }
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
