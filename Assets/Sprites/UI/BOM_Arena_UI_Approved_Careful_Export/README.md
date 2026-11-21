# BOM ARENA — CHAMFERED APPROVED-STYLE HUD ASSET PACK

This is a re-export of the approved cyan/coral **angled/chamfered HUD** from the user-supplied reference, not a new UI concept. It retains the flatter luminous HP style and icon + English text status chips along the bottom.

## Folder guide
- `sprites/avatar/` — A/B avatar frames, a separate empty/hollow variant and white alpha mask. Put the dynamic portrait behind the frame.
- `sprites/panels/` — name backgrounds, rescue and secondary value panels, directional decorative slashes.
- `sprites/bars/` — health/shield/ultimate BGs, full fills, halo and ultimate highlight separately. Set fill by masking/cropping in Unity.
- `sprites/status_chips/` — blank red/green/blue angled chip backgrounds in 3 lengths.
- `sprites/status_icons/` — 20 status icons, both original crops and uniform 256×256 square RGBA PNGs.
- `sprites/notices/` — TURN, KO, DYING, waiting and result notices; blank notice panels also provided.
- `source/reference_sheets/` — original generative *raster* sheets used to isolate each component, for independent comparison and re-cropping.
- `previews/` — approved reference, assembly preview, dark contact sheets, transparent demo overlay.
- `background/` — illustrative scene generated separately; not an extraction from the original Unity gameplay.
- `ui_manifest.json` — individual asset metadata and 9-slice hints.

## Import into Unity without scripts
1. Copy the `sprites/` PNG folders into the Unity Assets directory. Set Texture Type to `Sprite (2D and UI)` and enable Alpha Is Transparency.
2. Use a Canvas set to Scale With Screen Size and reference size 1920×1080, then verify at 1280×720.
3. Keep HP/Shield/Ultimate text dynamic in Unity. Use the full bar fill PNG with Image Filled / mask. Do not stretch just the filled portion.
4. A/B fighter avatar images are dynamic and must remain separate from the frame and mask.
5. Status chips are visual elements (not buttons): place icon PNG plus English label/remaining turns text on blank chip. Don't display all icons simultaneously; allow flow wrapping.
6. Match notices are short-lived. Note: the supplied source notice art has some text pre-rendered; use a blank notice background if you need dynamic wording.

## Quality / limitations
- This pack uses real RGBA sprite files, not cropped images with fake checkerboard transparency. Alpha noise from the source artwork has been reduced for clean import while maintaining the original raster neon look.
- The source was a set of raster-generated art sheets, so the export is a best-effort faithful re-cut, **not the original designer's vector layers**.
- Some decorative slash accents overlap or originate near other artwork in the source; keep only those needed in the final composition.
- Preview scene is illustrative: for production, put sprites on top of your own Unity gameplay camera, not the preview backdrop.
