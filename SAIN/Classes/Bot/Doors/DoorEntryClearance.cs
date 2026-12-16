using System;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

// Unity physics runs on the main thread. A dense result retries with a larger
// buffer; a saturated retry cannot certify the lane.
internal static class DoorEntryClearance
{
    private static readonly Collider[] _smallOverlaps = new Collider[24];
    private static readonly Collider[] _largeOverlaps = new Collider[128];
    private static readonly RaycastHit[] _smallHits = new RaycastHit[24];
    private static readonly RaycastHit[] _largeHits = new RaycastHit[128];

    private static int Mask
    {
        get
        {
            return (int)LayersMaskController.PlayerStaticCollisionsMask
                | LayersMaskController.HighPolyWithTerrainMask
                | LayersMaskController.PlayerMask
                | LayersMaskController.PlayerStaticDoorMask;
        }
    }

    internal static string Check(Player owner, Door door, Doorway frame, Vector3[] approach, Vector3[] through)
    {
        string blocked = CheckPath(approach, owner, door) ?? CheckPath(through, owner, door);
        if (blocked != null)
        {
            return blocked;
        }

        var hinge = door.transform.position;
        hinge.y = frame.Center.Y + 1f;
        // EFT applies each absolute door angle to the fixed parent. Using the
        // moving leaf here would add its current rotation a second time.
        var parent = door.transform.parent;
        if (parent == null)
        {
            return "entry-swing-blocked";
        }

        var forward = WorldInteractiveObject.GetRotationAxis(door.DoorForward, parent);
        for (int i = 1; i <= 6; i++)
        {
            var rotation = door.GetDoorRotation(Mathf.Lerp(door.CloseAngle, door.OpenAngle, i / 6f));
            var edge = rotation * forward;
            if (!Clear(hinge + edge * .25f, hinge + edge * (frame.HalfWidth * 1.8f), .08f, Vector3.zero, owner, door))
            {
                return "entry-swing-blocked";
            }
        }

        return null;
    }

    private static string CheckPath(Vector3[] corners, Player owner, Door door)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            var bottom = corners[i] + Vector3.up * .4f;
            var top = corners[i] + Vector3.up * 1.45f;
            if (!Clear(bottom, top, .25f, Vector3.zero, owner, door))
            {
                return "entry-approach-or-exit-blocked";
            }

            if (i + 1 < corners.Length && !Clear(bottom, top, .25f, corners[i + 1] - corners[i], owner, door))
            {
                return "entry-corridor-blocked";
            }
        }

        return null;
    }

    internal static bool IsMovementClear(Player owner, Vector3 start, Vector3 end)
    {
        if (owner == null)
        {
            return false;
        }

        var low = Vector3.up * .4f;
        var high = Vector3.up * 1.45f;
        return Clear(end + low, end + high, .25f, Vector3.zero, owner, null)
            && Clear(start + low, start + high, .25f, end - start, owner, null);
    }

    private static bool Clear(Vector3 low, Vector3 high, float radius, Vector3 travel, Player owner, Door door)
    {
        if (!Finite(low) || !Finite(high) || !Finite(travel))
        {
            return false;
        }

        bool sweep = travel.sqrMagnitude > .0001f;
        for (int retry = 0; retry < 2; retry++)
        {
            Collider[] contacts = retry == 0 ? _smallOverlaps : _largeOverlaps;
            RaycastHit[] hits = retry == 0 ? _smallHits : _largeHits;
            int count = 0;
            try
            {
                count = sweep
                    ? Physics.CapsuleCastNonAlloc(
                        low,
                        high,
                        radius,
                        travel.normalized,
                        hits,
                        travel.magnitude,
                        Mask,
                        QueryTriggerInteraction.Ignore
                    )
                    : Physics.OverlapCapsuleNonAlloc(low, high, radius, contacts, Mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var collider = sweep ? hits[i].collider : contacts[i];
                    if (
                        collider != null
                        && !ReferenceEquals(collider.GetComponentInParent<Player>(), owner)
                        && (door == null || !ReferenceEquals(collider.GetComponentInParent<Door>(), door))
                    )
                    {
                        return false;
                    }
                }

                if (count < contacts.Length)
                {
                    return true;
                }
            }
            finally
            {
                if (sweep)
                {
                    Array.Clear(hits, 0, count);
                }
                else
                {
                    Array.Clear(contacts, 0, count);
                }
            }
        }

        return false;
    }

    private static bool Finite(Vector3 point)
    {
        return float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);
    }
}
