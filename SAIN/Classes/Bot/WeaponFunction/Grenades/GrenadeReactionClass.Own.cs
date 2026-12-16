using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using SAIN.Models.Enums;
using SAIN.SAINComponent.SubComponents;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeReactionClass
{
    internal const float OwnDangerRadius = 6f;

    private sealed class OwnProjectile
    {
        internal GrenadeTrackerClass Tracker;
        internal bool Escaping;
    }

    private readonly List<OwnProjectile> _ownProjectiles = new(4);
    private float _nextOwnSample;
    private GrenadeTrackerClass _ownDanger;
    public event Action<int, string> OnOwnProjectile;

    private void RecordOwn(int id, string phase)
    {
        try
        {
            OnOwnProjectile?.Invoke(id, phase);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex);
        }
    }

    private bool CanTrackOwn
    {
        get { return GlobalSettings.General.TrackOwnGrenades && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private void RegisterOwnProjectile(Grenade grenade)
    {
        if (
            grenade == null
            || !CanTrackOwn
            || grenade.WeaponSource is not ThrowWeap item
            || item.IsDummy
            || grenade is SmokeGrenade
            || grenade.GrenadeSettings.CollisionSound == GrenadeSettings.CollisionSounds.smoke
            || item.ThrowType.ToString() is "smoke_grenade" or "gas_grenade"
        )
        {
            return;
        }

        foreach (var projectile in _ownProjectiles)
        {
            if (ReferenceEquals(projectile.Tracker.Grenade, grenade))
            {
                return;
            }
        }

        if (_ownProjectiles.Count == 4)
        {
            ForgetOwnProjectile(0, "capacity");
        }

        _ownProjectiles.Add(new OwnProjectile { Tracker = new GrenadeTrackerClass(Bot, grenade, grenade.transform.position, 0f, true) });
        grenade.DestroyEvent += OwnProjectileDestroyed;
        _nextOwnSample = 0f;
        RecordOwn(grenade.Id, "tracking");
    }

    // The engine reports explosions and destroyed objects separately. Both release this
    // projectile, but destroying an object never implies a confirmed explosion.
    private void OwnProjectileExploded(string ownerId, int projectileId)
    {
        if (_ownProjectiles.Count == 0 || ownerId != Bot.ProfileId)
        {
            return;
        }

        for (int i = _ownProjectiles.Count - 1; i >= 0; i--)
        {
            if (_ownProjectiles[i].Tracker.Grenade is { } grenade && grenade.Id == projectileId)
            {
                ForgetOwnProjectile(i, "exploded");
            }
        }
    }

    private void OwnProjectileDestroyed(Throwable grenade)
    {
        for (int i = _ownProjectiles.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_ownProjectiles[i].Tracker.Grenade, grenade))
            {
                ForgetOwnProjectile(i, "destroyed");
            }
        }
    }

    private void ForgetOwnProjectile(int index, string reason)
    {
        var tracker = _ownProjectiles[index].Tracker;
        _ownProjectiles.RemoveAt(index);
        if (tracker.Grenade != null)
        {
            tracker.Grenade.DestroyEvent -= OwnProjectileDestroyed;
            RecordOwn(tracker.Grenade.Id, reason);
        }

        if (ReferenceEquals(tracker, _ownDanger))
        {
            _ownDanger = null;
        }

        if (ReferenceEquals(tracker, DangerGrenade))
        {
            DangerGrenade = null;
            Reaction = EGrenadeReaction.None;
        }
    }

    internal void ClearOwnProjectiles()
    {
        for (int i = _ownProjectiles.Count - 1; i >= 0; i--)
        {
            ForgetOwnProjectile(i, "ownership-ended");
        }
    }

    private static bool BehindCover(Vector3 point, Vector3 projectile)
    {
        return Physics.Linecast(projectile + Vector3.up * .3f, point + Vector3.up * 1.2f, LayersMaskController.HighPolyWithTerrainMask);
    }

    private void SampleOwnProjectiles()
    {
        if (_ownProjectiles.Count == 0)
        {
            return;
        }

        if (!CanTrackOwn)
        {
            ClearOwnProjectiles();
            return;
        }

        float now = Time.time;
        if (now < _nextOwnSample)
        {
            return;
        }

        var settings = GlobalSettings.General;
        _nextOwnSample = now + settings.OwnGrenadeRefresh;
        _ownDanger = null;
        float nearest = float.PositiveInfinity;
        for (int i = _ownProjectiles.Count - 1; i >= 0; i--)
        {
            var projectile = _ownProjectiles[i];
            var tracker = projectile.Tracker;
            if (tracker.Grenade == null || now - tracker.TimeThrown > 8f)
            {
                ForgetOwnProjectile(i, "expired");
                continue;
            }

            tracker.DangerPoint = tracker.Grenade.transform.position;
            float distance = (Bot.Position - tracker.DangerPoint).sqrMagnitude;
            float radius = OwnDangerRadius + (projectile.Escaping ? settings.OwnGrenadeExitPadding : 0f);
            projectile.Escaping =
                now - tracker.TimeThrown >= settings.OwnGrenadeDepartureGrace
                && distance <= radius * radius
                && (projectile.Escaping || !BehindCover(Bot.Position, tracker.DangerPoint));
            if (projectile.Escaping && distance < nearest)
            {
                _ownDanger = tracker;
                nearest = distance;
            }
        }
    }

    private void UpdateOwnDanger()
    {
        SampleOwnProjectiles();
        if (_ownDanger == null)
        {
            return;
        }

        float distance = (Bot.Position - _ownDanger.DangerPoint).sqrMagnitude;
        if (
            DangerGrenade != null
            && Reaction == EGrenadeReaction.Scatter
            && (Bot.Position - DangerGrenade.DangerPoint).sqrMagnitude < distance
        )
        {
            return;
        }

        DangerGrenade = _ownDanger;
        SetReaction(EGrenadeReaction.Scatter, distance);
    }

    internal bool TryGetOwnProjectile(out Vector3 position)
    {
        SampleOwnProjectiles();
        position = _ownProjectiles.Count == 0 ? default : _ownProjectiles[_ownProjectiles.Count - 1].Tracker.DangerPoint;
        return _ownProjectiles.Count != 0;
    }

    internal bool TryGetOwnProjectileDangerPoint(out Vector3 position)
    {
        SampleOwnProjectiles();
        position = _ownDanger == null ? default : _ownDanger.DangerPoint;
        return _ownDanger != null;
    }

    internal bool OwnProjectileThreatens(Vector3 position)
    {
        SampleOwnProjectiles();
        foreach (var projectile in _ownProjectiles)
        {
            var point = projectile.Tracker.DangerPoint;
            if ((position - point).sqrMagnitude <= OwnDangerRadius * OwnDangerRadius && !BehindCover(position, point))
            {
                return true;
            }
        }

        return false;
    }
}
