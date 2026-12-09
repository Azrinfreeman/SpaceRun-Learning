using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Minimal per-prefab GameObject pool owned by a spawner.
///
/// Replaces Instantiate/Destroy churn (and the FindGameObjectsWithTag scans
/// used to clean up). Instances are keyed by their source prefab, tracked in
/// an active set so ReleaseAll/double-release are safe, and deactivated —
/// not destroyed — on release. Callers are responsible for resetting any
/// per-instance state on activation (e.g. in OnEnable/Setup).
///
/// Not thread-safe; Unity main thread only, like everything else here.
/// </summary>
public class GameObjectPool
{
    private readonly Dictionary<GameObject, Stack<GameObject>> inactiveByPrefab =
        new Dictionary<GameObject, Stack<GameObject>>();
    private readonly Dictionary<GameObject, GameObject> prefabByInstance =
        new Dictionary<GameObject, GameObject>();
    private readonly HashSet<GameObject> active = new HashSet<GameObject>();

    public int ActiveCount
    {
        get { PruneDestroyed(); return active.Count; }
    }

    /// <summary>
    /// Drops entries whose GameObject was destroyed outside the pool (scene
    /// unload, stray Destroy). Without this, destroyed objects linger in the
    /// inactive stacks / active set: Get could hand back a destroyed object
    /// and counts would stay inflated forever.
    /// </summary>
    private void PruneDestroyed()
    {
        if (active.Count > 0)
        {
            var dead = new List<GameObject>();
            foreach (var go in active)
                if (go == null)
                    dead.Add(go);
            foreach (var go in dead)
            {
                active.Remove(go);
                prefabByInstance.Remove(go);
            }
        }

        foreach (var stack in inactiveByPrefab.Values)
        {
            while (stack.Count > 0 && stack.Peek() == null)
            {
                var deadTop = stack.Pop();
                prefabByInstance.Remove(deadTop);
            }
            // Interior nulls can only occur if an object was destroyed while
            // buried in the stack; rebuild without them.
            var alive = new List<GameObject>();
            bool foundDead = false;
            foreach (var go in stack)
            {
                if (go == null)
                {
                    foundDead = true;
                    prefabByInstance.Remove(go);
                }
                else
                    alive.Add(go);
            }
            if (foundDead)
            {
                stack.Clear();
                foreach (var go in alive)
                    stack.Push(go);
            }
        }
    }

    public GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        PruneDestroyed();

        if (!inactiveByPrefab.TryGetValue(prefab, out var stack))
            inactiveByPrefab[prefab] = stack = new Stack<GameObject>();

        GameObject go;
        if (stack.Count > 0)
        {
            go = stack.Pop();
            go.transform.SetPositionAndRotation(position, rotation);
            go.SetActive(true);
        }
        else
        {
            go = Object.Instantiate(prefab, position, rotation);
            prefabByInstance[go] = prefab;
        }

        active.Add(go);
        return go;
    }

    /// <returns>
    /// True if the instance came from this pool and is now inactive in it —
    /// including when it was ALREADY released (e.g. a manager ResetSpawn
    /// released the batch during the item's own Update). False only when the
    /// instance was never pooled here — caller should Destroy it.
    /// </returns>
    public bool Release(GameObject go)
    {
        PruneDestroyed();

        if (go == null)
            return false;

        if (active.Remove(go))
        {
            if (!prefabByInstance.TryGetValue(go, out GameObject prefab))
                return false; // tracked active but unknown origin — should not happen

            go.SetActive(false);

            if (!inactiveByPrefab.TryGetValue(prefab, out var stack))
                inactiveByPrefab[prefab] = stack = new Stack<GameObject>();
            stack.Push(go);
            return true;
        }

        // Not active: already pooled (sitting in an inactive stack) counts as
        // successfully released — destroying it would corrupt the pool.
        return prefabByInstance.ContainsKey(go);
    }

    public bool IsActive(GameObject go)
    {
        PruneDestroyed();
        return go != null && active.Contains(go);
    }

    public int CountActiveExcluding(GameObject excluded)
    {
        PruneDestroyed();
        int count = active.Count;
        if (excluded != null && active.Contains(excluded))
            count--;
        return count;
    }

    public void ReleaseAll()
    {
        PruneDestroyed();
        if (active.Count == 0)
            return;

        // Copy first: Release mutates `active` during iteration.
        var snapshot = new List<GameObject>(active);
        foreach (var go in snapshot)
            Release(go);
    }
}
