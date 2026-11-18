using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BomApprovedHudSetup
{
    private const string Root = "Assets/Sprites/newUI/BOM_Arena_UI_v2";
    private const string Output = "Assets/Resources/Bom/ApprovedHudSkin.asset";
    static BomApprovedHudSetup() => EditorApplication.delayCall += InstallIfMissing;

    private static void InstallIfMissing()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += InstallIfMissing;
            return;
        }
        var skin = AssetDatabase.LoadAssetAtPath<BomApprovedHudSkin>(Output);
        if (Directory.Exists(Root) && (!skin || skin.schemaVersion < 2 || skin.sprites.Any(item => !item.sprite))) Install();
    }

    [MenuItem("Tools/Streaming/BOM/Install Supplied Approved UI")]
    public static void Install()
    {
        var skin = AssetDatabase.LoadAssetAtPath<BomApprovedHudSkin>(Output);
        if (!skin)
        {
            skin = ScriptableObject.CreateInstance<BomApprovedHudSkin>();
            AssetDatabase.CreateAsset(skin, Output);
        }
        var manifest = JObject.Parse(File.ReadAllText(Root + "/ui_manifest.json"));
        var entries = (JArray)manifest["assets"];
        if (entries.Count != 50) throw new System.InvalidOperationException("Expected 50 v2 production sprites.");
        skin.sprites = entries.Select(entry =>
            {
                string path = Root + "/" + entry.Value<string>("file");
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                var border = entry["border_9slice_source_px"];
                var edges = new Vector4(Value(border, "left"), Value(border, "bottom"),
                    Value(border, "right"), Value(border, "top"));
                bool change = importer.textureType != TextureImporterType.Sprite ||
                    !importer.alphaIsTransparency || importer.mipmapEnabled || importer.spriteBorder != edges ||
                    importer.spritePixelsPerUnit != 200 || settings.spriteMeshType != SpriteMeshType.FullRect ||
                    importer.textureCompression != TextureImporterCompression.Uncompressed;
                if (change)
                {
                    settings.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(settings);
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = 200;
                    importer.spriteBorder = edges;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.maxTextureSize = 2048;
                    importer.SaveAndReimport();
                }
                return new BomApprovedHudSkin.Item {
                    key = Path.GetFileNameWithoutExtension(path), sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path),
                    logicalSize = new Vector2(Value(entry["logical_size"], "width"),
                        Value(entry["logical_size"], "height")),
                    textRect = Rectangle(entry["safe_text_rect_logic"]),
                    fillRect = Rectangle(entry["fill_rect_logic"])
                };
            }).ToArray();
        var layout = JObject.Parse(File.ReadAllText(Root + "/layout.json"));
        var fighter = layout["fighter_a"];
        skin.avatar = Rectangle(fighter["avatar"]);
        skin.nameplate = Rectangle(fighter["nameplate"]);
        skin.hp = Rectangle(fighter["hp"]);
        skin.shield = Rectangle(fighter["shield"]);
        skin.ultimate = Rectangle(fighter["ultimate"]);
        skin.rescues = Rectangle(fighter["rescues"]);
        skin.condition = Rectangle(fighter["special_condition"]);
        skin.turn = Rectangle(layout["turn"]);
        skin.notice = Rectangle(layout["match_notice"]);
        skin.statusBottomInset = 128;
        skin.schemaVersion = 2;
        skin.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        skin.factionFillShader = Resources.Load<Shader>("Bom/BomHudFactionFill");
        EditorUtility.SetDirty(skin);
        AssetDatabase.SaveAssets();
        Debug.Log("[BOM Approved HUD] Installed 50 v2 sprites with exact 2x sizes, borders and declared layout.");
    }

    private static float Value(JToken token, string key) => token is JObject ? token.Value<float?>(key) ?? 0 : 0;
    private static Rect Rectangle(JToken token) => new Rect(Value(token, "x"), Value(token, "y"),
        Value(token, "width"), Value(token, "height"));
}
