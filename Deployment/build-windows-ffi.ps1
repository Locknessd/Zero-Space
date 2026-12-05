param([string]$BuildRoot = "$env:RUNNER_TEMP/bom-windows-ffi", [string]$Output = 'native-artifact')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
function Assert-NativeExit { if ($LASTEXITCODE -ne 0) { throw "Native Windows build command failed: $LASTEXITCODE" } }
if (-not [Environment]::Is64BitOperatingSystem -or $env:OS -ne 'Windows_NT') { throw 'Requires Windows x64.' }
$sourceRoot = (Get-Location).Path
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Assert-NativeExit
if (-not $vs) { throw 'MSVC x64 build tools are missing.' }
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll') -ErrorAction Stop
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
& rustup toolchain install 1.97.1 --profile minimal --target x86_64-pc-windows-msvc
Assert-NativeExit
& python Tools/BomRenderer/Native/materialize-source.py $BuildRoot
Assert-NativeExit
& python Tools/BomRenderer/Native/prepare-native.py $BuildRoot
Assert-NativeExit
$env:CUDA_HOME = Join-Path $BuildRoot '.software-no-cuda'
$env:CARGO_TARGET_DIR = Join-Path $BuildRoot 'target/windows-software-v2'
$env:LIVEKIT_BOM_NVENC_REQUIRED = '0'
Push-Location -LiteralPath $BuildRoot
try {
    & cargo +1.97.1 test --locked --release -p livekit-ffi --target x86_64-pc-windows-msvc bom_simulcast::tests --lib
    Assert-NativeExit
    & cargo +1.97.1 test --locked --release -p livekit-ffi --target x86_64-pc-windows-msvc bom_pipeline::tests --lib
    Assert-NativeExit
    & cargo +1.97.1 build --locked --release -p livekit-ffi --target x86_64-pc-windows-msvc
    Assert-NativeExit
} finally { Pop-Location }
$plugin = Join-Path $env:CARGO_TARGET_DIR 'x86_64-pc-windows-msvc/release/livekit_ffi.dll'
if (-not (Test-Path -LiteralPath $plugin)) { throw 'Windows native DLL not produced.' }
$outputRoot = Join-Path $sourceRoot $Output
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
Copy-Item -LiteralPath $plugin -Destination (Join-Path $outputRoot 'livekit_ffi.dll')
& python Deployment/windows_native.py --plugin (Join-Path $outputRoot 'livekit_ffi.dll') --out (Join-Path $outputRoot 'native-validation.json')
Assert-NativeExit
