param(
    [ValidateSet('BuildOnly','PublishExistingBuild','BuildAndPublish')][string]$Mode = 'BuildOnly',
    [string]$Config = "$PSScriptRoot/release-config.local.json",
    [string]$Version,
    [string]$ExistingBuild,
    [string]$ReleaseWorkspace,
    [string]$UnityExecutable,
    [string]$PythonExecutable,
    [switch]$UseOpenEditorBuild,
    [switch]$ApprovePublication,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
if (-not (Test-Path -LiteralPath $Config)) {
    if ($Mode -ne 'BuildOnly' -and -not $DryRun) { throw 'WAITING_FOR_REPOSITORY_CONFIGURATION' }
    $Config = "$PSScriptRoot/release-config.example.json"
}
$settings = Get-Content -Raw -LiteralPath $Config | ConvertFrom-Json
if ($settings.sourcePublishingEnabled) { throw 'SOURCE_MIGRATION_DISABLED_BY_OWNER' }
if (-not $ReleaseWorkspace) { $ReleaseWorkspace = $settings.releaseWorkspace }
if (-not $ReleaseWorkspace) { $ReleaseWorkspace = Join-Path (Split-Path $project -Parent) 'BomRendererReleases' }
$ReleaseWorkspace = [IO.Path]::GetFullPath($ReleaseWorkspace)
if ($ReleaseWorkspace.TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar) -eq $project -or
    $ReleaseWorkspace.StartsWith($project + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Release workspace must be outside the Unity project.'
}
if (-not $Version) {
    $prefix = 'v' + (Get-Date -Format 'yyyy.MM.dd') + '.'
    $number = 1
    while (Test-Path -LiteralPath "$ReleaseWorkspace/$prefix$number") { $number++ }
    $Version = $prefix + $number
}
if ($Version -notmatch '^v\d{4}\.\d{2}\.\d{2}\.\d+$') { throw 'Invalid release version.' }
if (-not $PythonExecutable) { $PythonExecutable = (Get-Command python -ErrorAction Stop).Source }
if (-not $UnityExecutable) { $UnityExecutable = $settings.unityExecutable }
Push-Location $project
try {
    if ($DryRun -and $Mode -ne 'PublishExistingBuild') {
        Write-Output "DRY_RUN: mode=$Mode version=$Version; no build, commit, push or publication."
        return
    }
    if ($Mode -ne 'BuildOnly') {
        # Read-only auth/repository checks occur before expensive work in a publishing workflow.
        & $PythonExecutable "$PSScriptRoot/verify_access.py" --config $Config
        if ($LASTEXITCODE -ne 0) { throw 'GitHub authentication/repository checks failed.' }
    }
    & $PythonExecutable -m unittest discover -s Tools/BomRenderer/Tests -p 'test_*.py'
    if ($LASTEXITCODE -ne 0) { throw 'Existing deployment/streaming tests failed.' }
    & $PythonExecutable -m unittest discover -s Deployment/Tests -p 'test_*.py'
    if ($LASTEXITCODE -ne 0) { throw 'Public release isolation/publication tests failed.' }
    $output = "$project/Builds/BomRenderer-Linux-Release-$Version"
    if ($Mode -eq 'PublishExistingBuild' -or ($Mode -eq 'BuildOnly' -and $ExistingBuild)) {
        if (-not $ExistingBuild) { throw 'Specify ExistingBuild.' }
        $output = [IO.Path]::GetFullPath($ExistingBuild)
    } elseif ($UseOpenEditorBuild) {
        # Existing local Editor request invokes BomRendererBuild; never joins a room or starts Play mode.
        $request = "$project/Temp/BomStreamingValidation.request"
        New-Item -ItemType Directory -Path "$project/Temp" -Force | Out-Null
        $started = [DateTime]::UtcNow
        [IO.File]::WriteAllText($request, 'build-linux|' + $output.Replace('\','/'))
        $deadline = $started.AddMinutes(45)
        do {
            Start-Sleep -Seconds 2
            $report = "$project/Temp/BomStreamingUpgrade/linux-build.json"
            if ((Test-Path $report) -and (Get-Item $report).LastWriteTimeUtc -ge $started) {
                $result = Get-Content -Raw $report | ConvertFrom-Json
                if ($result.output.Replace('\','/') -eq $output.Replace('\','/')) {
                    if ($result.status -ne 'PASS') { throw 'Unity Linux build failed; inspect the private build report.' }
                    break
                }
            }
        } while ([DateTime]::UtcNow -lt $deadline)
        if ([DateTime]::UtcNow -ge $deadline) { throw 'Editor build monitoring timeout; inspect Editor state before retrying.' }
    } else {
        & $UnityExecutable -batchmode -quit -projectPath $project -executeMethod BomRendererBuild.BatchLinux `
            -bomBuildOutput $output -logFile "$project/Temp/ReleaseBuild-$Version.log"
        if ($LASTEXITCODE -ne 0) { throw 'Unity Linux batch build failed. Close the project Editor before batch mode.' }
    }
    $release = "$ReleaseWorkspace/$Version"
    & $PythonExecutable "$PSScriptRoot/prepare_release.py" --build $output --out $release --config $Config --version $Version
    if ($LASTEXITCODE -ne 0) { throw 'Release preparation failed.' }
    # prepare_release scans the exact compiled runtime and approved tools. No source/history migration or scan.
    Write-Output "Prepared review artifacts: $release"
    if ($Mode -eq 'BuildOnly') { Write-Output 'BUILD_ONLY_COMPLETE; inspect release-summary.json for native/publication blockers.'; return }
    & "$PSScriptRoot/publish-release.ps1" -ReleaseDirectory $release -Config $Config `
        -PythonExecutable $PythonExecutable -ApprovePublication:$ApprovePublication -DryRun:$DryRun
} finally { Pop-Location }
