# OpenH264 restoration — 2026-11-21

Branch: `fix/restore-pre6k-openh264-20261121`.
Targets: H264/OpenH264, 1920×1080 / 1280×720 / approximately 854×480,
each up to 60 FPS. High/medium/low bitrate limits: 4500/3500/1400 Kbps.
These are configured limits, not measured output or a guarantee of 60 FPS.

## Confirmed evidence

- The archived 2026-11-17 Player config is 1280×720, 60 FPS, 4500 Kbps.
  The 2026-11-18 archive changes this to 1920×1080, 6000 Kbps.
  The 2026-11-19 UI archive uses 2560×1440, 12000 Kbps.
- All these local archives contain the same upstream Linux FFI SHA256:
  `b0e3b91dcf42b486045b6acca4863b132e3c4d114d5701b5759c7661c04ea1eb`.
  A different custom library installed separately on VPS is not represented by these archives.
- Mono.Cecil comparison found all 36 methods of `LiveKitFrameSource` in the 2026-11-17
  and 2026-11-19 Players identical at IL level. The Git RGBA source matches that implementation.
  See `Logs/OpenH264Restore-20261121/historical-il.json`.
- The 2026-11-20 implementation added GPU I420 packing, compute buffers and a planar SDK hook.
  This restoration removes that active capture path and restores historical RGBA submission.
- The latest user-reported regression is approximately 47–49 encoded FPS during combat.
  Earlier measured sessions had render/capture/submission around 59/58/58 FPS and lower encoding FPS.
  No synchronized host CPU quota/thread/encoder/FE measurements for the latest combat session are available.
- Absence of NVENC is not established as the regression cause. OpenH264 was used in working sessions.

## Scope and limits of the diagnosis

1080p has 2.25 times the pixels of 720p; 1440p has four times the pixels of 720p.
Three active software layers require more encoding work than a single layer.
Those changes are confirmed; their exact contribution to the latest combat drop is unmeasured.
Combat motion, rate control, CPU quota/thread saturation, native adaptation and frontend delivery
remain possible contributors. The available evidence cannot identify one exclusive cause.

The original pre-6K high-level source is not a separate Git commit. Historical binaries/configs
recover the capture implementation, but do not prove there was a working 1080p60 three-layer baseline.
OpenH264 threading/rate-control settings remain upstream and are not guessed or modified.

## Restored path

Unity GPU render + existing HUD → screen/assigned camera texture → 1080p output RT →
eight independently owned RGBA readback slots → newest completed frame → original FFI RGBA
submission → native conversion to I420 → OpenH264 simulcast → LiveKit → frontend.

- No synchronous GPU wait, ReadPixels, CPU image encoding or per-frame RT allocation in the hot path.
- Slot buffers and textures are persistent; pending readbacks retain ownership until completion.
- Older/out-of-order frames are dropped; capture timestamps and reconnect teardown remain intact.
- GPU compute packing is absent from the active source, even with stale `LIVEKIT_GPU_I420=1`.
- SOFTWARE/H264 overrides stale NVENC/strict encoding settings in launcher and Unity profile.
- Output is capped within 1920×1080; scene Main Camera has no assigned oversized target texture.
- Current graphics, MSAA/shadows, runtime render scale up to 1.15, gameplay, audio and Socket.IO stay unchanged.
  Supersampling affects internal rendering; it does not make the encoder receive a 6K frame.

## Native tools and three layers

The upstream SDK binary does not export the BOM simulcast configuration ABI.
`LIVEKIT_VIDEO_SIMULCAST=1` requires the matching extension, rather than silently publishing one layer.
The separate tools ZIP supplies the pinned source patch/build/install workflow.
It only changes lower-layer preset selection. It does not modify encoder factories or require CUDA/NVENC.
Linux native compilation and actual published layers cannot be verified on this Windows workstation.

## Deploy

Stop the existing renderer/supervisor. Preserve the complete working directory as a rollback copy.
Extract the new Player ZIP into a fresh `/workspace/bom-renderer` directory; retain the old private
`renderer.env` and `BomRenderer.local.json` if used. Do not copy the old plugin over the new build.
Extract the tools ZIP into this directory; it contains `Tools/BomRenderer/...`.

```bash
cd /workspace/bom-renderer
chmod +x BomRenderer.x86_64
python3 update-renderer-env.py --path renderer.env
bash ./setup-vps.sh
bash ./run-game.sh
```

Use the existing Rust/clang-21 build environment prepared on Vast.ai.
If Cargo is not on PATH: `export PATH="$HOME/.cargo/bin:$PATH"` before setup.
The tools use a separate `bom-livekit-ffi-openh264-20261121` checkout/cache.
Setup backs up the deployed plugin, verifies the simulcast ABI, installs atomically and does not start Unity.
Token, DISPLAY, XAUTHORITY and Pulse values are retained. IME remains disabled.
No LiveKit API secret, JWT or renderer credential is shipped.

## Verify during combat

```bash
grep -E 'step=(Profile|Simulcast|Video.Conversion)|StreamingPerf|StreamingWebRTC' logs/Player.log | tail -n 100
nvidia-smi pmon -s u -c 1
pidstat -t -p "$(pgrep -n -f '^/workspace/bom-renderer/BomRenderer\.x86_64([[:space:]]|$)')" 1 60
cat /sys/fs/cgroup/cpu.max
```

Check Profile=SOFTWARE/H264, Capture=RGBA, high=1920×1080 and the real per-RID dimensions/FPS.
The lowest width can round to 853/854 while remaining a 480p layer.
`ffiSubmittedFps` is not encoded/received/decoded FPS. Compare aligned 5-second windows across
multiple combat-heavy sequential matches, and record FE framesDecoded/framesRendered separately.
With no subscriber or bandwidth adaptation, layers can be inactive; this is not proof of a missing preset.
Hardware encoding=false is expected. NVENC evidence is not an acceptance condition.

## Rollback

Stop the renderer, move the failed new directory aside, and restore the whole saved working directory.
Do not run the new updater against the old deployment after rollback.
For an explicit single-layer diagnostic on the new build, set `LIVEKIT_VIDEO_SIMULCAST=0` and restart.
This removes 720p/480p choices and is not the requested three-layer acceptance configuration.

No claim of restored combat FPS or successful VPS publication is made by offline/build checks.
