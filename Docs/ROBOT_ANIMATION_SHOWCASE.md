# Robot animation clips

Capture uses a separate Unity Editor preview scene and the default robot Humanoid
from `Assets/Hovl Studio/White mage spells/Demo scene/Demo scene files/Character.fbx`.
The owned copy is `Assets/AnimationShowcase/RobotHumanoid.fbx`.

## Output

`GeneratedAssets/RobotAnimationShowcase/20261119/Clips` contains one MP4 for each
unique attack used by the battle's current weapon pools, plus the active Ultimate.
The two fighters share these moves; each unique move is recorded once.

- 1920 × 1080, 16:9, 60 FPS, H.264 MP4.
- Side view, fixed camera rotation, full body, tracking the performer including airborne motion.
- One robot performs the attack into empty space with the authored weapons,
  animated weapon ribbons, Cartoon FX air accents and muzzle flashes.
- Each clip includes 0.45 seconds before the action and 0.75 seconds after it.
- Video only; no soundtrack or microphone recording.
- Long spear throws can leave the view; the camera keeps the performer in frame.
- These are offline renders. The output frame rate does not measure live streaming performance.

## Repeat capture

1. Use Edit mode. Leave the main battle scene open; it is not saved or replaced.
2. Set `FFMPEG_PATH` before starting Unity if FFmpeg is not at the local fallback path
   shown in `RobotAnimationShowcase.Capture.cs`.
3. Run **Tools → Animation Showcase → Audit active attacks and default robot**.
4. Run **Render robot attack previews** and inspect the PNG files.
5. Run **Record each active attack to MP4**.

`Recording.json` reports progress, actual rendered frame counts and VFX cue counts.
`Audit.json` records the source clips, drivers and attack tracks read from BattleScene.
`Thumbnails` contains one rendered contact frame per move.

Capture runs without Play mode, Socket.IO, LiveKit or a match. It uses temporary
instances of the existing animation drivers and calibrates them to the robot.
Each recorded frame bakes the current skinned pose into reused preview mesh buffers.
This avoids Editor GPU-skinning cache reuse between manual camera renders, so the
body and rigid weapons use the same animation sample. Rendering still uses the GPU;
this offline skinning step does not change the game's runtime rendering or capture pipeline.
The source scene, characters, weapon assets, game materials and combat logic are not edited.
Any material texture adaptation and muzzle flare material exist only in the preview scene.

To cancel, write `stop` into `Temp/RobotAnimationShowcase.request`.
The recorder releases preview scenes, PlayableGraphs, render targets, generated materials,
mesh buffers and its FFmpeg process on completion or an error. No Linux rebuild is needed.
