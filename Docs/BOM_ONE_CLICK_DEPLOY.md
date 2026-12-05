# BOM Arena — complete Linux deployment

Compiled renderer packages remain private. Use the existing private GitHub token deployment or the Unity SSH
tool; never publish these ZIPs as public release assets. Do not follow historical public-release instructions.

Updated 2026-12-04. One AUTO package replaces separate GPU/CPU packages; VM/frontend validation remains pending.
Room `bom-arena-live`, identity `unity-bom-arena-live`, track `battle-camera`, Socket.IO and match behavior are unchanged.
Linux uses graphical OpenGLCore. Do not use Dedicated Server, `-nographics`, `-nosound` or `-quit`.

## Build and Windows Editor deployment

1. Install Linux Build Support for Unity 6000.4.0f1. Wait for C# compilation.
2. Use **Tools → Streaming → BOM → Build Linux Renderer (Auto GPU or CPU)**, choose an output folder.
   Every successful graphical Linux build now copies the entire `Tools/BomRenderer` tree, root launchers,
   README, native tools, immutable manifest and automatically creates the adjacent `.zip` and `.sha256`.
   Missing files, private config/key files, duplicate native plugins or packaging errors fail the build.
   Unity produces one graphical Player, one complete AUTO folder and one ZIP, without a `-CPU` sibling.
   The verified dual-mode native receipt is `Library/BomRendererNativeArtifact.json` (local, never commit).
   A missing or mismatched NVENC/software/clean-CPU attestation stops the build instead of shipping a bootstrap FFI.
3. Open **Tools → BOM Renderer → Deploy to VPS**. Select the complete build folder.
4. Enter host, port (22), user (root or a user with passwordless sudo), key and optional transient passphrase.
   OpenSSH, PEM and PuTTY PPK v2/v3 keys are handled by SSH.NET 2026.0.0.
5. For a new VM, select a PRIVATE `renderer.env` containing the real renderer credential.
   For updates, leave this field empty to preserve the current production config.
   Selecting a config requires explicit confirmation before replacement; the old release retains its own config.
6. Click **DEPLOY TO VPS**. Review the SSH fingerprint using provider console information.
   Unknown keys require acceptance; changed keys show old/new fingerprints and require explicit review.
   Host public keys are stored in `%LOCALAPPDATA%/BomRenderer/known-hosts.json`.

The Windows self-contained SSH worker is distributed separately from Linux runtime tools.
If building the worker from source, run once with .NET SDK 10:

```powershell
./EditorTools/BomRendererDeploy/build-worker.ps1
```

It uses stdin JSON over anonymous pipes for passphrases, never command-line arguments or saved profiles.
Only non-secret host/port/user/key path/build path/remote path/env path preferences are saved by the Editor.
The private key never leaves Windows. Closing the Editor stops local monitoring/upload; an already-started
remote activation transaction continues detached with health checks and rollback.

## Remote setup and runtime

### Automatic device selection

- Set `BOM_RENDERER_DEVICE=AUTO`. Setup selects the device before Unity starts and persists GPU/CPU in config.
- **NVIDIA exposed:** NVIDIA rendering and H.264 NVENC required. Driver/GL/NVENC errors fail closed.
- **CPU:** Mesa llvmpipe rendering, authenticated Xvfb and H.264 OpenH264. Setup does not require/install
  NVIDIA drivers or CUDA. The Player still needs a graphical GL context; never use `-nographics`.
- Both retain the 1080p/720p/480p, 60 FPS targets and configurable 6500/2500/1000 kbps targets. A CPU-only
  VPS is not guaranteed to sustain these targets. Benchmark actual combat, all three RID layers and FE playback.
- Select the same AUTO folder for either host in the SSH tool. No backend switch occurs during combat/reconnect.
  Explicit `BOM_RENDERER_DEVICE=GPU/CPU` is supported; stop, run setup and restart after changing it.
  `setup-vps.sh` migrates public variant/video fields while preserving credentials, renderer ID and working audio.
  Keep archives private. This source change does not upload, publish or deploy anything automatically.

