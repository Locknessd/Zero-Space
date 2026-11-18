using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BomWeaponValidation
{
    private const string Request = "Temp/BomWeaponValidation.request";
    static BomWeaponValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || !File.Exists(Request)) return;
        File.Delete(Request);
        Export();
        BomWeaponVfxPreview.Render();
    }

    [MenuItem("Tools/Streaming/BOM/Validate 10 Weapons and Export BE Manifest")]
    public static void Export()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        var report = new JObject();
        try
        {
            var game = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<GameManager>(true)).FirstOrDefault();
            if (!game) throw new InvalidOperationException("BattleScene has no GameManager.");
            var bank = game.battleSfx ? game.battleSfx.bank : game.battleVfx ? game.battleVfx.timeline : null;
            if (!bank) throw new InvalidOperationException("No authored hit timeline bank.");
            var shader = Resources.Load<Shader>("Bom/BomVfx");
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("BOM VFX shader is missing or has compiler errors.");
            var all = new JArray();
            foreach (var side in new[] { PlayerUI.Side.Left, PlayerUI.Side.Right })
            {
                var rows = new JArray();
                foreach (BomWeaponId id in Enum.GetValues(typeof(BomWeaponId)))
                {
                    var pool = Array.Find(game.bomWeaponPools, p => p != null && p.weaponId == id);
                    if (pool == null) throw new InvalidOperationException("Missing weapon pool " + id);
                    var moves = game.BomMoves(side, id).ToArray();
                    if (moves.Length != pool.animations.Distinct().Count())
                        throw new InvalidOperationException("Invalid/wrong weapon/missing move in " + side + " " + id);
                    foreach (var move in moves)
                    {
                        if (move.sourcePair == null || !move.sourcePair.Valid)
                            throw new InvalidOperationException("Missing authored pair: " + move.moveName);
                        var times = BattleHitDamageSequence.ContactTimes(bank.FindMove(move),
                            BomAnimationTimeline.Duration(move));
                        if (times.Length == 0) throw new InvalidOperationException("No contacts: " + move.moveName);
                        rows.Add(new JObject {
                            ["weaponId"] = (int)id, ["animationId"] = move.moveName,
                            ["hitCount"] = times.Length, ["contactSeconds"] = new JArray(times),
                            ["estimatedTotalMs"] = Mathf.CeilToInt(BomAnimationTimeline.EstimatedTotal(move) * 1000)
                        });
                    }
                }
                string name = side == PlayerUI.Side.Left ? "A" : "B";
                Directory.CreateDirectory("Docs/BomWeapons");
                File.WriteAllText("Docs/BomWeapons/manifest-" + name + ".json", rows.ToString());
                all.Add(new JObject { ["side"] = name, ["animations"] = rows });
            }
            report["status"] = "PASS";
            report["weapons"] = 10;
            report["sides"] = all;
            report["scope"] = "Actual scene assets, authored contacts and shader import. No live match was started.";
            Debug.Log("[BOM] PASS: 10 weapon pools on both fighters; manifests written to Docs/BomWeapons.");
        }
        catch (Exception e)
        {
            report["status"] = "FAIL";
            report["error"] = e.Message;
            Debug.LogError("[BOM] Weapon validation failed: " + e.Message);
        }
        finally
        {
            File.WriteAllText("Temp/BomWeaponValidation.json", report.ToString());
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
