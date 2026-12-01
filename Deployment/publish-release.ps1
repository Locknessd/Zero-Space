param(
    [Parameter(Mandatory=$true)][string]$ReleaseDirectory,
    [string]$Config = "$PSScriptRoot/release-config.local.json",
    [string]$PythonExecutable,
    [switch]$ApprovePublication,
    [switch]$DryRun,
    [string]$PromoteVersion,
    [string]$VmEvidence,
    [switch]$ApprovePromotion
)
$ErrorActionPreference = 'Stop'
if (-not $PythonExecutable) {
    $python = Get-Command python -ErrorAction SilentlyContinue
    if (-not $python) { $python = Get-Command python3 -ErrorAction Stop }
    $PythonExecutable = $python.Source
}
if ($PromoteVersion) {
    if (-not $ApprovePromotion -or -not $VmEvidence) { throw 'Promotion requires approval and measured VM/browser evidence.' }
    & $PythonExecutable "$PSScriptRoot/promote_release.py" --config $Config --version $PromoteVersion `
        --vm-evidence $VmEvidence --approve-promotion
} else {
    $arguments = @("$PSScriptRoot/publish_release.py", '--config', $Config, '--release', $ReleaseDirectory)
    if ($ApprovePublication) { $arguments += '--approve-publication' }
    if ($DryRun) { $arguments += '--dry-run' }
    & $PythonExecutable @arguments
}
if ($LASTEXITCODE -ne 0) { throw "Release command failed ($LASTEXITCODE); no success is claimed." }
