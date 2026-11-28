param([string]$OutputName = 'lk_PaintOver.exe')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework C# compiler is missing. Enable .NET Framework 4.8 in Windows features.'
}
$output = Join-Path $PSScriptRoot 'dist'
& "$PSScriptRoot\build-icon.ps1"
New-Item -ItemType Directory -Force -Path $output | Out-Null
& $compiler /nologo /unsafe+ /target:winexe /platform:anycpu /optimize+ /win32icon:"$PSScriptRoot\PaintOver.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /out:"$output\$OutputName" "$PSScriptRoot\PaintOver.cs" "$PSScriptRoot\Rendering.cs" "$PSScriptRoot\Theme.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output "Built $output\$OutputName"
