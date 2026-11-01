using UnityEngine;

/// <summary>A single unlit stage illustration, fitted without stretching or empty borders.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[DefaultExecutionOrder(16000)]
public sealed class BattleImageBackdrop : MonoBehaviour
{
    public Camera battleCamera;
    public Transform image;
    public Texture2D texture;
    public Vector3 groundAnchor;
    [Range(0f, .4f)] public float imageFloorHeight = .17f;
    [Min(1f)] public float distance = 40f;
    [Range(1f, 1.2f)] public float overscan = 1.06f;

    public void RefreshBackdrop()
    {
        if (!battleCamera || !image || !texture)
            return;
        float depth = Mathf.Clamp(distance, battleCamera.nearClipPlane + 1f,
            battleCamera.farClipPlane - 1f);
        float height = battleCamera.orthographic
            ? battleCamera.orthographicSize * 2f
            : 2f * depth * Mathf.Tan(battleCamera.fieldOfView * .5f * Mathf.Deg2Rad);
        float width = height * Mathf.Max(.05f, battleCamera.aspect);
        float aspect = (float)texture.width / Mathf.Max(1, texture.height);
        float imageHeight = Mathf.Max(height, width / aspect) * overscan;
        float imageWidth = imageHeight * aspect;
        Vector3 ground = battleCamera.WorldToViewportPoint(groundAnchor);
        float desiredShift = (ground.y - .5f) * height - (imageFloorHeight - .5f) * imageHeight;
        float availableShift = Mathf.Max(0f, (imageHeight - height) * .5f);
        float shift = Mathf.Clamp(desiredShift, -availableShift, availableShift);
        image.SetPositionAndRotation(battleCamera.ViewportToWorldPoint(new Vector3(.5f, .5f, depth))
            + battleCamera.transform.up * shift, battleCamera.transform.rotation);
        image.localScale = new Vector3(imageWidth, imageHeight, 1f);
    }

    void LateUpdate()
    {
        RefreshBackdrop();
    }
}
