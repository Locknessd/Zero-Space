# Presentation upgrade, 2026-11-18

Work order: reviewed VFX, long-battle arena stability, supplied UI, render quality, active character shader.
Socket.IO, damage totals/contact clocks, match ownership, LiveKit room/track names and runtime credentials stay intact.

## Audit findings

- Read-only asset inventory: 2,315 effect-prefab candidates; 14 Cartoon FX GPU comparisons.
  Reports/previews: `Temp/BomPresentationUpgrade`.
- Active contact effects already use authored StrongPunch/StrongHeavy/ShieldBash shockwaves plus weapon-specific
  slash/impact variants. Keep their timelines and aligned props.
- Reviewed status changes: Magic Aura B for healing, softer poison/anti-heal, directional bleed.
  Healing symbol used overlapping additive quads; replace with one non-overlapping alpha-blended cross.
- Source recovery intentionally preserves terminal root X; positioning previously constrained only Z/Y.
  Add standing-only arena rebasing, a bounded standing gap and smooth correction integrated into approach/recovery.
  Active animation pairs and held KO/DYING poses must never be translated by the arena correction.
- Supplied UI: `Assets/Sprites/UI/BOM_Arena_UI_Approved_Careful_Export`.
  Some panel icon filenames do not match their visible symbols. Use the verified status-icon variants;
  do not use the illustrative background or bake HP/names/turns from notice textures.
- Actual current Mankey/Pepe materials use `FlatKit/Stylized Surface`, not `Battle/URP/Toon Surface`.
- GPU percentage cannot be selected by Unity. Proposed high profile: 1080p60 output, 1.15 URP render scale
  (2.9766 times the pixels of 720p at scale 1), with measured CPU/GPU frame timings. This is not proof of 3x utilization.

## Implemented changes

1. **VFX:** reviewed active combat bindings and package candidates. Kept aligned weapon/contact effects;
   replaced the healing aura, poison cloud and directional bleed. Reduced poison/anti-heal opacity and size.
   Healing uses one alpha-blended cross instead of overlapping additive quads. World status cap stays at three
   per fighter, with a separate reusable heal; HUD still shows every active server status.
2. **Arena:** source recovery keeps terminal root displacement. Standing fighters now return smoothly to the
   original arena midpoint; excessive standing separation is limited. The next approach includes this correction
   in its existing duration. Busy/source animation pairs, held KO/DYING poses and defeated fighters are protected.
3. **UI:** supplied layered sprites drive portraits, names, HP, shield, Ultimate, rescues, turn, match notices and
   positive/negative status chips. Values remain dynamic. Original HP data references and damage callbacks remain;
   old bar graphics are hidden, while damage numbers, dialogue, comic cut-ins and KO presentations are preserved.
   UI text is English. No website purchase/currency panels or illustrative stage backgrounds were added.
   The HUD and anime pipeline are applied when the BOM renderer enters BattleScene; the source scene is not rewritten.
4. **Quality:** high mode targets 1920×1080 / 60 FPS / 6000 Kbps, MSAA 4×, 4096 main-light shadows, four cascades,
   full textures and anisotropic filtering. Internal scale starts at 1.15 (approximately 2208×1242).
   This is about **2.98× the pixels** of 1280×720 at scale 1; it does not imply exactly 60% GPU utilization.
   Valid GPU frame timings can reduce scale to 1.0 after sustained >14.5 ms or raise it after sustained <10 ms.
   Unknown timings do not change quality. Physics, time scale and animation/event clocks were not accelerated.
5. **Anime/cartoon:** the actual scene characters use FlatKit. Added the real FlatKit outline renderer feature,
   crisper cel transitions, subtle rim lighting and thin dark outlines. Runtime material copies preserve texture,
   tint and UVs; appearance changes reapply the style. Source material/pipeline assets remain available for rollback.

## Files

- `Assets/Scripts/Animation/CombatPositioningController.cs` and `.Arena.cs`: bounded arena positioning.
- `Assets/Scripts/Vfx/BomCartoonEffect.cs`, `.Healing.cs`, `Assets/Resources/Bom/BomHealingSymbol.shader`,
  `StatusVfxCatalog.asset`: reviewed status/heal presentation.
