using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Layers.Combat.Solo;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.SquadPlay;

// The request and the projectile acknowledgement are separate EFT events.
internal sealed class SquadThrow
{
    private BotComponent thrower;
    private BotComponent holder;
    private string contact;
    private string item;
    private float expires;
    private bool holding;

    internal void OnNativeRequest(BotComponent actor, ThrowWeap selected)
    {
        var enemy = actor.GoalEnemy;
        if (
            selected == null
            || enemy == null
            || enemy.IsAI
            || enemy.IsVisible
            || enemy.InLineOfSight
            || !SAINPlugin.LoadedPreset.GlobalSettings.General.CoordinateSquadThrow
            || IsActive()
            || !Available(actor, enemy.EnemyProfileId)
        )
        {
            return;
        }
        BotComponent partner = null;
        float nearest = 35f * 35f;
        bool engaged = false;
        foreach (var member in actor.Squad.Members.Values)
        {
            if (member == null || !member.BotActive || member.IsDead)
            {
                continue;
            }
            if (member.EnemyController.Enemies.TryGetValue(enemy.EnemyProfileId, out var remembered))
            {
                engaged |= remembered?.Status is { } status && (status.ShotMeRecently || status.ShotAtMeRecently);
            }
            if (member == actor || !Available(member, enemy.EnemyProfileId))
            {
                continue;
            }
            float distance = (member.Position - actor.Position).sqrMagnitude;
            if (distance > nearest)
            {
                continue;
            }
            nearest = distance;
            partner = member;
        }
        if (!engaged || partner == null)
        {
            return;
        }
        thrower = actor;
        holder = partner;
        item = selected.Id.ToString();
        contact = enemy.EnemyProfileId;
        expires = Time.time + 8;
        holding = false;
        Log(actor, "requested");
    }

    private static bool Available(BotComponent bot, string id)
    {
        return bot != null
            && bot.BotActive
            && !bot.IsDead
            && bot.GoalEnemy?.EnemyProfileId == id
            && bot.GoalEnemy.EnemyKnown
            && bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && bot.Grenade.GrenadeDangerPoint == null
            && !bot.DoorTactic.Active
            && !bot.Medical.ProtectPosture
            && TacticalRoleScope.Supports(bot)
            && TacticalIntegration.Allows(bot);
    }

    private bool PartnersAvailable()
    {
        return thrower != null
            && Time.time <= expires
            && SAINPlugin.LoadedPreset.GlobalSettings.General.CoordinateSquadThrow
            && Available(thrower, contact)
            && Available(holder, contact)
            && ReferenceEquals(thrower.Squad.SquadInfo, holder.Squad.SquadInfo);
    }

    private bool IsActive()
    {
        return PartnersAvailable() && thrower.BotOwner.WeaponManager.Grenades.ThrowindNow;
    }

    private bool OtherContactVisible(BotComponent bot)
    {
        foreach (var enemy in bot.EnemyController.KnownEnemies)
        {
            if (enemy.IsVisible && enemy.EnemyProfileId != contact)
            {
                return true;
            }
        }
        return false;
    }

    internal bool ShouldHold(BotComponent bot)
    {
        return bot == holder && IsActive() && !OtherContactVisible(bot);
    }

    internal void Holding(BotComponent bot)
    {
        if (!holding && ShouldHold(bot))
        {
            holding = true;
            Log(bot, "holding");
        }
    }

    internal void Released(BotComponent actor, Grenade projectile)
    {
        if (
            actor != thrower
            || projectile?.ProfileId != actor.ProfileId
            || projectile.WeaponSource?.Id.ToString() != item
            || Time.time > expires
        )
        {
            return;
        }
        // EFT can clear its throw flag before delivering this callback.
        bool covered =
            holding
            && PartnersAvailable()
            && !OtherContactVisible(holder)
            && holder.Decision.CurrentSquadDecision == ESquadDecision.CoverSquadThrow
            && holder.BotActivation.CurrentAction is FreezeAction;
        Log(actor, covered ? "released-with-holder" : "released");
        Clear();
    }

    internal string Display(BotComponent bot)
    {
        if (!IsActive())
        {
            return null;
        }
        if (
            bot == holder
            && holding
            && !OtherContactVisible(holder)
            && bot.BotActivation.CurrentAction is FreezeAction
            && bot.Decision.CurrentSquadDecision == ESquadDecision.CoverSquadThrow
        )
        {
            return "SAIN:Action:Squad throw:Holding angle";
        }
        if (bot == thrower && bot.BotOwner.WeaponManager.Grenades.ThrowindNow)
        {
            return "SAIN:Action:Squad throw:Throwing";
        }
        return null;
    }

    private void Clear()
    {
        thrower = holder = null;
        contact = item = null;
        holding = false;
    }

    private void Log(BotComponent actor, string stage)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(actor, "squad-throw", stage, item, target: contact);
    }
}
