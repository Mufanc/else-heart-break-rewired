using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class FirstPersonRayOcclusion
{
    private static readonly List<Material> materials = new();

    public static RaycastHit[] Filter(RaycastHit[] hits)
    {
        if (hits.Length < 2) return hits;

        float blockerDistance = float.PositiveInfinity;

        // shortcut: only physics hits can block aim; add collision geometry to render-only walls that need occlusion.
        foreach (RaycastHit hit in hits)
        {
            if (hit.distance < blockerDistance && BlocksAim(hit.collider)) blockerDistance = hit.distance;
        }

        if (float.IsPositiveInfinity(blockerDistance)) return hits;

        int count = 0;

        foreach (RaycastHit hit in hits)
        {
            if (hit.distance <= blockerDistance + 0.001f) hits[count++] = hit;
        }

        if (count != hits.Length) Array.Resize(ref hits, count);

        return hits;
    }

    private static bool BlocksAim(Collider collider)
    {
        if (collider == null || collider.isTrigger || collider.CompareTag("DoorClickThing") ||
            collider.CompareTag("NotObstacle") || collider.CompareTag("PhysicsFloor") || collider.CompareTag("Carpet"))
            return false;

        Shell shell = collider.GetComponentInParent<Shell>();

        if (shell is PointShell || shell?.ting?.isBeingHeld == true ||
            shell is CharacterShell character && character.character?.isAvatar == true)
            return false;

        if (collider.TryGetComponent<Renderer>(out var renderer)) return IsOpaque(renderer);

        // Animated doors use a picking box on the parent of the visible panel.
        return shell is DoorShell door && door.gameObject == collider.gameObject && door.door != null &&
            door.door.actionName is not ("Opening" or "Moving") && IsOpaque(door.GetComponentInChildren<MeshRenderer>());
    }

    private static bool IsOpaque(Renderer renderer)
    {
        if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
            renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            return false;

        renderer.GetSharedMaterials(materials);

        foreach (Material material in materials)
        {
            if (material != null && material.renderQueue <= (int)RenderQueue.GeometryLast &&
                material.GetTag("RenderType", false, "Opaque") == "Opaque")
                return true;
        }

        return false;
    }
}
