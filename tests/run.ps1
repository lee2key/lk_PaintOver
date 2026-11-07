$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /unsafe+ /optimize+ /target:exe /main:PaintOver.RenderingTests /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$PSScriptRoot\RenderingTests.exe" "$root\PaintOver.cs" "$root\Rendering.cs" "$root\Theme.cs" "$PSScriptRoot\RenderingTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
Push-Location $root
try {
    & "$PSScriptRoot\RenderingTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Rendering tests failed.' }
} finally { Pop-Location }
