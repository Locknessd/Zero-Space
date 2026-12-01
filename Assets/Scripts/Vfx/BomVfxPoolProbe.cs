#if UNITY_EDITOR
using UnityEngine;

/// <summary>Editor-only callback probe; never included in the Player.</summary>
[ExecuteAlways]
public sealed class BomVfxPoolProbe : MonoBehaviour
{
    public static int EnabledCount;
    private void OnEnable() => EnabledCount++;
}
#endif
