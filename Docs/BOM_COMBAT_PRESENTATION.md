# Combat HP and authoritative K.O. presentation

Implemented in the existing renderer HUD. No release publication or production deployment is part of this change.

## Integration and authority

The saved BattleScene uses `hudPrefab: null`, so `BomArenaHud` creates the approved HUD with the current skin.
`BomApprovedFighterCard` keeps its portrait, name, rescue/status placement and numerical HP binding. Only its HP
artwork is replaced. Shield/Ultimate visibility and the existing RAGE rules remain unchanged.

`GameManager.PlayBomAction.Present` still advances the existing `BomDamagePlan` at its authored contact times.
The new feedback reads the before/after **presentation HP** from that plan. It never calculates gameplay damage,
changes the BE total, changes the number of contacts or sends another signal. Overkill/blocked/zero loss produces
no fictitious HP damage number. Values retain centi precision (`1` centi displays `0.01`).

The contact watermark `(matchId, actionId, visual hit index)` suppresses duplicate cosmetic reactions. Storage
is bounded to 64 actions; existing Socket.IO inbox sequencing continues to reject duplicate/retired events.
Both YOU and OTHER execute this same visual code. Animation signal authorization is unchanged.

Snapshots synchronize HP and clear damage numbers/trails without replaying feedback. Same-action promotion keeps
the contact watermark and existing combat timeline, so future contacts can still display normally. An already
ended snapshot consumes the result quietly. A same-match snapshot leaves an active K.O. timeline running; it does
not reconstruct a cinematic that was never observed. A new match resets the presentation state.

## HP layers and motion

- 600-unit-wide bars retain the existing placement; the default visible height is 36 at the 1920x1080 design size.
- A fills from its left edge; B fills from its right edge. Both directions are configurable.
- Thin frame, dark empty fill, cream damage trail, current HP, lost-section white flash, upper-edge highlight,
  optional quarter dividers and independent numerical text.
- Main HP uses 0.15 s EaseOutCubic; the trail holds 0.4 s then follows over 0.45 s EaseInOutCubic.
- Consecutive hits retarget from the current visual value and extend the hold. No competing property tweens.
- Healing synchronizes separately, without revealing a false damage trail; the existing heal VFX stays active.
- A hit scales/shakes only the bar's visual child; it never moves the portrait, name or neighboring resources.
- Amber/red thresholds default to 50%/25%; a restrained pulse is limited to positive HP below 10%.
- Zero HP makes the main layer exactly empty. Maximum HP always comes from the current server state.
- Twelve warm damage labels are reused on a nested canvas, with per-hit color/scale/rise/fade. Pool saturation
  recycles slots; six separated positions per fighter prevent stacked text during rapid hits. No text objects
  or RenderTextures are instantiated on impact.

## K.O. timeline

Only an observed `MATCH_ENDED` with `reason` or `endReason` equal to `KO` and winner `A` or `B` starts it.
An interpolated bar reaching zero, DYING, draw, cancellation, disconnect or TIMEOUT cannot start K.O.

| Phase | Default time | Presentation |
|---|---|---|
| Impact | 0–0.12 s | Strong loser-bar reaction, brief translucent warm flash, existing final-hit scene/VFX |
| Entrance | 0.12–0.40 s | Bold outlined italic K.O.; 1.95 → 0.93 → 1.07 → 1 scale; short local type shake |
| Hold | 0.40–1.60 s | Clear K.O., authoritative winner caption, restrained dim and existing procedural impact rays |
| Exit | 1.60–2.30 s | Short rise/scale/fade, clear overlays, hand off to the existing winner notice |

The existing defeat/down pose and victory behavior are retained. The overlay uses the HUD's unscaled update and
does not change camera transforms/FOV, `Time.timeScale`, encoder scheduling or the networking/event queue.

### Final-contact hold and slow follow-through (2026-12-28)

The last authored contact that reduces server-planned presentation HP from positive to zero requests a local
`BattleImpactFeedback` envelope: **0.16 s held contact pose → 1.15 s at 22% speed → 0.25 s smooth recovery**.
It drives the existing shared pair clock; it never pauses the Unity Player, socket, heartbeat, HUD, audio mix,
capture or encoder. Ordinary nonfinishing/heavy contact timing stays on its existing path. No camera zoom,
new animation clip or global time-scale mutation is added.

`BomCombatPresentationSettings` exposes `finishingMotion`, `finishingFreezeSeconds`, `finishingSpeed`,
`finishingSlowSeconds` and `finishingRecoverySeconds`. These are independent of optional visual accents.
Zero HP authorizes only this impact reaction; the K.O. lettering and winner still require server `reason=KO`.
Revival, cancellation and snapshots remain authoritative.

