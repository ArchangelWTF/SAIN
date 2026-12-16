using System;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using SAIN.Components;
using SAIN.Interop;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

internal static class TacticalReposition
{
    // All reads occur synchronously on the Unity game thread.
    private static readonly Collider[] _recoveryVolumes = new Collider[32];
    private static readonly bool _fikaPresent = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.fika.core");

    private static bool RecoveryActorsClear(BotComponent b, Vector3 start, Vector3 end, float radius)
    {
        var actors = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (actors == null || actors.Count > 256)
        {
            return false;
        }
        var edge = end - start;
        float sq = edge.sqrMagnitude;
        foreach (var a in actors)
        {
            if (a == null || ReferenceEquals(a, b.Player))
            {
                continue;
            }
            var closest = start + edge * (sq > .001f ? Mathf.Clamp01(Vector3.Dot(a.Position - start, edge) / sq) : 0);
            var offset = a.Position - closest;
            if (Math.Abs(offset.y) < 2 && offset.x * offset.x + offset.z * offset.z < radius * radius)
            {
                return false;
            }
        }
        return true;
    }

    private static bool RecoveryVolumeClear(BotComponent b, Vector3 feet)
    {
        try
        {
            int n = Physics.OverlapCapsuleNonAlloc(
                feet + Vector3.up * .45f,
                feet + Vector3.up * 1.5f,
                .28f,
                _recoveryVolumes,
                LayersMaskController.PlayerStaticDoorMask,
                QueryTriggerInteraction.Ignore
            );
            if (n >= _recoveryVolumes.Length)
            {
                return false;
            }
            for (int i = 0; i < n; i++)
            {
                if (_recoveryVolumes[i] != null && _recoveryVolumes[i].GetComponentInParent<Player>() != b.Player)
                {
                    return false;
                }
            }
            return true;
        }
        finally
        {
            Array.Clear(_recoveryVolumes, 0, _recoveryVolumes.Length);
        }
    }

    internal static bool TryMove(BotComponent b, Vector3 next, MovementRecoveryConfig c, out string reason)
    {
        reason = "recovery-teleport-disabled";
        if (!c.Teleport)
        {
            return false;
        }
        if (_fikaPresent && MovementRecoveryNetwork.Teleport == null)
        {
            reason = "recovery-fika-transport-unavailable";
            return false;
        }
        reason = "recovery-teleport-unsafe-route";
        var start = b.Position;
        var dir = next - start;
        dir.y = 0;
        float distance = Math.Min((float)c.TeleportDistance, dir.magnitude);
        if (distance < .5f)
        {
            return false;
        }
        var target = start + dir.normalized * distance;
        if (
            !NavMesh.SamplePosition(start, out var origin, .3f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(target, out var end, .2f, NavMesh.AllAreas)
            || Vector3.Distance(start, end.position) > c.TeleportDistance
            || Math.Abs(start.y - end.position.y) > .3f
            || NavMesh.Raycast(origin.position, end.position, out _, NavMesh.AllAreas)
        )
        {
            return false;
        }
        target = end.position;
        dir = target - start;
        distance = dir.magnitude;
        // Continuous physical sweep prevents crossing walls, doors or a thin obstacle between samples.
        if (
            !RecoveryVolumeClear(b, start)
            || Physics.CapsuleCast(
                start + Vector3.up * .45f,
                start + Vector3.up * 1.5f,
                .28f,
                dir.normalized,
                distance,
                LayersMaskController.PlayerStaticDoorMask,
                QueryTriggerInteraction.Ignore
            )
            || !RecoveryVolumeClear(b, target)
            || !RecoveryActorsClear(b, start, target, 1)
        )
        {
            return false;
        }
        var actors = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (actors == null || actors.Count > 256)
        {
            return false;
        }
        int humans = 0;
        foreach (var actor in actors)
        {
            if (actor == null || actor.IsAI)
            {
                continue;
            }
            if (++humans > 16)
            {
                reason = "recovery-human-budget-exceeded";
                return false;
            }
            for (int i = 0; i <= 8; i++)
            {
                var point = Vector3.Lerp(start, target, i / 8f);
                if (Vector3.Distance(actor.Position, point) < c.HumanDistance)
                {
                    reason = "recovery-human-too-close";
                    return false;
                }
                var eye = actor.PlayerBones?.Head;
                if (eye == null)
                {
                    reason = "recovery-human-view-unknown";
                    return false;
                }
                // No camera cone assumption: an unobstructed view from any human blocks correction, even looking away/scoped.
                foreach (float height in _recoveryHeights)
                {
                    if (!RecoveryHidden(eye.position, point + Vector3.up * height))
                    {
                        reason = "recovery-visible-to-human";
                        return false;
                    }
                }
            }
        }
        bool ok;
        if (_fikaPresent)
        {
            ok = MovementRecoveryNetwork.Teleport!.Invoke(b.Player, target);
        }
        else
        {
            b.Player.Teleport(target);
            ok = true;
        }
        if (ok)
        {
            b.Mover.RecalcPath();
            b.BotOwner.Mover.RecalcWay();
        }
        reason = ok ? "recovery-relocated-awaiting-movement" : "recovery-fika-transport-refused";
        return ok;
    }

    private static readonly float[] _recoveryHeights = { .4f, 1f, 1.7f };

    private static bool RecoveryHidden(Vector3 eye, Vector3 point)
    {
        if (
            !Physics.Linecast(eye, point, out var hit, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
            || hit.collider == null
        )
        {
            return false;
        }
        var collider = hit.collider;
        var material = collider.GetComponent<BaseBallistic>() ?? collider.transform.parent?.GetComponent<BaseBallistic>();
        // Glass and unknown surfaces cannot prove invisibility. Doors may have windows, so remain conservative.
        return collider.GetComponentInParent<Door>() == null
            && material is BallisticCollider surface
            && surface.TypeOfMaterial is not (MaterialType.Glass or MaterialType.GlassShattered);
    }
}
