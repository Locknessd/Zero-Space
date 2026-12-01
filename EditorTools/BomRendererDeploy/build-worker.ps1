param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'BomRendererDeploy.csproj'
$output = Join-Path $PSScriptRoot 'artifacts/win-x64'
& $Dotnet publish $project -c Release -r win-x64 --self-contained true -o $output --nologo
if ($LASTEXITCODE -ne 0) { throw 'Deployment worker build failed.' }
Write-Host "Editor-only SSH worker ready: $output"
