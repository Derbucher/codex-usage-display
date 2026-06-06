$ErrorActionPreference = 'Stop'

$process = Get-Process UsageDisplayOverlay -ErrorAction SilentlyContinue
if ($process) {
    $process | Stop-Process -Force
    Write-Output 'Codex usage display hidden.'
    exit 0
}

$exe = Join-Path $PSScriptRoot 'bin\Debug\net8.0-windows\UsageDisplayOverlay.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    dotnet build (Join-Path $PSScriptRoot 'UsageDisplayOverlay.csproj') | Out-Host
}

Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) | Out-Null
Write-Output 'Codex usage display shown.'