The entire real-time envelope must fit spare action-deadline time after conservative motion/recovery and signal
reserves. Short deadlines proportionally shrink the window; less than 0.12 s spare skips it. Contact publication
still occurs immediately at the authored hit; normal near-turn-end and completion continue on the shared clock.
An early DYING/result may retain the already-running finishing pair instead of jumping straight to its down pose.
The server result is applied immediately, including HUD K.O.; victory starts once follow-through finishes.
No contact is rewound/replayed. The normal animation-ended acknowledgment cannot cut off this accepted result
tail; timeout/new match/scene teardown or a replacement snapshot cancels it normally.

The YouTube 29–31 s reference still could not be opened. Timing above follows the user's explicit description
of a short frozen beat followed by slow motion; frame-exact matching to the video is not claimed.

Run **Tools → Battle → Combat HUD → Validate KO Hit-stop and Slow Motion** for isolated pair checks.
The independent .NET envelope check passed 4,850 assertions at multiple frame cadences/budgets and measured
0 B over 10,000 timing cycles. Runtime and Editor C# compilation passed. Actual BE deadlines, final poses,
perceived timing and Player/FE behavior must also be checked in combat before publishing a new release.
The compiled hook check also confirms the visual tail runs after BE dispatch and owns no new network signals,
global pause or GPU waits. After the open Editor recovered, the six real-pair scenarios passed **100 assertions**:
identical held hand poses, slow follow-through, deadline skips, deduplication and early server K.O. retention.
No Editor process was killed or unsaved scene discarded to run them.
Local reports: `Logs/KoFinisher.PureTests-20261228.txt`, `Logs/KoFinisher.RuntimeCompile-20261228.txt`
and `Logs/KoFinisher.EditorCompile-20261228.txt`. Native pair results are in
`Temp/FrankRetarget/FinishingMotion/validation.txt`.

Additional files for this change: `BomFinishingMotion.cs`, `BattleImpactFeedback.BomFinisher.cs`,
`GameManager.BomFinisher.cs` and `BomFinishingMotionValidation.cs`. Existing `BattleImpactFeedback`,
`GameManager.BomAction`, `GameManager.Bom`, `GameManager.Update` and the presentation settings supply the hooks.
No native FFI, deployment or previously published ZIP is modified.

The existing `ko_impact` and `heavy_swing` SFX groups supply impact and entrance whoosh, using the prewarmed voice
pool and each group's existing AudioMixer output. Volume is bounded; no reference-video audio was copied.
They enter the normal Unity game mix and existing LiveKit audio capture. Actual output needs runtime verification.

## Runtime hierarchy

```text
Existing battle Canvas
  BOM information text
    Approved HUD 1920x1080
      Approved fighter A / B
        existing portrait + frame + standalone name
        Combat HP [nested Canvas]
          HP visual reaction
            Outer frame / Empty health
            HP layers
              Delayed damage trail / Current HP / Lost HP flash
              Upper edge highlight / optional dividers
          Authoritative HP value
        existing rescue / resources / condition
      Pooled HP damage numbers [nested Canvas, fixed labels]
      Match READY FIGHT [unchanged]
      Authoritative K.O. cinematic [nested Canvas]
        Temporary background dim / Brief final-impact flash
        Optional pooled impact rays
        K.O. typography / Authoritative winner
```

Layout is built once with the existing runtime HUD factory; no separate demo scene, imported artwork, new shader,
material instantiation, post-processing dependency or extra per-bar Update loop is required. Standard UI materials
and the existing `BattleKoBurstGraphic` are reused. Portrait/name/resource assets are not reimported or replaced.

## Inspector and review

Run **Tools → Battle → Combat HUD → Select Presentation Settings**. The reusable asset is
`Assets/Resources/Bom/CombatPresentation.asset`; runtime loads it automatically. `BomArenaHud` also accepts an
explicit override. Change colors, fill directions, geometry, timings, thresholds, damage pool/font/lifetime,
K.O. caption/font/scale/phases, sound volume and optional accents there.

For CPU-only renderers, `cinematicFx=false` removes dim/flash/rays/type shake while retaining essential HP, damage
numbers, K.O. typography and result transition. It does not change rendering/encoder selection or stream settings.

Run **Tools → Battle → Combat HUD → Validate and Capture HP + KO (Offline)** in Edit Mode.
The check creates isolated preview content, preserves the open scene and writes its report/screenshots to
`Temp/FrankRetarget/CombatPresentation/`. It never opens a BE socket, joins LiveKit, saves BattleScene or deploys.

## Capture and performance acceptance

The current LiveKit Game View capture includes the Canvas and these nested canvases before the existing GPU
orientation/readback path. No capture/native/encoding code is modified by this change. Existing three-layer
resolution/bitrate policy, Windows orientation correction and Linux AUTO/NVENC/software behavior are retained.
Offline camera previews cover 1920x1080, 1280x720 and 854x480; they do not prove negotiated outgoing layers.

Profiler markers `BOM.HP` and `BOM.KO` identify presentation cost. The warmed Editor microbenchmark reports managed
allocation and CPU update p50/p95/p99; it excludes Canvas rebuild, rendering, GPU work, encode, network and FE.
Do not interpret it as a 60 FPS benchmark or as a before/after full-player comparison.

