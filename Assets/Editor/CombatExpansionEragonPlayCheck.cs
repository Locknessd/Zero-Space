using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FrankRetarget.Editor
{
    [InitializeOnLoad]
    public static class CombatExpansionEragonPlayCheck
    {
        const string Output = "GeneratedAssets/CombatExpansion/EragonStanding/PlayMode.txt";
        static readonly StringBuilder Report = new StringBuilder();
        static GameManager game;
        static FrankBattlePairPlayback pair;
        static CombatExpansionEragonSetup.MotionProbe[][] probes;
        static int[] samples;
        static bool running, launched;
        static int step, frame, completed, contacts;
        static int visualContacts;
        static string effectError;
        static double began;
        static Vector3 leftPosition, rightPosition;
        static bool localInput;
        static bool runInBackground;
        static float captureDeltaTime;

        static CombatExpansionEragonPlayCheck()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += state =>
            {
                if (running && state == PlayModeStateChange.ExitingPlayMode)
                    Finish("Play Mode exited before the motion check finished.");
            };
        }

        public static void Begin()
        {
            if (!EditorApplication.isPlaying || running)
                throw new InvalidOperationException("Run once in BattleScene Play Mode.");
            game = BattlePresentationWorkbench.Battle();
            if (!game.IsReadyForBattleEvents || game.IsEventQueueBusy || game.IsAnimationTestMode)
                throw new InvalidOperationException("Requires an idle ready battle outside the animation browser.");
            leftPosition = game.leftCombat.Animator.transform.position;
            rightPosition = game.rightCombat.Animator.transform.position;
            localInput = game.enableLocalInputTesting;
            game.enableLocalInputTesting = false;
            runInBackground = Application.runInBackground;
            captureDeltaTime = Time.captureDeltaTime;
            Application.runInBackground = true;
            Time.captureDeltaTime = 1f / 60;
            Report.Clear();
            Report.AppendLine("RUNNING: Eragon source and visible bone motion through the animation browser.");
            step = 0;
            frame = -1;
            launched = false;
            running = true;
            began = EditorApplication.timeSinceStartup;
            game.battleVfx.ContactOccurred += Contact;
            game.battleVfx.EffectPlayed += Effect;
            Write();
        }

        static void Contact(BattleVfxPlayer.Impact impact)
        {
            if (running && launched && impact.move.moveName == CombatExpansionEragonSetup.ActionId)
                contacts++;
        }

        static void Effect(string cue, GameObject effect)
        {
            if (!running || !launched || cue != "heavy_hit")
                return;
            var source = step % 2 == 0 ? game.leftCombat : game.rightCombat;
            var active = source.SourcePlayback;
            if (!active || active.Move.moveName != CombatExpansionEragonSetup.ActionId)
                return;
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CombatExpansionEragonSetup.WhiteBloodPath);
                bool hasTip = active.AttackerActor.TryGetSourceWeaponTip(out Vector3 position, out Vector3 direction);
                float distance = Vector3.Distance(effect.transform.position, position);
                float alignment = Vector3.Dot(effect.transform.forward, direction);
                if (!hasTip || distance > .0001f || alignment < .999f)
                    throw new InvalidOperationException($"Invalid Eragon contact origin: effect={effect.name}; " +
                        $"tip={hasTip}; distance={distance:F6}; alignment={alignment:F6}.");
                var director = game.battleVfx.ultimate;
                if (director && director.Directing(active))
                {
                    var paths = effect.GetComponentInParent<MeshFilter>();
                    if (!effect.transform.IsChildOf(director.transform) || !paths || !paths.sharedMesh ||
                        !paths.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported)
                        throw new InvalidOperationException("Eragon contact has no directed VFX renderer.");
                    visualContacts++;
                    return;
                }
                if (!prefab || effect.name != prefab.name + "(Clone)")
                    throw new InvalidOperationException("Missing Eragon weapon-tip prefab.");
                var systems = effect.GetComponentsInChildren<ParticleSystem>();
                if (systems.Length == 0 || systems.Sum(system => system.particleCount) == 0)
                    throw new InvalidOperationException("White-blood contact burst was empty.");
                foreach (var system in systems)
                {
                    var main = system.main;
                    var material = system.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                    if (main.loop || main.simulationSpace != ParticleSystemSimulationSpace.World ||
                        main.startColor.color != Color.white || material.GetColor("_BaseColor") != Color.white ||
                        !material.shader.isSupported)
                        throw new InvalidOperationException("White-blood particles have invalid color or simulation.");
                }
                visualContacts++;
            }
            catch (Exception error)
            {
                effectError = error.ToString();
            }
        }

        static void Tick()
        {
            if (!running || !EditorApplication.isPlaying || EditorApplication.isPaused || frame == Time.frameCount)
                return;
            frame = Time.frameCount;
            try
            {
                if (game.QueueError != null)
                    throw new InvalidOperationException(game.QueueError);
                if (effectError != null)
                    throw new InvalidOperationException(effectError);
                if (EditorApplication.timeSinceStartup - began > 90)
                    throw new TimeoutException("Eragon Play Mode motion check timed out.");
                if (!launched)
                {
                    if (step == 4)
                    {
                        Finish(null);
                        return;
                    }
                    Launch();
                    return;
                }
                var source = step % 2 == 0 ? game.leftCombat : game.rightCombat;
                var active = source.SourcePlayback;
                float cycleDuration = source.heavyCombatMoves
                    .Single(move => move.moveName == CombatExpansionEragonSetup.ActionId).attackAnim.length;
                int cycle = active ? Mathf.FloorToInt(active.SampleTime / cycleDuration) : 0;
                float phase = active ? active.SampleTime - cycle * cycleDuration : 0;
                if (active && active.Playing && active.Move.moveName == CombatExpansionEragonSetup.ActionId &&
                    cycle < CombatExpansionEragonSetup.RepeatCount && phase >= .1f && phase < .45f)
                {
                    if (!pair)
                    {
                        pair = active;
                        CombatExpansionEragonSetup.RequireGripCapsule(pair);
                        if (Mathf.Abs(pair.Duration - cycleDuration * CombatExpansionEragonSetup.RepeatCount) > .0001f)
                            throw new InvalidOperationException("Eragon live duration must contain five cycles.");
                        if (Quaternion.Angle(pair.AttackerActor.transform.rotation,
                            pair.ReceiverActor.transform.rotation) > .001f)
                            throw new InvalidOperationException("Eragon receiver facing was not reversed.");
                    }
                    if (probes[cycle] == null)
                        probes[cycle] = new[] { new CombatExpansionEragonSetup.MotionProbe(pair.AttackerActor),
                            new CombatExpansionEragonSetup.MotionProbe(pair.ReceiverActor) };
                    foreach (var probe in probes[cycle])
                        probe.Observe();
                    samples[cycle]++;
                }
                if (game.IsAnimationTestPlaying)
                    return;
                if (game.CompletedAnimationTests != completed + 1 || contacts != CombatExpansionEragonSetup.RepeatCount ||
                    visualContacts != CombatExpansionEragonSetup.RepeatCount)
                    throw new InvalidOperationException("Eragon must finish once with exactly five live contacts.");
                Report.AppendLine("PASS case=" + step + " five visual contacts aligned to the sampled weapon tip.");
                for (int index = 0; index < CombatExpansionEragonSetup.RepeatCount; index++)
                {
                    if (samples[index] < 2 || probes[index] == null)
                        throw new InvalidOperationException("Missing live motion samples for cycle " + (index + 1));
                    foreach (var probe in probes[index])
                    {
                        probe.RequireMotion();
                        Report.AppendLine("PASS case=" + step + " cycle=" + (index + 1) +
                            " samples=" + samples[index] + " " + probe.Summary);
                    }
                }
                if (game.leftCombat.IsBusy || game.rightCombat.IsBusy ||
                    !game.leftCombat.Animator.enabled || !game.rightCombat.Animator.enabled)
                    throw new InvalidOperationException("Eragon did not restore both visible Animators.");
                game.EndAnimationTestMode();
                step++;
                launched = false;
                Write();
            }
            catch (Exception error)
            {
                Finish(error.ToString());
            }
        }

        static void Launch()
        {
            bool reverse = step >= 2;
            game.leftCombat.Animator.transform.position = reverse ? rightPosition : leftPosition;
            game.rightCombat.Animator.transform.position = reverse ? leftPosition : rightPosition;
            var side = step % 2 == 0 ? PlayerUI.Side.Left : PlayerUI.Side.Right;
            var source = step % 2 == 0 ? game.leftCombat : game.rightCombat;
            var move = source.heavyCombatMoves.Single(m => m.moveName == CombatExpansionEragonSetup.ActionId);
            pair = null;
            probes = new CombatExpansionEragonSetup.MotionProbe[CombatExpansionEragonSetup.RepeatCount][];
            samples = new int[CombatExpansionEragonSetup.RepeatCount];
            contacts = 0;
            visualContacts = 0;
            effectError = null;
            completed = game.CompletedAnimationTests;
            if (!game.PlayAnimationTest(side, move))
                throw new InvalidOperationException("Animation browser rejected the registered Eragon move.");
            launched = true;
        }

        static void Finish(string error)
        {
            running = false;
            Application.runInBackground = runInBackground;
            Time.captureDeltaTime = captureDeltaTime;
            Report.AppendLine(error == null ? "PASS: four live cases, both roles and lane directions." : "FAIL: " + error);
            if (game)
            {
                game.battleVfx.ContactOccurred -= Contact;
                game.battleVfx.EffectPlayed -= Effect;
                game.EndAnimationTestMode();
                game.leftCombat.Animator.transform.position = leftPosition;
                game.rightCombat.Animator.transform.position = rightPosition;
                game.enableLocalInputTesting = localInput;
            }
            Write();
        }

        static void Write()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output, Report.ToString());
        }
    }
}
