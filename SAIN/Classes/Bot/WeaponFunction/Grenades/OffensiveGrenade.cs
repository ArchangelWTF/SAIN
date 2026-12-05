using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private readonly HashSet<string> _candidateIds = new(StringComparer.Ordinal);

    // Higher rank is preferred when the previously selected item cannot be used.
    private static int Rank(ThrowWeap item, bool allowFlash)
    {
        if (item == null || item.IsDummy || item.EmitTime != 0 ||
            !float.IsFinite(item.MaxExplosionDistance) || !float.IsFinite(item.Blindness.y) ||
            !float.IsFinite(item.Contusion.y) || item.MaxExplosionDistance < 0 ||
            item.Blindness.y < 0 || item.Contusion.y < 0 || item.FragmentsCount < 0)
            return 0;
        return item.ThrowType switch
        {
            ThrowWeapType.frag_grenade when item.MaxExplosionDistance > 0 => 2,
            ThrowWeapType.flash_grenade when allowFlash && item.Blindness.y > 0 &&
                item.MaxExplosionDistance == 0 && item.FragmentsCount == 0 => 1,
            _ => 0
        };
    }

    private bool FilterGrenades => GlobalSettings.General.FilterOffensiveGrenades &&
        TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot);

    private ThrowWeap ChooseCarriedGrenade(ThrowWeap current)
    {
        _candidateIds.Clear();
        int visited = 0, bestRank = 0;
        ThrowWeap best = null;
        foreach (var carried in Player.Inventory.GetPlayerItems(EPlayerItems.Equipment))
        {
            if (++visited > 256) return null;
            if (carried is not ThrowWeap item) continue;
            string id = item.Id.ToString();
            if (_candidateIds.Count >= 32 || string.IsNullOrEmpty(id) || !_candidateIds.Add(id)) return null;
            int rank = Rank(item, GlobalSettings.General.AllowOffensiveFlash);
            if (rank == 0) continue;
            if (ReferenceEquals(item, current)) rank = 3;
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
        if (!FilterGrenades) return true;
        if (controller.ThrowindNow) return false;
        // A multi-frame arc is already bound to this item. Ownership is checked again at release.
        if (_throwEnemy != null && ReferenceEquals(_throwItem, controller.grenade) &&
            Rank(controller.grenade, GlobalSettings.General.AllowOffensiveFlash) > 0) return true;
        var best = ChooseCarriedGrenade(controller.grenade);
        if (best == null) return false;
        if (!ReferenceEquals(best, controller.grenade))
        {
            ResetTacticalThrow();
            if (controller.AIGreanageThrowData != null) controller.AIGreanageThrowData.ThrowComplete = true;
            controller.SetThrowParams(best);
        }
        return ReferenceEquals(best, controller.grenade);
    }
}
