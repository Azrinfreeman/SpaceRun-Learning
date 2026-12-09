using UnityEngine;

/// <summary>
/// Caches camera frustum planes once per frame.
///
/// GeometryUtility.CalculateFrustumPlanes allocates a new Plane[6] array on
/// every call. Scrolling items called it every frame (CollectibleItem even
/// twice per frame), so this replaces N allocations/frame with one shared
/// calculation per camera per frame. Semantics are identical: planes are
/// refreshed lazily on first use in a new frame.
/// </summary>
public static class FrustumCache
{
    private static Plane[] planes;
    private static Camera cachedCamera;
    private static int cachedFrame = -1;

    public static bool IsVisible(Camera cam, Bounds bounds)
    {
        if (cam == null)
            return true;

        if (planes == null || cachedCamera != cam || cachedFrame != Time.frameCount)
        {
            cachedCamera = cam;
            cachedFrame = Time.frameCount;
            planes = GeometryUtility.CalculateFrustumPlanes(cam);
        }

        return GeometryUtility.TestPlanesAABB(planes, bounds);
    }
}
