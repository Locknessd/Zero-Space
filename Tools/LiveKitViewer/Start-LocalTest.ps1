param(
    [ValidateNotNullOrEmpty()][string]$RoomName = 'unity-local-test',
    [ValidateRange(1024, 65535)][int]$ViewerPort = 8765,
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
. (Join-Path $PSScriptRoot 'Test-Tokens.ps1')
$projectRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$testCache = Join-Path $projectRoot 'Temp/LiveKitViewer'
$serverDirectory = Join-Path $testCache 'server-1.13.11'
$serverPath = Join-Path $serverDirectory 'livekit-server.exe'

# Fail before launching if another process owns the local signaling port.
$probe = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 7880)
$probe.Server.ExclusiveAddressUse = $true
try {
    $probe.Start()
}
catch {
    throw 'Port 7880 is already in use. Close your previous local test, or use Start-Viewer.ps1 with an existing server.'
}
finally {
    $probe.Stop()
}

if (-not (Test-Path -LiteralPath $serverPath)) {
    New-Item -ItemType Directory -Path $serverDirectory -Force | Out-Null
    $archivePath = Join-Path $testCache 'livekit_1.13.11_windows_amd64.zip'
    $serverUrl = 'https://github.com/livekit/livekit/releases/download/v1.13.11/' +
        'livekit_1.13.11_windows_amd64.zip'
    Write-Host 'Downloading official LiveKit Server 1.13.11 for Windows x64...'
    Invoke-WebRequest -UseBasicParsing -Uri $serverUrl -OutFile $archivePath
    Expand-Archive -LiteralPath $archivePath -DestinationPath $serverDirectory -Force
}
if (-not (Test-Path -LiteralPath $serverPath)) {
    throw 'The downloaded archive did not contain livekit-server.exe.'
}

# These are LiveKit's documented public --dev credentials, used only by this local test process.
# Nothing is written to Unity scripts or scenes. Never use this dev server for production.
$localRoomName = $RoomName
$sessionFactory = {
    $publisher = New-LiveKitTestToken -RoomName $localRoomName -Identity ('unity-' + $localRoomName) `
        -ApiKey 'devkey' -ApiSecret 'secret' -Publisher
    $viewer = New-LiveKitTestToken -RoomName $localRoomName -Identity ('viewer-' + [Guid]::NewGuid().ToString('N')) `
        -ApiKey 'devkey' -ApiSecret 'secret'
    return @{
        server_url = 'ws://127.0.0.1:7880'
        room_name = $localRoomName
        publisher_token = $publisher
        viewer_token = $viewer
    }
}.GetNewClosure()

$serverProcess = $null
try {
    $serverProcess = Start-Process -FilePath $serverPath -ArgumentList @('--dev', '--bind', '127.0.0.1') `
        -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $testCache 'server.stdout.log') `
        -RedirectStandardError (Join-Path $testCache 'server.stderr.log')
    $ready = $false
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        if ($serverProcess.HasExited) {
            throw 'Local LiveKit Server exited. See Temp/LiveKitViewer/server.stderr.log.'
        }
        try {
            $health = Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:7880/' -TimeoutSec 1
            if ($health.StatusCode -eq 200) {
                $ready = $true
                break
            }
        }
        catch {
            Start-Sleep -Milliseconds 250
        }
    }
    if (-not $ready) {
        throw 'Local LiveKit Server did not become ready. See Temp/LiveKitViewer/server.stderr.log.'
    }
    Write-Host ('LiveKit local server ready. Room: ' + $RoomName)
    & (Join-Path $PSScriptRoot 'Start-Viewer.ps1') -Port $ViewerPort -NoBrowser:$NoBrowser `
        -SessionFactory $sessionFactory
}
finally {
    if ($null -ne $serverProcess -and -not $serverProcess.HasExited) {
        Stop-Process -Id $serverProcess.Id
    }
}
