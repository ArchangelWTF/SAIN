using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private DoorClearProjectile _clearProjectile;
    private GrenadeController _clearEvents;

    private void ObserveClearProjectile(ThrowWeap item, float fuse)
    {
        ReleaseClearProjectile();
        _clearProjectile = new(Bot.ProfileId, item.Id.ToString(), Time.time, fuse);
        _clearEvents = BotManagerComponent.Instance?.GrenadeController;
        if (_clearEvents == null)
        {
            return;
        }

        _clearEvents.OnGrenadeThrown += ClearProjectileThrown;
        _clearEvents.OnProjectileExploded += ClearProjectileExploded;
    }

    private void ClearProjectileThrown(Grenade projectile, Vector3 position, string owner)
    {
        if (
            projectile == null
            || owner != Bot.ProfileId
            || projectile is SmokeGrenade
            || projectile.WeaponSource is not ThrowWeap item
            || item.IsDummy
            || item.ThrowType.ToString() is "smoke_grenade" or "gas_grenade"
        )
        {
            return;
        }

        if (_clearProjectile?.Thrown(owner, item.Id.ToString(), projectile.Id, Time.time) == true)
        {
            Record("door.clear.projectileObserved");
        }
    }

    private void ClearProjectileExploded(string owner, int id)
    {
        if (_clearProjectile?.Exploded(owner, id, Time.time) == true)
        {
            Record("door.clear.explosionObserved");
        }
    }

    private void ReleaseClearProjectile()
    {
        if (_clearEvents != null)
        {
            _clearEvents.OnGrenadeThrown -= ClearProjectileThrown;
            _clearEvents.OnProjectileExploded -= ClearProjectileExploded;
        }

        _clearEvents = null;
        _clearProjectile = null;
    }
}
