param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.2.1',
    [string]$InnoCompiler
)
$ErrorActionPreference = 'Stop'

if (!$InnoCompiler) {
    $command = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($command) { $InnoCompiler = $command.Source }
    else { $InnoCompiler = Join-Path $PSScriptRoot '..\lk_PieMenu\tools\inno\ISCC.exe' }
}
if (!(Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) {
    throw 'Inno Setup compiler not found. Pass -InnoCompiler with the path to ISCC.exe.'
}

& "$PSScriptRoot\build.ps1" -OutputName lk_PaintOver.exe
$output = Join-Path $PSScriptRoot 'dist'
$exe = Join-Path $output 'lk_PaintOver.exe'
& $InnoCompiler /Qp "/DAppVersion=$Version" "/DAppExe=$exe" "/O$output" "$PSScriptRoot\installer.iss"
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Get-Item -LiteralPath (Join-Path $output 'lk_PaintOver-Setup.exe')
