[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Renderer.Common.ps1')
if (-not [Environment]::Is64BitProcess) { throw 'Run the x64 PowerShell launcher.' }
$manifest = Test-RendererManifest
. (Join-Path $PSScriptRoot 'Renderer.Native.ps1')
Test-WindowsRendererNative (Join-Path $PSScriptRoot $manifest.nativeFfi.path)
$configPath = Join-Path $PSScriptRoot 'renderer.env'
if (-not (Test-Path -LiteralPath $configPath)) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'renderer.env.example') -Destination $configPath
    Protect-RendererConfig $configPath
}
$config = Read-RendererEnvironment $configPath
$localJson = Join-Path $PSScriptRoot 'BomRenderer.local.json'
if ($config['BOM_RENDERER_CONFIG']) { $localJson = $config['BOM_RENDERER_CONFIG'] }
$jsonCredential = $false
if (Test-Path -LiteralPath $localJson) {
    try {
        $settings = Get-Content -LiteralPath $localJson -Raw | ConvertFrom-Json
        $jsonCredential = [bool]$settings.rendererToken
        $settings = $null
    } catch { throw 'Cannot read the private local JSON credential. Contents omitted.' }
}
if (-not $config['BOM_RENDERER_TOKEN'] -and -not $jsonCredential) {
    $secure = Read-Host 'Backend renderer token (hidden)' -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
        if (-not $plain -or $plain.IndexOfAny([char[]]"`r`n") -ge 0) { throw 'A nonempty one-line renderer token is required.' }
        $text = [IO.File]::ReadAllText($configPath)
        if ([regex]::IsMatch($text,'(?m)^BOM_RENDERER_TOKEN=')) {
            $text = [regex]::Replace($text,'(?m)^BOM_RENDERER_TOKEN=.*$', [Text.RegularExpressions.MatchEvaluator]{
                param($match) 'BOM_RENDERER_TOKEN=' + $plain
            })
        } else {
            $text = $text.TrimEnd() + [Environment]::NewLine + 'BOM_RENDERER_TOKEN=' + $plain + [Environment]::NewLine
        }
        [IO.File]::WriteAllText($configPath,$text,(New-Object Text.UTF8Encoding($false)))
        Protect-RendererConfig $configPath
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
        $plain = $null
        $secure.Dispose()
    }
    $config = Read-RendererEnvironment $configPath
}
if ($config['BOM_RENDERER_ID'] -and $config['BOM_RENDERER_ID'] -notmatch '^[A-Za-z0-9_-]{1,32}$') {
    throw 'Invalid renderer ID. Use a unique stable ID for this PC.'
}
if ($config['BOM_RENDERER_VARIANT'] -ne 'WINDOWS' -or $config['LIVEKIT_VIDEO_ENCODER'] -ne 'SOFTWARE' -or
    $config['LIVEKIT_REQUIRE_HARDWARE'] -ne '0' -or $config['LIVEKIT_VIDEO_SIMULCAST'] -ne '1' -or
    $config['LIVEKIT_VIDEO_CODEC'] -ne 'H264' -or $config['LIVEKIT_VIDEO_WIDTH'] -ne '1920' -or
    $config['LIVEKIT_VIDEO_HEIGHT'] -ne '1080' -or $config['LIVEKIT_VIDEO_FPS'] -ne '60' -or
    $config['LIVEKIT_VIDEO_LOW_HEIGHT'] -ne '480') {
    throw 'This Windows DLL supports explicit SOFTWARE H264/three layers. NVENC is not compiled for Windows.'
}
$logFolder = Join-Path $PSScriptRoot 'logs'
New-Item -ItemType Directory -Path $logFolder -Force | Out-Null
$lock = [IO.File]::Open((Join-Path $logFolder 'launch.lock'),'OpenOrCreate','ReadWrite','None')
$saved = @{}
try {
    if (Get-RendererProcess) { throw 'This renderer is already running.' }
    $expectedExe = Join-Path $PSScriptRoot 'BomRenderer.exe'
    foreach ($existing in @(Get-Process BomRenderer -ErrorAction SilentlyContinue)) {
        if ($existing.Path -eq $expectedExe) { throw 'A manually started renderer already uses this folder.' }
    }
    foreach ($entry in $config.GetEnumerator()) {
        $saved[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key,'Process')
        [Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,'Process')
    }
    if (-not $config['BOM_RENDERER_TOKEN']) { [Environment]::SetEnvironmentVariable('BOM_RENDERER_TOKEN',$null,'Process') }
    $exe = Join-Path $PSScriptRoot 'BomRenderer.exe'
    # This is the interactive graphical Player, with its render window intentionally available on the desktop.
    $process = Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList @(
        '-force-d3d11','-screen-width','1920','-screen-height','1080','-screen-fullscreen','0',
        '-logFile','"logs/Player.log"') -PassThru
    @{pid=$process.Id; startUtc=$process.StartTime.ToUniversalTime().ToString('O')} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $logFolder 'renderer-process.json') -Encoding UTF8
    Write-Output 'Renderer process started. Publishing/audio/FPS are not verified; use Check-Status.ps1 and FE.'
} finally {
    foreach ($entry in $saved.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,'Process')
    }
    $lock.Dispose()
}
