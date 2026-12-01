# PairATest hand target authoring

The base asset is `Assets/MoCapCentral/MC_GreetTalk/Animations/Greet/MCU_am_StandConv_Greet_01_ShakeHands_PairATest.anim`.
The controller overrides its right hand at evaluation time. It does not bake or rewrite `.anim`/FBX data.

## Open the offline test

1. Let Unity compile, then use **Tools > Animation > Hand Target > Create PairA Test Scene**.
2. Open the newly selected scene on its own. Save your current scene when Unity prompts.
3. Press Play. Select **Hand Target PairA Test** in the Hierarchy.
4. Adjust `blendWeight`, `frequency`, the stroke endpoints, `positionSmoothTime` and wrist rotation in the Inspector.
5. Select **Pelvis Anchor** and use the Scene move/rotate tools. Its local **green Y axis** is the stroke axis.
6. Stop Play before authoring permanent settings, or copy the component values during Play and paste them afterward.

The preview has no backend, GameManager, Socket.IO or LiveKit components. Creating it preserves open battle scenes,
their unsaved changes, the original model, the original handshake and the PairATest clip.
Repeated creation uses new asset names instead of overwriting previous authoring work.

## Main settings

| Field | Meaning |
| --- | --- |
| `pelvisAnchor` | Parent under the animated hips. Move near the desired lower-torso contact point. |
| `minStrokeOffset` / `maxStrokeOffset` | Endpoints measured along the anchor's local Y, scaled by its Transform. |
| `frequency` | Full outbound-and-return cycles per second. Zero holds the current phase. |
| `strokeCurve` | Position easing of each half-cycle. Default zero endpoint tangents smooth the turnaround. |
| `positionSmoothTime` | SmoothDamp time for the local stroke; zero disables position smoothing. |
| `handRotationOffset` | Pitch/yaw/roll relative to the anchor. Tune for the Avatar's actual palm/bone axes. |
| `wristFlexAngle` | Optional pitch around anchor local X, synchronized with the cycle. Zero disables it. |
| `blendWeight` / `blendSmoothTime` | Amount and transition time of the right-hand override. Zero restores base motion. |
| `rotationWeight` | Orientation influence, multiplied by the overall blend. |
| `elbowHint` | Optional Transform to guide the elbow if its natural bend direction is unsuitable. |
| `baseClipFilter` | Restricts this override to PairATest on the selected Animator layer. Empty means any clip. |
| `gripPose` / `gripWeight` | Avatar-specific right finger rotations, blended with the same hand weight. |

Green/orange endpoint spheres and a cyan line show the actual stroke. Magenta shows the runtime target.
Gizmos represent the requested position; physical reach and the Avatar's arm length determine the solved hand position.
The axis follows the current animated anchor pose. Smoothing runs once per host frame, without per-frame arrays/LINQ.

## Attach to another character

Attach `HandTargetRetargetController` to the character root, assign its Humanoid `animator` and `pelvisAnchor`,
and enable **IK Pass** on Animator layer `ikLayerIndex` (default Base Layer / 0).
The controller adds/reuses a small relay on the actual Animator GameObject, so a child Animator works too.
Only one such controller may own a given Animator. Missing anchors yield zero hand IK influence.

Use the component context menu **Create Humanoid Grip Preset** to regenerate the approximate cylindrical finger pose
for a different Avatar. Palm direction and grip/contact still need visual review on the actual character.
Use **Capture Current Right Finger Pose** after authoring a custom pose to retain its finger rotations.

`OnAnimatorIK` requires a valid Humanoid Avatar, an enabled Animator, and a controller layer with IK Pass.
For a custom playable, the host must request `AnimationClipPlayable.SetApplyPlayableIK(true)`.
The existing battle `FrankTestActor.StartGraph` explicitly sets that option to **false** and later retargets its source
pose. This task does not alter that shared battle pipeline. Merely adding this component to a live battle fighter
does not integrate it into that custom sampler. Use the isolated test scene to author and validate this override.

Native references:
- https://docs.unity3d.com/6000.4/Documentation/ScriptReference/MonoBehaviour.OnAnimatorIK.html
- https://docs.unity3d.com/6000.4/Documentation/ScriptReference/Animator.SetBoneLocalRotation.html
- https://docs.unity3d.com/6000.4/Documentation/ScriptReference/Animations.AnimationClipPlayable.SetApplyPlayableIK.html

## Validation

Use **Tools > Animation > Hand Target > Validate Offline** outside Play Mode.
Results are written to `Logs/HandTargetRetargetValidation.txt`. This uses the imported Avatar in an isolated scene,
checks stroke endpoints/continuity, actual IK callbacks, target reach, grip scope, clip filtering, blend, pause,
missing anchors and relay rebinding. It does not connect to a backend or publish a stream.

Final acceptance requires Play Mode review on the actual target character, including moving/rotating the pelvis,
turning the blend down to zero, setting frequency to zero, and watching elbow/finger contact through a full loop.
No Linux rebuild, production deployment or automatic activation in combat is performed by this authoring tool.
