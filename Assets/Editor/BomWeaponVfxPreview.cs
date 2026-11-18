using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Isolated GPU previews, without opening/saving/changing the user's active scene.</summary>
public static class BomWeaponVfxPreview
{
    [MenuItem("Tools/Streaming/BOM/Render 10 Weapon VFX Previews")]
    public static void Render()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var report = new JObject();
        var preview = new PreviewRenderUtility();
        GameObject root = null;
        try
        {
            Directory.CreateDirectory("Temp/BomWeaponVfx");
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 1.45f;
            preview.camera.transform.SetPositionAndRotation(new Vector3(0, 1, -6), Quaternion.identity);
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(.02f, .025f, .04f);
            root = new GameObject("BOM VFX isolated preview");
            preview.AddSingleGO(root);
            var vfx = root.AddComponent<BomWeaponVfx>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(BomWeaponVfx).GetMethod("Awake", flags).Invoke(vfx, null);
            var attacker = new GameObject("Preview source", typeof(Animator), typeof(CharacterCombat));
            attacker.transform.SetParent(root.transform, false);
            attacker.transform.position = new Vector3(-1, 0, 0);
            var receiver = new GameObject("Preview target", typeof(Animator), typeof(CharacterCombat));
            receiver.transform.SetParent(root.transform, false);
            var draw = typeof(BomWeaponVfx).GetMethod("WeaponImpact", flags);
            foreach (BomWeaponId id in Enum.GetValues(typeof(BomWeaponId)))
            {
                vfx.Clear();
                vfx.Begin(new JObject { ["kind"] = "ATTACK" }, id, null,
                    attacker.GetComponent<CharacterCombat>(), receiver.GetComponent<CharacterCombat>());
                draw.Invoke(vfx, new object[] { id, new Vector3(0, 1, 0), 1f });
                preview.BeginStaticPreview(new Rect(0, 0, 512, 512));
                preview.Render(true);
                var texture = preview.EndStaticPreview();
                var pixels = texture.GetPixels32();
                int bright = 0;
                foreach (var pixel in pixels) if (pixel.r > 80 || pixel.g > 80 || pixel.b > 80) bright++;
                if (bright < 10) throw new InvalidOperationException("No visible GPU output for weapon " + id);
                File.WriteAllBytes("Temp/BomWeaponVfx/" + (int)id + "-" + id + ".png", texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                report[id.ToString()] = bright;
            }
            report["status"] = "PASS";
            Debug.Log("[BOM] PASS: 10 VFX GPU previews rendered in Temp/BomWeaponVfx.");
        }
        catch (Exception e)
        {
            report["status"] = "FAIL";
            report["error"] = e.GetBaseException().Message;
            Debug.LogError("[BOM] VFX preview failed: " + e.GetBaseException().Message);
        }
        finally
        {
            if (root) UnityEngine.Object.DestroyImmediate(root);
            preview.Cleanup();
            File.WriteAllText("Temp/BomWeaponVfx/report.json", report.ToString());
        }
    }
}
