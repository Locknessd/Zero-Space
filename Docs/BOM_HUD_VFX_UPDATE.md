# Spreadsheet update: HUD and Cartoon FX

Source: `Untitled spreadsheet.xlsx`, clarified by the user on 2026-11-17.
Purchase buttons, tickets, coins and their animations belong to the website and are outside this Unity update.

## In-game presentation

- Keep the authored HP bars, portraits, fighter names and HP values.
- Add a blue **Shield** bar and an orange **Ultimate** bar below each HP bar.
- Shield uses the currently displayed server Block value, including animation-contact presentation updates.
  BE does not provide a shield capacity: maximum HP is its visual denominator. Values above that scale
  display a full bar and the complete numeric Shield value; they are never capped in the battle state.
- Ultimate uses server Energy/Threshold and Level. Its tip glows like a lit fuse, pulsing faster when full.
  This UI glow uses vertex colours and does not depend on scene lights or post-processing bloom.
- Replace the extra text-only status badges with pictogram + English label + remaining-turn badges.
  Beneficial statuses are green; harmful statuses are red. Keep Rescues, Turn and DYING/KO information.
- Hide the old rage widget while this HUD is installed to avoid duplicate Ultimate bars.
  Its original visibility is restored when the HUD is removed. The original HP geometry stays intact.

## Cartoon FX and lifetime

`Assets/Resources/Bom/StatusVfxCatalog.asset` references existing **Cartoon FX Remaster** prefabs.
The catalog exposes scale, height and colour for tuning in the Inspector.

| Status | Cartoon FX source |
|---|---|
| WEAKEN | Smoke Source Spiral |
| VULNERABILITY | Expression Angry, Frowns |
| ANTI_HEAL | Poison Cloud + Skulls, Purple |
| BURN | Fire |
| POISON | Poison Cloud + Skulls |
| BLEED | Blood, Fountain |
| ARMOR_BREAK | Expression Angry, Alt |
| ENERGY_DRAIN | Electrified 1 |
| CRIT | Expression Sparkles |
| BLIND | Expression Stun |
| HEAL | Magic Aura A, green, plus a rising green medical cross |

Each fighter has at most **three active world status VFX**. Distinct active kinds are selected by newest
`fromTurn`, with later array entries breaking ties. Repeated layers of the same kind share one effect.
All active statuses remain visible on the HUD, including those without a world VFX slot.
`fromTurn`, `untilTurn`, state replacement and KO determine visibility; no combat effect is calculated locally.

Healing is separate: `HEAL_APPLIED` restarts that fighter's single healing instance for 1.6 seconds by default.
Repeated healing clears/replays that instance and resets its timer. It never clears other status VFX.
State refreshes and ordinary status ticks do not retrigger healing. New matches clear the old effects.

The pool retains at most three status instances and one healing instance per fighter. Inactive status slots
can be replaced when kinds change. Particle counts are bounded; there is no per-frame prefab allocation.
Cartoon FX camera shake, extra lights, prefab audio and automatic destruction are disabled on these instances.
The healing aura keeps the package's foot glow; tall ribbon/trail emitters are disabled to keep the HUD clear.
Existing game audio, weapon/contact VFX, animations and server synchronization are unchanged.

The original Cartoon FX shaders, textures and materials are retained. Instance particle colours preserve
authored alpha/fade curves so multiple effects remain translucent. The small medical-cross mesh uses the
existing BOM VFX shader. No package prefab, source material or scene is modified.
Linux build compatibility: `CFXR.cginc` tests `defined(CFXR_URP)` and `defined(PASS_SHADOW_CASTER)` because
shader-importer variants define those markers without numeric values. This fixes OpenGL Core preprocessor errors.

## Verify and deploy

1. Wait for Unity import/compile.
2. Select **Tools → Streaming → BOM → Validate Spreadsheet HUD and Cartoon VFX**.
   It opens a temporary preview of the real BattleScene, sends no backend events and saves no scene changes.
3. Results: `Temp/BomSpreadsheetReview/validation.json`, preview: `hud-status-preview.png` in the same folder.
   Checks cover real material support, bar values, icon colours, the three-effect cap, pooled healing,
   status expiry, KO and match reset. Use the existing authored-HUD/weapon validation as an additional regression check.
4. Play from LoadingScene for an actual BE-driven battle. Check Shield/Ultimate, three concurrent statuses,
   repeated healing, expiry and the following match. Verify the result in the LiveKit viewer too.
5. **Rebuild the Linux Player** to deploy these C# scripts, catalog and referenced Cartoon FX assets. Upload the complete
   build output after stopping the old renderer; retain the VPS credentials/environment file.

This change does not alter Socket.IO, LiveKit room/track names, authentication, audio capture, encoding,
renderer startup flags or the Linux IME workaround. Editor previews do not establish VPS performance.

Recorded on 2026-11-17 in Unity 6000.4.0f1: C# compilation passed, **97 HUD/VFX checks** and
**85 authored-HUD/weapon regression checks** passed. See [validation](BomHud/VALIDATION.json) and
[the rendered preview](BomHud/hud-status-preview.png).
Linux x86_64 Player was rebuilt on 2026-11-17 with OpenGL Core/Mono, with no compiler/shader errors.
Artifact: `Builds/BomRenderer-Linux-HudVfx-20261117.zip`. The Player has not been run on the VPS in this session.

## Files

| Area | Files |
|---|---|
| Existing HUD integration | `BomArenaHud.cs`, `BomArenaHud.Layout.cs`, `BomStatusLabels.cs` |
| Bars, icons, fuse glow | `BomResourceBars.cs`, `BomHudIcon.cs`, `BomHudGlow.cs` |
| Bounded Cartoon FX lifecycle | `BomStatusVfx.cs`, `BomCartoonEffect.cs`, `BomParticleTint.cs` |
| Asset references and tuning | `BomStatusVfxCatalog.cs`, `Resources/Bom/StatusVfxCatalog.asset` |
| Healing event routing only | `BomSkillEffects.cs`, the presentation call in `GameManager.Bom.cs` |
| Editor setup/checks | `BomStatusVfxSetup.cs`, `BomStatusPresentationValidation*.cs`, `BomRendererReviewValidation.cs` |

No production credential/configuration file, prefab or scene is changed by this update.
