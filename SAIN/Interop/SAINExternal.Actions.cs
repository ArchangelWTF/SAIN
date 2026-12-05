using SAIN.Components;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.Interop;

public static partial class SAINExternal
{
    /// <summary>Game-thread, read-only action for one profile. Doors retain their existing wire format.</summary>
    public static string GetActiveTacticalAction(string profileId)
    {
        if (!SAINPlugin.NativeStartupComplete || string.IsNullOrEmpty(profileId) ||
            BotManagerComponent.Instance?.BotSpawnController == null || !SAINEnableClass.GetSAIN(profileId, out var bot) ||
            bot == null || bot.BotActivation == null || !bot.BotActive || bot.IsDead || !bot.SAINLayersActive ||
            !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot)) return null;

        var door = GetActiveDoorTactic(profileId);
        if (door != null) return door;
        if (bot.FriendlyFire?.HoldingForSquadmate == true) return "SAIN:Action:Friendly fire:Holding fire for squadmate";
        if (bot.Grenade?.GrenadeReactionClass?.GasVariant is { } gas) return gas switch
        {
            "CS" => "SAIN:Action:Gas exposure:In CS cloud",
            "RDA-68" => "SAIN:Action:Gas exposure:In RDA-68 cloud",
            "RDA-78" => "SAIN:Action:Gas exposure:In RDA-78 cloud",
            _ => "SAIN:Action:Gas exposure:In gas cloud"
        };
        if (bot.Grenade?.GrenadeReactionClass?.MovingFromGrenade() is { } escape) return escape;
        var meds = bot.BotOwner.Medecine;
        if (meds?.SurgicalKit?.Using == true) return "SAIN:Action:Surgery:Operating";
        if (meds?.FirstAid?.Using == true) return "SAIN:Action:First aid:Treating injury";
        if (meds?.Stimulators?.Using == true) return "SAIN:Action:First aid:Using a stim";
        if (bot.AfterContact.DisplayAction is { } support) return support;
        if (bot.Squad?.SquadInfo?.ObservedAssault.Display(bot) is { } assault) return assault;
        if (bot.Squad?.SquadInfo?.Siege.Display(bot) is { } siege) return siege;
        if (bot.Squad?.SquadInfo?.CoordinatedThrow.Display(bot) is { } squadThrow) return squadThrow;
        if (bot.SquadCombat?.DisplayAction() is { } positioning) return positioning;
        if (bot.RecentTactic.Read(Time.time) is { } recent) return recent;
        if (bot.Suppression?.SuppressingTarget == true && bot.ManualShoot?.Shooting == true)
            return "SAIN:Action:Suppression:Firing";
        if (bot.Decision?.EnemyDecisions?.ExecutedAvoidance == true)
            return "SAIN:Action:Breaking contact:Withdrawing";
        if (bot.Mover?.HoldingPostCombatReady == true && bot.GoalEnemy == null && !bot.Player.MovementContext._isInPatrol)
            return "SAIN:Action:After combat:Weapon ready";
        if (bot.Cover?.FacingContactWhileWalking == true) return "SAIN:Action:Moving to cover:Facing the threat";
        if (bot.AimDownSightsController?.SightsLoweredWhileMoving == true) return "SAIN:Action:Moving:Lowered sights";
        return null;
    }
}
