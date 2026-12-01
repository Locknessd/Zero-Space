using Newtonsoft.Json.Linq;
using UnityEditor;

public sealed partial class BomVpsDeployWindow
{
    private void DrawLayerStatus()
    {
        EditorGUILayout.LabelField("Runtime NVENC simulcast — PENDING VM VALIDATION until all layers observed",
            EditorStyles.miniBoldLabel);
        foreach (string name in new[] { "1080p", "720p", "480p" })
        {
            JToken row = layerStatus?["layers"]?[name];
            EditorGUILayout.LabelField(name, row == null ? "unobserved" :
                (string)row["status"] + " | RID " + row["rid"] + " | encode " + row["encodeFps"] +
                " FPS | outbound " + row["outboundFps"] + " FPS | NVENC " + row["hardwareEncodingVerified"]);
        }
        EditorGUILayout.LabelField("Frontend decoded FPS and stable 60 FPS require the VM/browser acceptance capture.",
            EditorStyles.miniLabel);
    }
}