After privately uploading/extracting the chosen ZIP into a dedicated directory:

```bash
cd /workspace/bom-renderer
# New host only: create renderer.env securely from renderer.env.example and fill the existing BE credential.
chmod +x BomRenderer.x86_64 *.sh
sudo bash ./setup-vps.sh
sudo bash ./run-game.sh --boot
bash ./check-status.sh
```

Both selected modes use the existing service supervisor/rollback and the same prebuilt dual-mode FFI.
CPU setup provisions Xvfb/Mesa and reuses the current audio setup, without NVENC session requirements.
CPU health requires three OpenH264 outbound layers and reports hardwareEncodingVerified=false. GPU health
continues requiring three NVIDIA NVENC outbound layers. Neither health result proves FE decoded FPS.
CPU setup requires `livekit_bom_software_simulcast_v1`. Prebuilt release validation errors stop deployment;
no automatic source fetch, bootstrap FFI or codec fallback is allowed.

### GPU-specific checks

Setup supports actual Ubuntu 22.04/glibc 2.35/Python 3.10+ and Ubuntu 24.04 on Linux x64, subject to real probes.
No target GPU model list is hardcoded. NVIDIA visibility, GL rendering, ABI, policy and simultaneous encoder
sessions are checked separately. Driver/passthrough failures require provider intervention.
Never install or replace drivers automatically. Signed userspace dependency installation is simulated first;
any plan containing NVIDIA driver packages is rejected. APT signature failures stop setup.

```bash
cd /workspace/bom-renderer
sudo bash ./setup-vps.sh
sudo bash ./run-game.sh
sudo bash ./check-status.sh --wait 120
sudo bash ./stop-game.sh
sudo bash ./restart-game.sh
```

`setup-vps.sh` does not start Unity. It preserves existing credentials and display/audio settings when valid,
checks hashes, moves recognized legacy FFI backup folders out of Plugins, refuses unknown duplicate FFIs,
reuses a native binary only after ABI/policy/session checks, and builds the pinned native source only if needed.
Build prerequisites: CUDA toolkit 12.8 (real CUDA_HOME), Clang 21, Rust 1.97.1, matching source tools.
Build caches remain separated by encoder mode/ABI. NVENC_REQUIRED never silently falls back to OpenH264.
The ZIP may contain an upstream bootstrap FFI: exported symbols in the manifest are facts, NOT NVENC proof.
Setup must produce and verify a compatible native binary on the actual VM before starting.

X11: setup tests access as the final renderer user, uses a scoped MIT-MAGIC-COOKIE Xauthority if needed,
or starts a private authenticated NVIDIA Xorg where the provider exposes its display driver.
It never calls unrestricted `xhost +` or Xorg `-ac`. Provider-specific VirtualGL remains opt-in.
An existing Pulse/PipeWire server is retained. Otherwise a private 48 kHz stereo Pulse null sink is provisioned.
The IME workaround remains `SDL_IM_MODULE=none XMODIFIERS=@im=none`.

Systemd hosts use a dedicated hashed service with restart limits. `run-game.sh --boot` enables that service
and its scoped X11/audio recovery dependency. Existing working providers are reused; private resources can be
recreated before Unity starts. Verify a real reboot on the target VM before declaring unattended boot ready.
Containers without systemd use a detached bounded-restart supervisor. Configure the provider's startup hook
to invoke `run-game.sh` after its GPU/X11/audio startup; the tool never pretends systemd exists in a container.
Stop/restart targets exact executable/PID start-time identities, preserves SIGTERM and never broadly pkills Unity.

## Release transaction and rollback

Uploads use SFTP with progress, resumable partial archives, SHA256 and per-file manifest validation.
Layout (outside Unity-scanned directories):

```text
/workspace/bom-renderer -> bom-renderer.releases/release-<hash>-<id>
/workspace/bom-renderer.releases/   # complete old/new releases and private staged config
/workspace/bom-renderer.shared/    # supervisor/service/release metadata, scoped display/audio resources
/workspace/.bom-native-backups/    # native backups, never under *_Data/Plugins
```

