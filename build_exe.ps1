$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
$source = Join-Path $root "src\FlacToWavWinForms.cs"
$embeddedFfmpeg = Join-Path $root "src\ffmpeg.exe.zip"
$output = Join-Path $dist "FlacToWav.exe"
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}

if (-not (Test-Path -LiteralPath $compiler)) {
    throw "Cannot find .NET Framework C# compiler csc.exe."
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

& $compiler `
    /nologo `
    /target:winexe `
    /platform:anycpu `
    /codepage:65001 `
    /out:$output `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.IO.Compression.dll `
    /reference:System.IO.Compression.FileSystem.dll `
    /reference:System.Windows.Forms.dll `
    /resource:$embeddedFfmpeg,FlacToWav.Embedded.ffmpeg.exe.zip `
    $source

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath (Join-Path $root "README.md") -Destination (Join-Path $dist "README.md") -Force

Write-Host "Generated: $output"
