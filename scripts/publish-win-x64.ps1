$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'UsageDisplayOverlay\UsageDisplayOverlay.csproj'
$output = Join-Path $repoRoot 'artifacts\publish\win-x64'

dotnet publish $project -c Release -r win-x64 --self-contained false -o $output
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Output "Published to $output"
