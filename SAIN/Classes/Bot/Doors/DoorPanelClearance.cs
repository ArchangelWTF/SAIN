using System;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

internal static class DoorPanelClearance
{
    // Physics queries run on Unity's main thread. Do not retain world colliders between queries.
    private static readonly Collider[] _panels = new Collider[32];

    internal static bool CanStandAt(Door door, Vector3 feet)
    {
        var colliders = door?.CollisionColliders;
        if (colliders == null || colliders.Count > 16)
        {
            return false;
        }
        float bottom = float.PositiveInfinity;
        foreach (var panel in colliders)
        {
            if (panel != null && panel.enabled && !panel.isTrigger && panel.gameObject.activeInHierarchy)
            {
                bottom = Math.Min(bottom, panel.bounds.min.y);
            }
        }
        return Math.Abs(feet.y - bottom) <= .6f && IsClear(feet);
    }

    internal static bool IsClear(Vector3 feet)
    {
        if (!float.IsFinite(feet.x) || !float.IsFinite(feet.y) || !float.IsFinite(feet.z))
        {
            return false;
        }
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.Doors;
        if (!settings.CheckLiveDoorPanels)
        {
            return true;
        }
        int count = 0;
        try
        {
            count = Physics.OverlapCapsuleNonAlloc(
                feet + Vector3.up * .4f,
                feet + Vector3.up * 1.45f,
                settings.DoorPanelClearance,
                _panels,
                (int)LayersMaskController.PlayerStaticCollisionsMask,
                QueryTriggerInteraction.Ignore
            );
            if (count >= _panels.Length)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (_panels[i] != null && _panels[i].GetComponentInParent<Door>() != null)
                {
                    return false;
                }
            }
            return true;
        }
        catch (UnityException)
        {
            return false;
        }
        finally
        {
            Array.Clear(_panels, 0, _panels.Length);
        }
    }
}