- `Assets/Scripts/UI/BomApprovedHudSkin.cs`, `BomApprovedHudView.cs`, `BomApprovedFighterCard.cs`,
  `BomArenaHud.cs`, `BomArenaHud.Layout.cs`, `BomStatusLabels.cs`: supplied HUD and live values.
- `Assets/Resources/Bom/ApprovedHudSkin.asset`, `BomHudFactionFill.shader` and supplied UI PNG import `.meta`s.
- `Assets/Scripts/Streaming/BomRendererQuality.cs`, `LiveKitPublisher.Performance.cs`,
  `Assets/Scripts/Rendering/BomAnimeCartoonStyle.cs`, `Assets/Scripts/Core/GameManager.Bom.cs`.
- `Assets/Resources/Bom/AnimeCartoonPipeline.asset`, `AnimeCartoonRenderer.asset`, `AnimeCharacterTemplate.mat`.
- `Assets/Editor/BomApprovedHudSetup.cs`, `BomAnimeCartoonSetup.cs`, `BomPresentationVfxUpgrade.cs`,
  `BomStatusVfxSetup.cs`, audit/validation scripts and existing HUD validation adaptations.
- `Tools/BomRenderer/renderer.env.example`, `run-renderer.sh`, `update-renderer-env.py`, config regression test;
  deployment documentation. New scripts/assets include their Unity `.meta` files.

## Validation

- Real scene, injected persistent drift: **2,000 cycles**, midpoint error 0, maximum standing gap 4 units;
  real active animation pair and held KO pose protected. This is not 2,000 live backend matches.
- Supplied UI: **45 checks**; actual 720p/1080p GPU previews, all status icons, dynamic values, next-match reset.
- Cartoon VFX/HUD lifecycle: **79 checks**; max three statuses, independent heal reset/expiry, bounded pool,
  all HUD statuses retained, KO cleanup and next match.
- Weapon pools / original data bindings: **85 checks**.
- Anime/quality: **33 checks**; actual outline pass, texture/UV preservation, restoration, GPU previews.
  Adaptive bounds use injected timing values and are not a performance benchmark.
- Existing KO/recovery/cleanup: **244 checks**. Damage/event/state model: **2,095 assertions**.
- Offline video/audio/token/orientation: **147 checks**; GPU ring ownership/order/disposal: **38 checks**.
- Host config/launcher: **5 Python tests**, shell syntax checks. Private values and audio/display configuration
  survive the updater; config contents cannot execute shell substitutions.
- Local preview GPU is Radeon RX 570 / D3D11. No VPS connection, NVIDIA utilization, production publish,
  viewer frame rate or end-to-end audio/video sync measurement was performed in this session.

Linux build **PASS**, Unity 6000.4.0f1 / graphical Player / Mono / OpenGL Core.
There were **zero C# compiler errors and zero shader errors** in this build. Unity package shader warnings remain.
Source scene hashes are unchanged; private `renderer.env` / `BomRenderer.local.json` are absent from the release.
ELF x86_64 headers and new runtime types were checked. Burst's `DoNotShip` symbols stay in the local review folder.

- Build: `Builds/BomRenderer-Linux-Presentation-20261118`.
- ZIP: `Builds/BomRenderer-Linux-Presentation-20261118.zip`, 225 files, 268,895,518 bytes (256.44 MiB).
- SHA256: `8c34a7502818d24a49b3c4acea447f385a56551da8a6beb3862714450f1e0181`.
- [Scene/UI/toon preview](Previews/BomPresentation-20261118-720.png).
- Detailed reports/build log: `Logs/BomPresentation20261118`, including `release-verification.json`.

## Build and deploy

**A new Linux Player build is required** for scripts, shader, UI, VFX and Resources assets.
Use `Tools → Streaming → BOM → Build Linux Renderer`; choose a fresh output folder outside `Assets`.
The build uses Unity 6000.4.0f1, Linux x86_64 graphical Player, Mono and OpenGL Core, includes LoadingScene /
BattleScene and enables frame timing statistics for the build. Upload the whole output, not only the executable.

