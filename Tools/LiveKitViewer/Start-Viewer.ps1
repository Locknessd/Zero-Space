param(
    [ValidateRange(1024, 65535)][int]$Port = 8765,
    [switch]$NoBrowser,
    [scriptblock]$SessionFactory
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$viewerRoot = $PSScriptRoot
$projectRoot = Split-Path (Split-Path $viewerRoot -Parent) -Parent
$viewerCache = Join-Path $projectRoot 'Temp/LiveKitViewer'
New-Item -ItemType Directory -Path $viewerCache -Force | Out-Null
$sdkPath = Join-Path $viewerCache 'livekit-client-2.23.0.umd.min.js'
if (-not (Test-Path -LiteralPath $sdkPath)) {
    Write-Host 'Downloading official LiveKit browser SDK 2.23.0...'
    $sdkUrl = 'https://cdn.jsdelivr.net/npm/livekit-client@2.23.0/dist/livekit-client.umd.min.js'
    Invoke-WebRequest -UseBasicParsing -Uri $sdkUrl -OutFile $sdkPath
}

$files = @{
    '/' = @('index.html', 'text/html; charset=utf-8')
    '/app.js' = @('app.js', 'application/javascript; charset=utf-8')
    '/audio.js' = @('audio.js', 'application/javascript; charset=utf-8')
    '/styles.css' = @('styles.css', 'text/css; charset=utf-8')
}
$listener = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $Port)
$listener.Server.ExclusiveAddressUse = $true
try {
    $listener.Start()
    $localUrl = 'http://127.0.0.1:' + $Port + '/'
    Write-Host ('Viewer: ' + $localUrl)
    Write-Host 'Keep this terminal open. Press Ctrl+C to stop.'
    if (-not $NoBrowser) {
        Start-Process $localUrl
    }
    while ($true) {
        if (-not $listener.Pending()) {
            Start-Sleep -Milliseconds 50
            continue
        }
        $client = $listener.AcceptTcpClient()
        try {
            $stream = $client.GetStream()
            $stream.ReadTimeout = 2000
            $stream.WriteTimeout = 2000
            $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::ASCII, $false, 1024, $true)
            $requestLine = $reader.ReadLine()
            if ([string]::IsNullOrWhiteSpace($requestLine) -or $requestLine.Length -gt 2048) {
                continue
            }
            $parts = $requestLine.Split(' ')
            $headerSize = 0
            while ($true) {
                $header = $reader.ReadLine()
                if ([string]::IsNullOrEmpty($header)) {
                    break
                }
                $headerSize += $header.Length
                if ($headerSize -gt 8192) {
                    throw 'Request headers too large.'
                }
            }
            $status = '200 OK'
            $contentType = 'text/plain; charset=utf-8'
            $body = [Text.Encoding]::UTF8.GetBytes('Not found')
            if ($parts.Length -ne 3 -or $parts[0] -ne 'GET') {
                $status = '405 Method Not Allowed'
            }
            elseif ($parts[1] -eq '/session' -and $null -ne $SessionFactory) {
                $session = & $SessionFactory
                $body = [Text.Encoding]::UTF8.GetBytes(($session | ConvertTo-Json -Depth 5 -Compress))
                $contentType = 'application/json; charset=utf-8'
            }
            elseif ($parts[1] -eq '/livekit-client.umd.min.js') {
                $body = [IO.File]::ReadAllBytes($sdkPath)
                $contentType = 'application/javascript; charset=utf-8'
            }
            elseif ($files.ContainsKey($parts[1])) {
                $entry = $files[$parts[1]]
                $body = [IO.File]::ReadAllBytes((Join-Path $viewerRoot $entry[0]))
                $contentType = $entry[1]
            }
            else {
                $status = '404 Not Found'
            }
            $responseHeader = "HTTP/1.1 $status`r`nContent-Type: $contentType`r`n" +
                "Content-Length: $($body.Length)`r`nCache-Control: no-store`r`n" +
                "X-Content-Type-Options: nosniff`r`nConnection: close`r`n`r`n"
            $headerBytes = [Text.Encoding]::ASCII.GetBytes($responseHeader)
            $stream.Write($headerBytes, 0, $headerBytes.Length)
            $stream.Write($body, 0, $body.Length)
            $stream.Flush()
        }
        catch {
            Write-Warning 'A local HTTP request could not be served.'
        }
        finally {
            $client.Dispose()
        }
    }
}
finally {
    $listener.Stop()
}
