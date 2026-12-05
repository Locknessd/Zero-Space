Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:RendererRoot = $PSScriptRoot
function Read-RendererEnvironment([string]$Path) {
    $values = @{}
    if (-not (Test-Path -LiteralPath $Path)) { return $values }
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if (-not $line.Trim() -or $line.TrimStart().StartsWith('#')) { continue }
        if ($line -notmatch '^([A-Z][A-Z0-9_]*)=(.*)$') { throw 'Invalid renderer.env line; value omitted.' }
        $key = $matches[1]
        $value = $matches[2].Trim()
        if ($key -notmatch '^(BOM_|LIVEKIT_|RENDERER_TOKEN$)') { throw "Unsupported Windows setting: $key" }
        if ($values.ContainsKey($key)) { throw "Duplicate setting: $key" }
        if ($value.Length -ge 2 -and (($value[0] -eq '"' -and $value[-1] -eq '"') -or
            ($value[0] -eq "'" -and $value[-1] -eq "'"))) { $value = $value.Substring(1,$value.Length-2) }
        $values[$key] = $value
    }
    return $values
}
function Protect-RendererConfig([string]$Path) {
    $acl = New-Object Security.AccessControl.FileSecurity
    $acl.SetAccessRuleProtection($true,$false)
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $rule = New-Object Security.AccessControl.FileSystemAccessRule($sid,'FullControl','Allow')
    $acl.AddAccessRule($rule)
    $acl.SetOwner($sid)
    Set-Acl -LiteralPath $Path -AclObject $acl
}
function Test-RendererManifest {
    $manifest = Get-Content -LiteralPath (Join-Path $script:RendererRoot 'build-manifest.json') -Raw | ConvertFrom-Json
    if ($manifest.target -ne 'Windows x86_64 graphical Player') { throw 'Not a Windows renderer package.' }
    foreach ($entry in $manifest.files) {
        $path = [IO.Path]::GetFullPath((Join-Path $script:RendererRoot $entry.path))
        $prefix = $script:RendererRoot.TrimEnd([char]92) + [IO.Path]::DirectorySeparatorChar
        if (-not $path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or
            -not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing/unsafe runtime file: $($entry.path)" }
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Runtime symlink/junction refused.'
        }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $entry.sha256) {
            throw "Runtime integrity failed: $($entry.path)"
        }
    }
    return $manifest
}
function Get-RendererProcess {
    $recordPath = Join-Path $script:RendererRoot 'logs/renderer-process.json'
    if (-not (Test-Path -LiteralPath $recordPath)) { return $null }
    $record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
    $process = Get-Process -Id $record.pid -ErrorAction SilentlyContinue
    if (-not $process) { return $null }
    $expected = Join-Path $script:RendererRoot 'BomRenderer.exe'
    if ($process.Path -ne $expected -or $process.StartTime.ToUniversalTime().Ticks -ne
        ([DateTime]$record.startUtc).ToUniversalTime().Ticks) {
        throw 'Saved PID belongs to another process; nothing stopped or started.'
    }
    return $process
}
