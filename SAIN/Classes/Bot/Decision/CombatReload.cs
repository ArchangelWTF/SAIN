using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class CombatReload
{
    // The trigger request and the return to idle can be several seconds apart.
    // Start the short pause on completion, not while EFT is still animating the insert.
    internal struct Interruption
    {
        private Weapon _weapon;
        private float _until;

        internal bool Active => _weapon != null;

        internal void RequestFinish(Player.FirearmController firearm)
        {
            if (TryFinish(firearm))
            {
                _weapon = (Weapon)firearm.Item;
                _until = float.PositiveInfinity;
            }
        }

        internal void Observe(Weapon held, bool reloading, float now)
        {
            if (held != _weapon || now >= _until)
            {
                this = default;
            }
            else if (!reloading && float.IsPositiveInfinity(_until))
            {
                _until = now + 3f;
            }
        }

        internal bool Hold(Weapon held, bool recentContact)
        {
            return recentContact && _weapon == held && Usable(held) && HasLiveRound(held);
        }
    }

    internal static bool NeedToDefend(bool visible, bool canShoot, float sinceHit)
    {
        return visible && canShoot || sinceHit < 1.5f;
    }

    // Let the usual ranking handle distant contacts. A close opponent with a clear firing lane
    // takes priority over topping off, even when the last cartridge is already in the chamber.
    internal static bool KeepReady(Weapon weapon, bool visible, bool canShoot, float distance, bool underFire, bool rushing)
    {
        bool clearShot = visible && canShoot;
        if ((!clearShot && !rushing) || !Usable(weapon))
        {
            return false;
        }

        // A rush can outlast the post-interruption pause. Opening the bolt here
        // would disarm the bot just as it rounds the corner into the opponent.
        bool loose = weapon.ReloadMode is Weapon.EReloadMode.InternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport;
        bool keep = loose ? clearShot || rushing : clearShot && (underFire || distance < 35f);
        return keep && HasLiveRound(weapon);
    }

    internal static bool LoadsOneAtATime(Player.FirearmController firearm)
    {
        return firearm.CurrentHandsOperation
            is Player.FirearmController.ReloadInternalMagOperation
                or Player.FirearmController.ReloadInternalMagWithOpenBoltOperation;
    }

    private static bool TryFinish(Player.FirearmController firearm)
    {
        if (
            !LoadsOneAtATime(firearm)
            || firearm.CurrentHandsOperation is not Player.FirearmController.ReloadInternalMagBase { CanAbort: true, ReloadAborted: false } operation
            || firearm.Item is not Weapon weapon
            || !Usable(weapon)
            || operation._magazine == null
            || operation._magazine != weapon.GetCurrentMagazine()
        )
        {
            return false;
        }

        // A tube reload can chamber a shell immediately. With the SKS bolt open, EFT only
        // commits the inserted cartridges and chambers the top one when the animation ends.
        if (!HasLiveRound(weapon))
        {
            int inserted = operation.AmmoToLoadIntoMag;
            if (
                operation is not Player.FirearmController.ReloadInternalMagWithOpenBoltOperation
                || inserted <= 0
                || inserted + operation._magazine.Count > operation._magazine.MaxCount
                || weapon.Chambers.Length == 0
                || operation._ammoPack?.GetAmmoToReload(inserted - 1) is not Ammo { IsUsed: false } round
                || !weapon.Chambers[0].CanAccept(round)
                || !operation._magazine.CheckCompatibility(round)
            )
            {
                return false;
            }
        }

        // This operation consumes the trigger as an abort request. EFT finishes the current
        // insert and owns both inventory changes and the reload completion callback.
        operation.SetTriggerPressed(true);
        return operation.ReloadAborted;
    }

    private static bool Usable(Weapon weapon)
    {
        return weapon != null && weapon.Repairable.Durability > 0 && weapon.MalfState.State == Weapon.EMalfunctionState.None;
    }

    private static bool HasLiveRound(Weapon weapon)
    {
        foreach (var chamber in weapon.Chambers)
        {
            if (chamber.ContainedItem is Ammo { IsUsed: false } round && chamber.CanAccept(round))
            {
                return true;
            }
        }

        return weapon.Chambers.Length == 0 && ReloadMagazineGain.Loaded(weapon) > 0;
    }
}
