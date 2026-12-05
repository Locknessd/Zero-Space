[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Renderer.Common.ps1')
$process = Get-RendererProcess
if (-not $process) { Write-Output 'Renderer is not running.'; return }
if (-not $process.CloseMainWindow()) { throw 'No render window accepted close; inspect the process manually.' }
if (-not $process.WaitForExit(15000)) { throw 'Graceful shutdown is still pending. No forced kill was issued.' }
Write-Output 'Renderer closed gracefully.'
