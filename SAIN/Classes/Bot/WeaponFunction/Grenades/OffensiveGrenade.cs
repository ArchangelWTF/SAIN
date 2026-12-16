using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private ThrowWeap _pendingRelease;
    private float _releaseDeadline;

    internal void ProjectileLeftHand(Grenade projectile)
    {
        if (_pendingRelease == null || projectile?.WeaponSource is not ThrowWeap item || item.Id != _pendingRelease.Id)
        {
            return;
        }
        _pendingRelease = null;
        if (UnityEngine.Time.time <= _releaseDeadline && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot))
        {
            Bot.OnTacticalManeuver("G01", "projectile released");
        }
    }

    private readonly HashSet<string> _candidateIds = new(StringComparer.Ordinal);

    // Higher rank is preferred when the previously selected item cannot be used.
    private static int Rank(ThrowWeap item, bool allowFlash)
    {
        if (
            item == null
            || item.IsDummy
            || item.EmitTime != 0
            || !float.IsFinite(item.MaxExplosionDistance)
            || !float.IsFinite(item.Blindness.y)
            || !float.IsFinite(item.Contusion.y)
            || item.MaxExplosionDistance < 0
            || item.Blindness.y < 0
            || item.Contusion.y < 0
            || item.FragmentsCount < 0
        )
        {
            return 0;
        }
        return item.ThrowType switch
        {
            ThrowWeapType.frag_grenade when item.MaxExplosionDistance > 0 => 2,
            ThrowWeapType.flash_grenade
                when allowFlash && item.Blindness.y > 0 && item.MaxExplosionDistance == 0 && item.FragmentsCount == 0 => 1,
            _ => 0,
        };
    }

    private bool FilterGrenades
    {
        get { return GlobalSettings.General.FilterOffensiveGrenades && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    private ThrowWeap ChooseCarriedGrenade(ThrowWeap current)
    {
        _candidateIds.Clear();
        int visited = 0;
        int bestRank = 0;
        ThrowWeap best = null;
        foreach (var carried in Player.Inventory.GetPlayerItems(EPlayerItems.Equipment))
        {
            if (++visited > 256)
            {
                return null;
            }
            if (carried is not ThrowWeap item)
            {
                continue;
            }
            string id = item.Id.ToString();
            if (_candidateIds.Count >= 32 || string.IsNullOrEmpty(id) || !_candidateIds.Add(id))
            {
                return null;
            }
            int rank = Rank(item, GlobalSettings.General.AllowOffensiveFlash);
            if (rank == 0)
            {
                continue;
            }
            if (ReferenceEquals(item, current))
            {
                rank = 3;
            }
            if (rank > bestRank || (rank == bestRank && string.CompareOrdinal(id, best.Id.ToString()) < 0))
            {
                bestRank = rank;
                best = item;
            }
        }
        return best;
    }

    private bool PrepareCarriedGrenade(BotGrenadeController controller)
    {
        if (!FilterGrenades)
        {
            return true;
        }
        if (controller.ThrowindNow)
        {
            return false;
        }
        // A multi-frame arc is already bound to this item. Ownership is checked again at release.
        if (
            _throwEnemy != null
            && ReferenceEquals(_throwItem, controller.grenade)
            && Rank(controller.grenade, GlobalSettings.General.AllowOffensiveFlash) > 0
        )
        {
            return true;
        }
        var best = ChooseCarriedGrenade(controller.grenade);
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "G07") == true)
        {
            journal.Detail(
                Bot,
                "G07",
                "carried-grenade-selection",
                new
                {
                    selected = best?.Id.ToString(),
                    current = controller.grenade?.Id.ToString(),
                    allowFlash = GlobalSettings.General.AllowOffensiveFlash,
                }
            );
        }
        if (best == null)
        {
            return false;
        }
        if (!ReferenceEquals(best, controller.grenade))
        {
            ResetTacticalThrow();
            if (controller.AIGreanageThrowData != null)
            {
                controller.AIGreanageThrowData.ThrowComplete = true;
            }
            controller.SetThrowParams(best);
        }
        return ReferenceEquals(best, controller.grenade);
    }

    // COMET G03 applied to the exact EFT item and its already prepared destination.
    // Equal timers keep inventory order. With no timed alternative EFT keeps its item.
    internal ThrowWeap PreferredTimedGrenade(float distance, bool underRoof)
    {
        var settings = GlobalSettings.General;
        bool shortest = underRoof && settings.PreferShortGrenadeIndoors || distance < settings.ShortGrenadeDistance;
        ThrowWeap best = null;
        foreach (var carried in Player.Inventory.GetPlayerItems(EPlayerItems.Equipment))
        {
            if (
                carried is not ThrowWeap item
                || Rank(item, false) != 2
                || !float.IsFinite(item.MinTimeToContactExplode)
                || item.MinTimeToContactExplode >= 0
                || !float.IsFinite(item.GetExplDelay)
                || item.GetExplDelay < settings.MinimumGrenadeTimer
            )
            {
                continue;
            }
            if (best == null || (shortest ? item.GetExplDelay < best.GetExplDelay : item.GetExplDelay > best.GetExplDelay))
            {
                best = item;
            }
        }
        return best;
    }

    private bool ApplyTimedGrenade(BotGrenadeController controller, AIGreanageThrowData arc)
    {
        if (!GlobalSettings.General.ChooseTimedGrenade || !TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            return true;
        }
        var contact = Bot.GoalEnemy;
        var places = contact?.KnownPlaces;
        if (
            places?.LastKnownPlace == null
            || contact.TimeSinceLastKnownUpdated is < 0 or > 20
            || !(
                ReferenceEquals(places.LastKnownPlace, places.LastSeenPlace)
                || ReferenceEquals(places.LastKnownPlace, places.LastHeardPlace)
            )
        )
        {
            return true;
        }
        bool indoors = Bot.Memory.Location.IsIndoors || Player.Environment == EnvironmentType.Indoor;
        var best = PreferredTimedGrenade(UnityEngine.Vector3.Distance(arc.Position, arc.Target), indoors);
        if (best == null)
        {
            return true;
        }
        if (!ReferenceEquals(controller.grenade, best))
        {
            float previousPower = controller.MaxPower;
            controller.SetThrowParams(best);
            if (
                !ReferenceEquals(controller.grenade, best)
                || !float.IsFinite(controller.MaxPower)
                || UnityEngine.Mathf.Abs(controller.MaxPower - previousPower) > .001f
                || !ReferenceEquals(controller.AIGreanageThrowData, arc)
            )
            {
                arc.ThrowComplete = true;
                ResetTacticalThrow();
                return false;
            }
            if (_throwEnemy != null)
            {
                _throwItem = best;
            }
        }
        arc.GrenadeType = null;
        return true;
    }
}
