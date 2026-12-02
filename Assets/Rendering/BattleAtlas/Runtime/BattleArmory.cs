using System;
using UnityEngine;

public sealed class BattleArmory : ScriptableObject
{
    [Serializable]
    public struct Finish
    {
        public TrumpWeaponManager.WeaponType type;
        public Mesh mesh;
        public Material[] slots;
    }

    public Finish[] finishes;
    static BattleArmory catalog;

    public static void Apply(TrumpWeaponManager.WeaponType type, Renderer[] renderers)
    {
        if (type == TrumpWeaponManager.WeaponType.None || renderers == null) return;
        if (!catalog) catalog = Resources.Load<BattleArmory>("BattleArmory");
        if (!catalog) return;
        foreach (var renderer in renderers)
        {
            if (!renderer) continue;
            var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
                renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            foreach (var finish in catalog.finishes)
            {
                if (finish.type != type || finish.mesh != mesh) continue;
                renderer.sharedMaterials = finish.slots;
                break;
            }
        }
    }
}
