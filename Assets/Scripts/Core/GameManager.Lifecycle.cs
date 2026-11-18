using UnityEngine;

public partial class GameManager
{
    private bool _bomApplicationQuitting;
    private string _bomLifecycleIdentity = "identity-not-cached";

    private void CacheBomLifecycleIdentity()
    {
        _bomLifecycleIdentity = "id=" + GetInstanceID() + " object=" + gameObject.name +
            " scene=" + gameObject.scene.path;
    }

    private void OnApplicationQuit()
    {
        _bomApplicationQuitting = true;
        TraceBomLifecycle("OnApplicationQuit");
    }

    private void TraceBomLifecycle(string stage)
    {
        if (!BomRendererSettings.Enabled || !Application.isPlaying) return;
        string owner = this ? " enabled=" + enabled + " active=" + gameObject.activeInHierarchy : " destroyed";
        BomRendererLifecycle.Log("GameManager " + stage + " " + _bomLifecycleIdentity + owner +
            " quitting=" + (_bomApplicationQuitting || BomRendererLifecycle.IsQuitting) +
            " left=" + CombatLifetime(leftCombat) + " right=" + CombatLifetime(rightCombat));
    }

    private static string CombatLifetime(CharacterCombat combat)
    {
        if (ReferenceEquals(combat, null)) return "CLR-null";
        if (!combat) return "Unity-destroyed";
        return "alive#" + combat.GetInstanceID();
    }
}