The new release is prepared while the old renderer runs. Activation stops the exact old publisher, switches
the stable symlink, starts the new release and evaluates actual media health. Failed required health rolls
back to the preserved previous release. No release is automatically deleted.
Legacy running renderers without metadata must have their original supervisor/renderer stopped explicitly before
first migration; setup refuses to guess whether an unknown shell/service will restart it later.
A legacy folder is retained after migration.
When a legacy startup fails, files/config/native are restored, but its unknown original supervisor needs manual restart.

Manual rollback after a completed managed deployment (run only when authorized to interrupt streaming):

```bash
cd /workspace/bom-renderer
sudo bash ./stop-game.sh
sudo python3 - <<'PY'
import json, os, pathlib
stable = pathlib.Path('/workspace/bom-renderer')
state = json.loads(pathlib.Path(str(stable)+'.shared/release.json').read_text())
old = pathlib.Path(state['previous'])
assert old.is_dir() and old.parent == pathlib.Path(str(stable)+'.releases')
link = stable.with_name(stable.name+'.rollback')
assert not link.exists() and not link.is_symlink()
link.symlink_to(old, target_is_directory=True)
os.replace(link, stable)
PY
sudo bash /workspace/bom-renderer/run-game.sh
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
```

## Quality and evidence

Production requires three NVENC H264 layers: **1920×1080/6500**, **1280×720/2500**,
**854×480/1000 kbps**, all target60 FPS. Bitrates remain configurable targets under congestion control.
Setup explicitly migrates only public video settings once for this release; credentials/display/audio are retained.
Later setup preserves custom targets. No single-layer, software or ABI v1 fallback is allowed in production.
Simulcast ABI v2 is retained with an additive exact480 contract and passive pipeline metrics ABI1.
Complete pinned native sources and submodules are bundled; a fresh VM still downloads Cargo/WebRTC/toolchain dependencies.

Status checks actual process, current hashes, exactly one intended mapped FFI, NVIDIA rendering,
capture/submission, connection/publication and each negotiated outbound video layer separately.
`healthy` requires all three distinct RIDs in one recent stats batch, exact1080/720/480 dimensions,
positive encoded/sent deltas and NVIDIA H264 hardware evidence on each layer.
It does NOT prove60FPS or frontend reception. `pending-media` is not completed acceptance.
Native probes alone cannot verify three actual video layers. Exercise all qualities with real viewers;
dynacast/congestion may pause unrequested layers without an encoder failure.
See [the current480p audit and acceptance commands](BOM_SIMULCAST480_20261123.md).

Collect 60 seconds including idle, ordinary combat, heavy VFX and next-match transition:

```bash
cd /workspace/bom-renderer
python3 Tools/BomRenderer/collect-vfx-performance.py --renderer-dir "$PWD" --seconds 60 --out logs/quality-60s
nvidia-smi --query-gpu=name,driver_version,utilization.gpu,utilization.encoder,memory.used --format=csv -l 1
```

In the browser, use `chrome://webrtc-internals` or load `Tools/BomRenderer/fe-inbound-diagnostics.js` and call
`bomMeasureInbound(actualPeerConnection, actualVideoElement, 60)`. It reports received/decoded/callback FPS,
actual dimensions, jitter buffer/freezes/drops and CSS/device pixel scaling. No FE source was available here.
Verify selected high RID and decoded 1920×1080, `object-fit: contain`, no blur filter, no distorted aspect ratio.
Do not enlarge a 720p decoded stream and call it 1080p.

Acceptance requires actual VM/FE evidence: high1920×1080 near60, NVIDIA encoder/hardware=true/backendNvenc,
all three exact RID dimensions, no duplicate FFI, no capture-zero, healthy audio, p95/p99 frame times, loss/RTT
and side-by-side quality comparison. No benchmark or visual success is claimed by local packaging tests.
