using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BomRendererValidation
{
    private const string RequestPath = "Temp/BomRendererValidation.request";
    static BomRendererValidation() => EditorApplication.update += CheckRequest;

    private static void CheckRequest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
        File.Delete(RequestPath);
        Export();
    }

    [MenuItem("Tools/Streaming/BOM/Validate and Export Animation Mapping")]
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
            if (!bank) throw new InvalidOperationException("Missing battle presentation timeline.");
            var rows = new JArray();
            foreach (var side in new[] { PlayerUI.Side.Left, PlayerUI.Side.Right })
            {
                for (int slot = 0; slot <= 10; slot++)
                {
                    var move = game.BomMove(side, slot == 10 ? (int?)null : slot);
                    if (move == null || !move.IsValid)
                        throw new InvalidOperationException("Missing valid move: " + side + " slot " + slot);
                    float duration = BomAnimationTimeline.Duration(move);
                    var profile = bank.FindMove(move);
                    var contacts = BattleHitDamageSequence.ContactTimes(profile, duration);
                    if (contacts.Length == 0)
                        throw new InvalidOperationException("Missing authored contacts: " + side + " " + move.moveName);
                    rows.Add(new JObject {
                        ["side"] = side == PlayerUI.Side.Left ? "A" : "B",
                        ["slot"] = slot == 10 ? JValue.CreateNull() : new JValue(slot),
                        ["kind"] = slot == 10 ? "ULTIMATE" : "ATTACK", ["animation"] = move.moveName,
                        ["hitCount"] = contacts.Length, ["contactSeconds"] = new JArray(contacts),
                        ["motionMs"] = Math.Round(duration * 1000),
                        ["receiverRecoveryMs"] = Math.Round((move.sourcePair?.getUp
                            ? move.sourcePair.getUp.length : move.getUpAnim ? move.getUpAnim.length : 0) * 1000),
                        ["attackerRecoveryMs"] = Math.Round((move.sourcePair?.attackerGetUp
                            ? move.sourcePair.attackerGetUp.length : 0) * 1000)
                    });
                }
            }
            report["status"] = "PASS";
            report["scope"] = "Offline asset mapping; not a live match or network/video test.";
            report["rows"] = rows;
            File.WriteAllText("Temp/BomAnimationMapping.json", report.ToString());
            Debug.Log("[BOM] PASS: 22 animation mappings/contact profiles exported to Temp/BomAnimationMapping.json.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.Message;
            File.WriteAllText("Temp/BomAnimationMapping.json", report.ToString());
            Debug.LogError("[BOM] Animation mapping validation failed: " + exception.Message);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