Before release approval, measure the previous build and this source revision on the same machine/settings for
idle, normal combat, heavy VFX, both K.O. sides and consecutive matches. Correlate `[StreamingPerf]` and
`[StreamingWebRTC]` UTC windows with the decisive hit. Record render/capture/FFI/encode FPS, frame p95/p99, GC,
Canvas.BuildBatch/SendWillRenderCanvases CPU time, encode latency, audio continuity and FE decoded/rendered FPS.
Confirm three actual RID dimensions/counters and correct image orientation at each layer.

**PENDING runtime acceptance:** Windows target Player/FE, Linux GPU NVENC, Linux CPU software encoding, LiveKit
audio/video, heavy-VFX frame-time comparison and real primary/standby promotion near the final hit. No production
runtime performance or network success is claimed by the offline checks.

The Facebook HP reference and YouTube K.O. reference could not be accessed by the research tool. The supplied
written behavior/timings were used. No claim is made that their video frames or audio were reviewed.

## Files in this change

Existing runtime integration files:

```text
Assets/Scripts/Core/GameManager.Bom.cs
Assets/Scripts/Core/GameManager.BomAction.cs
Assets/Scripts/UI/BomArenaHud.cs
Assets/Scripts/UI/BomArenaHud.MatchStart.cs
Assets/Scripts/UI/BomApprovedHudView.cs
Assets/Scripts/UI/BomApprovedFighterCard.cs
Assets/Scripts/Vfx/BomSkillEffects.cs
Assets/Scripts/Audio/BattleSfxPlayer.cs
```

New implementation/configuration files (with their Unity `.meta` files):

```text
Assets/Scripts/UI/BomCombatPresentationSettings.cs
Assets/Scripts/UI/BomCombatPresentationGate.cs
Assets/Scripts/UI/BomHealthMotion.cs
Assets/Scripts/UI/BomHealthBarView.cs
Assets/Scripts/UI/BomDamageNumbers.cs
Assets/Scripts/UI/BomKoCinematic.cs
Assets/Scripts/UI/BomKoCinematic.Layout.cs
Assets/Scripts/UI/BomArenaHud.Combat.cs
Assets/Resources/Bom/CombatPresentation.asset
Assets/Editor/BomCombatPresentationValidation.cs
Assets/Editor/BomCombatPresentationValidation.Hud.cs
Assets/Editor/BomCombatPresentationValidation.Capture.cs
```

Documentation: this file. No saved scene, character model, animation, encoder, streaming policy, dependency,
network or deployment file is rewritten. Existing uncommitted work is retained.

## Local verification result

The offline Editor run passed **163 assertions** covering retargeting/monotonic damage, multi-hit totals and
acknowledgments, precision/clamping, zero/blocked hits, healing, snapshots, promotion watermarks, duplicates,
both KO winners, late join, timeout/draw/cancellation, consecutive matches, CPU-friendly essential KO, mirrored
layout and mixer bindings. Twelve rendered preview images cover four visual states at all three resolutions.
These tests do not run actual failover servers, browser decoders or audio hardware. The images preview UI states;
they do not enact the complete final attack/death/victory animation sequence.

Warmed HUD update microbenchmark: **0 B over 2048 updates**, p50 **0.0034 ms**, p95 **0.0035 ms**, p99 **0.0036 ms**
on this Editor run. This is the animation-update path only, not end-to-end frame time. The raw measured report is
`Temp/FrankRetarget/CombatPresentation/validation.txt`; timings can vary between runs.

| Requested runtime metric | Previous production build | New production runtime |
|---|---|---|
| Render / capture / FFI / encoded / FE FPS | No new comparable measurement | Pending |
| Main-thread full-frame p95/p99 | Not measured for this task | Pending |
| Actual Canvas rebuild cost | Not measured | Pending Profiler capture |
| Heavy VFX / KO frame times | Not measured | Pending same-host combat benchmark |
| Live audio, NVENC, software encode, three RID counters | Existing implementation retained | Pending |

Runtime C# compilation and the Editor compilation both passed. Existing unrelated compiler warnings remain.
No new Player/release archive is produced or published by this source change.

## Source rollback

`Temp/CombatPresentation-20261211.patch` contains only this change, including new files/metas. Its reverse application
was checked locally without applying it. It retains the READY/FIGHT and Windows orientation work already present
before this task. Stop Play Mode and inspect/check the patch before rollback:

```powershell
git apply -R --check -- Temp/CombatPresentation-20261211.patch
if ($LASTEXITCODE -eq 0) { git apply -R -- Temp/CombatPresentation-20261211.patch }
```

If the check fails after later editing, merge the relevant hunks manually. Do not reset the working tree or copy
older complete files over unrelated edits. Production release artifacts and VPS instances remain unchanged.
