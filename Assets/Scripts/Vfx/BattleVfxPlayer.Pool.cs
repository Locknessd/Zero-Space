using UnityEngine;

public sealed partial class BattleVfxPlayer
{
    private Transform inactiveStaging;

    private Instance FindAvailableInstance(GameObject prefab)
    {
        foreach (var instance in instances)
            if (instance.root && !instance.root.activeSelf && (!prefab || instance.prefab == prefab))
                return instance;
        return null;
    }

    private Instance CreateInactiveInstance(GameObject prefab)
    {
        if (!poolRoot)
        {
            var pool = new GameObject("Battle VFX (runtime)");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, gameObject.scene);
            poolRoot = pool.transform;
        }
        if (!inactiveStaging)
        {
            var staging = new GameObject("Inactive VFX staging");
            staging.SetActive(false);
            staging.transform.SetParent(poolRoot, false);
            inactiveStaging = staging.transform;
        }
        // Prevent playOnAwake/OnEnable before pose and pooling settings are applied.
        var root = Instantiate(prefab, inactiveStaging);
        root.SetActive(false);
        var instance = new Instance { prefab = prefab, root = root,
            particles = root.GetComponentsInChildren<ParticleSystem>(true) };
        foreach (var particles in instance.particles)
        {
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.stopAction = ParticleSystemStopAction.None;
            main.useUnscaledTime = true;
        }
        root.transform.SetParent(poolRoot, false);
        BomVfxTelemetry.Created();
        return instance;
    }
}
