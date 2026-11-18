function New-LiveKitTestToken {
    param(
        [Parameter(Mandatory = $true)][string]$RoomName,
        [Parameter(Mandatory = $true)][string]$Identity,
        [Parameter(Mandatory = $true)][string]$ApiKey,
        [Parameter(Mandatory = $true)][string]$ApiSecret,
        [switch]$Publisher
    )

    function ConvertTo-Base64Url([byte[]]$Bytes) {
        return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
    }

    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $grant = [ordered]@{
        roomJoin = $true
        room = $RoomName
        canPublish = [bool]$Publisher
        canSubscribe = -not [bool]$Publisher
        canPublishData = $false
    }
    if ($Publisher) {
        $grant['canPublishSources'] = @('camera', 'microphone')
    }
    $claims = [ordered]@{
        iss = $ApiKey
        sub = $Identity
        nbf = $now - 10
        exp = $now + 7200
        video = $grant
    }
    $utf8 = [Text.Encoding]::UTF8
    $header = ConvertTo-Base64Url $utf8.GetBytes('{"alg":"HS256","typ":"JWT"}')
    $payload = ConvertTo-Base64Url $utf8.GetBytes(($claims | ConvertTo-Json -Depth 5 -Compress))
    $unsigned = $header + '.' + $payload
    $hmac = New-Object Security.Cryptography.HMACSHA256
    try {
        $hmac.Key = $utf8.GetBytes($ApiSecret)
        $signature = ConvertTo-Base64Url $hmac.ComputeHash($utf8.GetBytes($unsigned))
        return $unsigned + '.' + $signature
    }
    finally {
        $hmac.Dispose()
    }
}
