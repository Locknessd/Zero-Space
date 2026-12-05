using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scrubs old Inspector test credentials in build copies, leaving source scenes untouched.</summary>
public sealed class BomRendererBuildSceneProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || (!SessionState.GetBool("BOM.RendererBuild", false) &&
            report.summary.platform != BuildTarget.StandaloneLinux64)) return;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var publisher in root.GetComponentsInChildren<LiveKitPublisher>(true))
            {
                var fields = new SerializedObject(publisher);
                fields.FindProperty("readEnvironmentVariables").boolValue = true;
                fields.FindProperty("accessToken").stringValue = "";
                fields.FindProperty("serverUrl").stringValue = "";
                fields.FindProperty("publisherIdentity").stringValue = "";
                fields.FindProperty("roomName").stringValue = BomRendererSettings.RoomName;
                fields.FindProperty("tokenEndpoint").stringValue = "https://bom.0space.ai/api/livekit/publisher-token";
                fields.FindProperty("streamingPreset").enumValueIndex =
                    (int)LiveKitPublisher.StreamingPreset.FullHD1080p60;
                fields.FindProperty("encoderMode").enumValueIndex =
                    (int)LiveKitPublisher.VideoEncoderMode.NvencRequired;
                fields.FindProperty("encoderBackend").intValue =
                    (int)LiveKit.Proto.VideoEncoderBackend.EncoderBackendNvenc;
                fields.FindProperty("requireHardwareEncoding").boolValue = true;
                fields.FindProperty("enableSimulcast").boolValue = true;
                fields.FindProperty("lowSimulcastHeight").intValue = 480;
                fields.FindProperty("lowSimulcastBitrateKbps").intValue = 1000;
                fields.FindProperty("mediumSimulcastBitrateKbps").intValue = 2500;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var socket in root.GetComponentsInChildren<WebSocketManager>(true))
            {
                var fields = new SerializedObject(socket);
                fields.FindProperty("_serviceToken").stringValue = "";
                fields.FindProperty("emitStartMatchOnConnect").boolValue = false;
                fields.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