The SDK/native encoder was not changed in this presentation upgrade. The development SDK's stock
`liblivekit_ffi.so` is not proof of NVENC. If the current VPS uses a validated custom NVENC/simulcast library
for this same Unity SDK 2.1.1 / FFI 0.13.2, retain it and its installed dependencies when deploying the new Player.
Do not replace it with the stock build copy or copy old generated Burst/Unity libraries over the new build.

Example staging commands on the existing Vast.ai host; upload the new ZIP into `/workspace` first:

```bash
cd /workspace
unzip -q BomRenderer-Linux-Presentation-20261118.zip -d bom-renderer-next-20261118
cp -p bom-renderer/renderer.env bom-renderer-next-20261118/renderer.env
if [ -f bom-renderer/BomRenderer.local.json ]; then
  cp -p bom-renderer/BomRenderer.local.json bom-renderer-next-20261118/BomRenderer.local.json
fi
# Retain the working native encoder for the unchanged SDK/FFI ABI.
cp -p bom-renderer/BomRenderer_Data/Plugins/liblivekit_ffi.so \
  bom-renderer-next-20261118/BomRenderer_Data/Plugins/liblivekit_ffi.so
cd bom-renderer-next-20261118
python3 update-renderer-env.py --path renderer.env
chmod 600 renderer.env
chmod +x BomRenderer.x86_64 *.sh
bash inspect-renderer-gpu.sh
```

The updater changes the profile/stream settings and backs up the private env. It keeps renderer credentials,
DISPLAY, XAUTHORITY, PULSE_SERVER, PULSE_SINK and explicit simulcast choice. It does not provision drivers,
an X server or an audio sink. Keep `SDL_IM_MODULE=none` / `XMODIFIERS=@im=none`, VirtualGL `egl0` and the
working Pulse/PipeWire server. Never run old and new publishers simultaneously with the same identity.

Stop through the process manager actually in use. For the supplied supervisor configuration:

```bash
supervisorctl stop bom-renderer
cd /workspace
mv bom-renderer bom-renderer-before-20261118
mv bom-renderer-next-20261118 bom-renderer
supervisorctl start bom-renderer
```

If running in the foreground, stop the old foreground process cleanly instead of using supervisor, then start
the new one with `cd /workspace/bom-renderer && bash start.sh`. The swap above assumes the backup/staging names
are unused. Keep the old folder intact until multiple matches and reconnects pass.

## Host measurements and rollback

```bash
cd /workspace/bom-renderer
bash inspect-renderer-gpu.sh
nvidia-smi dmon -s u -d 1
grep -E '\[BOM Quality\]|\[StreamingPerf\]|\[StreamingWebRTC\]|step=(Graphics|Profile|Audio.Published)' \
  logs/Player.log | tail -n 60
```

Confirm graphics name is the actual NVIDIA GPU, renderFps/captureFps and outbound encoder statistics approach 60,
the viewer decodes 1920×1080 frames, `battle-camera` and `battle-audio` remain in `bom-arena-live`, and
`hardwareEncoding=true` is based on the encoder's reported backend. Check several consecutive matches,
all weapon pools, right/left pressure, KO hold, rescue, next match, loss/recovery and audio/video sync.
Readback completion latency and CPU blocking are different metrics; compare both.

For a lighter configuration, edit the private env (do not copy a blank example over it):

```ini
BOM_RENDERER_QUALITY=balanced
BOM_ADAPTIVE_RENDER_SCALE=0
LIVEKIT_VIDEO_WIDTH=1280
LIVEKIT_VIDEO_HEIGHT=720
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=4500
```

Restart after changing env. If the custom simulcast extension forces a 1080p high layer and single-layer 720p
is acceptable for this fallback, also set `LIVEKIT_VIDEO_SIMULCAST=0`.
For full rollback, stop the new renderer, move its folder aside, restore `bom-renderer-before-20261118` to
`/workspace/bom-renderer`, and start through the same process manager. The original private config and native
encoder remain in the backup; no backend protocol rollback is required.
