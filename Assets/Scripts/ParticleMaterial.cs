using UnityEngine;

/// <summary>
/// Shared material for code-built particle bursts (CollectibleEffect, ObstacleEffect).
///
/// Why: Shader.Find("Particles/Standard Unlit") is the Built-in RP shader. Under
/// URP it may be stripped from the player build (pink/invisible particles on
/// device) unless kept in Always Included Shaders. Prefer the URP particle
/// shader, fall back to the built-in name, then to "Sprites/Default" (always
/// included with 2D, renders billboarded particles fine).
///
/// One cached material is reused for every burst — particle colour comes from
/// the ParticleSystem's start/over-lifetime colours, not the material, so
/// sharing is safe and avoids leaking a new Material per burst.
/// </summary>
public static class ParticleMaterial
{
    private static Material shared;

    public static Material Get()
    {
        if (shared != null)
            return shared;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Particles/Standard Unlit")
                     ?? Shader.Find("Sprites/Default");

        if (shader == null)
        {
            Debug.LogError("[ParticleMaterial] No particle shader found (tried URP Unlit, Particles/Standard Unlit, Sprites/Default).");
            return null;
        }

        shared = new Material(shader) { name = "SpaceRunParticleMaterial" };
        return shared;
    }
}
