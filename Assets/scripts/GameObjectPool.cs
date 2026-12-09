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

    public int ActiveCount => active.Count;

    public GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation)
    {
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

    /// <returns>True if the instance was pooled; false if it was not tracked
    /// (already released, or never came from this pool) — caller should Destroy it.</returns>
    public bool Release(GameObject go)
    {
        if (go == null || !active.Remove(go))
            return false;

        if (!prefabByInstance.TryGetValue(go, out GameObject prefab))
            return false; // tracked active but unknown origin — should not happen

        go.SetActive(false);

        if (!inactiveByPrefab.TryGetValue(prefab, out var stack))
            inactiveByPrefab[prefab] = stack = new Stack<GameObject>();
        stack.Push(go);
        return true;
    }

    public bool IsActive(GameObject go) => go != null && active.Contains(go);

    public int CountActiveExcluding(GameObject excluded)
    {
        int count = active.Count;
        if (excluded != null && active.Contains(excluded))
            count--;
        return count;
    }

    public void ReleaseAll()
    {
        if (active.Count == 0)
            return;

        // Copy first: Release mutates `active` during iteration.
        var snapshot = new List<GameObject>(active);
        foreach (var go in snapshot)
            Release(go);
    }
}
