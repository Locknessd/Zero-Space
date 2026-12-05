[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Renderer.Common.ps1')
$process = Get-RendererProcess
$log = Join-Path $PSScriptRoot 'logs/Player.log'
$lines = if (Test-Path -LiteralPath $log) { @(Get-Content -LiteralPath $log -Tail 1600) } else { @() }
$states = @($lines | Where-Object { $_ -match '\[LiveKitPublisher\] (Connected|Publishing|Disconnected|Reconnecting|Connecting)' })
$rtc = @($lines | Where-Object { $_ -match '\[StreamingWebRTC\]' } | Select-Object -Last 6)
$perf = @($lines | Where-Object { $_ -match '\[StreamingPerf\]' } | Select-Object -Last 1)
$recent = (Test-Path -LiteralPath $log) -and ((Get-Item -LiteralPath $log).LastWriteTimeUtc -gt [DateTime]::UtcNow.AddSeconds(-20))
$state = if ($states.Count) { $states[-1] } else { 'No LiveKit state observed.' }
[ordered]@{
    processRunning=[bool]$process
    logRecentlyUpdated=$recent
    liveKitPublishingStateObserved=([bool]$process -and $recent -and $state -match '\] Publishing(?:\s|$)')
    state=$state
    encoderPolicy='SOFTWARE H264; Windows NVENC not compiled'
    performance=$perf
    outboundLayers=$rtc
    threeLayersRuntimeVerified=$false
    frontendVerified=$false
} | ConvertTo-Json -Depth 5
Write-Output 'Require current per-RID dimensions/encoded counters and frontend video/audio before acceptance.'
