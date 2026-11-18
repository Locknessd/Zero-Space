# BOM Arena UI v2 — approved angular minimal design

A production-friendly Unity HUD image kit, **not** a UI coding package. All 50 production sprites are newly authored from clean vector source (not cropped from a raster mockup).

## What is delivered
- **50 original PNG RGBA sprites**, each exactly **2× logical resolution** in its spec.
- **50 editable SVG sources** in `source/` with geometry/gradients; they were used to render PNGs.
- `previews/hud_preview_1920x1080.png` gameplay preview, composed from the actual exported sprite files.
- `previews/hud_preview_960x540.png` downsample of that exact preview (no layout alterations).
- `previews/hud_overlay_1920x1080.png` HUD and sample text on transparent background.
- `previews/hud_state_test_1920x1080.png` conditional DYING sample / long name QA.
- `previews/nine_slice_test.png` chip widths 200 and 400 logic.
- `previews/asset_contact_sheet.png` full index.
- `ui_manifest.json` sizes, padding, border and fill metadata.
- `layout.json` coordinates at **1920×1080**, origin top-left.
- `typography.json` text styles.

## Unity assembly (without writing gameplay code)
1. Import `sprites/` PNGs with Texture Type `Sprite (2D and UI)`, Compression `None`, Alpha Is Transparency ON, Mip Maps OFF, and Filter `Bilinear`.
2. Canvas: `Canvas Scaler → Scale With Screen Size`, Reference Resolution **1920×1080**; maintain aspect ratio 16:9. Do not stretch one axis.
3. Set each sprite's UI RectTransform to the **logical size** in `ui_manifest.json`; PNG files have twice that resolution.
4. Build panels/avatars/bars at positions from `layout.json`. Avatar frame has a **transparent hole**; the separately supplied mask clips the dynamic portrait. Preview portraits are **not** production sprites.
5. Put background/fill/frame for every bar at **identical RectTransform coordinates and size**. Mask/crop the fill horizontally; do **not** set width scale or stretch the filled sprite. The fill region is in `ui_manifest.json`.
6. Dynamic text: build with TextMeshPro using `typography.json`. The sprites have **no names, values or number text baked in**.
7. For statuses, set background image `Sliced` with the verified 9-slice border (metadata is in PNG SOURCE PIXELS). Keep each chip at height 64 logic, stretch width 200–400, place icon and dynamic text separately. Multiple statuses must wrap upward from the bottom.
8. Dynamic notice and KO/DYING: show one corresponding notice background, add TMP text on top. Do not show a large persistent match notice.
9. Keep livestream platform controls (LIVE/1080p/FPS) outside of the Unity HUD.

## Explicit important rules
- The following is **logical display space**, not source texture pixels: 1920×1080, A avatar 176×176 at (28,24), name 600×52 at (220,24), HP 600×56 at (220,84), shield 280×44 at (220,148), ultimate 308×44 at (512,148), rescue 176×44 at (28,208), TURN 216×64 at (852,24). Side B is mirrored across x=960 without reversing text.
- Example HP 600×56 logical is **1200×112 PNG**. A 600×56 sprite MUST NOT be squeezed into a 600×18 box.
- Statuses are only on screen while active; they are *not interactive buttons*.
- Portraits and gameplay are preview-only and not inside production sprites.

## Limitations
- This vector recreation matches the agreed **cyan/coral angular visual language**, but cannot exactly recover every hand-painted texture and light variation from the earlier flattened illustration.
- Compositing is provided as PNG examples and metadata; no Unity scene or prefab is included.
