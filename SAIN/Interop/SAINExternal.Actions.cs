using SAIN.Components;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.Interop;

public static partial class SAINExternal
{
    /// <summary>Patrol handoff for an awake, authoritative bot. Bits: 1 encounter decisions,
    /// 2 medical hands, 4 post-combat recovery. Zero leaves the patrol provider's normal rules active.</summary>
    public static int GetPatrolHandoffCapabilities(string profileId)
    {
        if (
            !SAINPlugin.NativeStartupComplete
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return 0;
        }

        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General;
        return (settings.TacticalEnvironment.AvoidConflicts ? 1 : 0)
            | (settings.UseTacticalFirstAid || settings.RecoverAfterContact ? 2 : 0)
            | (settings.RecoverAfterContact ? 4 : 0);
    }

    public static string GetActiveAssaultReason(string profileId)
    {
        if (
            !SAINPlugin.NativeStartupComplete
            || string.IsNullOrEmpty(profileId)
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || bot == null
            || !bot.BotActive
            || !bot.SAINLayersActive
        )
        {
            return null;
        }

        var assault = bot.Squad?.SquadInfo?.ObservedAssault;
        return assault?.Display(bot) != null ? assault.Reason : null;
    }

    /// <summary>Executed squad role for the map. Destination is in Unity world coordinates.</summary>
    public static string GetActiveSquadRole(string profileId, out string contact, out string mate, out Vector3? destination)
    {
        contact = mate = null;
        destination = null;
        if (
            !SAINPlugin.NativeStartupComplete
            || string.IsNullOrEmpty(profileId)
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || bot == null
            || bot.BotActivation == null
            || !bot.BotActive
            || !bot.SAINLayersActive
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return null;
        }

        contact = bot.GoalEnemy?.EnemyProfileId;
        if (bot.SquadCombat?.DisplayAction() is { } move)
        {
            destination = bot.SquadCombat.ReplayDestination;
            mate = bot.SquadCombat.ReplayMate;
            return move;
        }

        var squad = bot.Squad?.SquadInfo;
        if (squad?.Siege.Display(bot) is { } siege)
        {
            return siege;
        }

        if (squad?.ObservedAssault.Display(bot) is { } assault)
        {
            return assault;
        }

        if (squad?.CoordinatedThrow.Display(bot) is { } grenade)
        {
            return grenade;
        }

        if (bot.AfterContact.DisplayAction == "SAIN:Action:Squad support:Covering teammate")
        {
            return "SAIN:Action:Squad support:Covering teammate";
        }

        var recent = bot.RecentTactic.Read(Time.time);
        return recent?.StartsWith("SAIN:Action:Squadmate down:", System.StringComparison.Ordinal) == true ? recent : null;
    }

    // A spectator can read a live withdrawal even when recording is disabled.
    private static BotComponent WithdrawalBot(string profileId)
    {
        if (
            !SAINPlugin.NativeStartupComplete
            || string.IsNullOrEmpty(profileId)
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || bot?.BotActivation == null
            || !bot.BotActive
            || bot.IsDead
            || !bot.SAINLayersActive
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return null;
        }

        return bot;
    }

    public static string GetWithdrawalReason(string profileId)
    {
        return WithdrawalBot(profileId)?.Decision?.EnemyDecisions?.CurrentWithdrawalReason;
    }

    public static bool IsWithdrawalZigzag(string profileId)
    {
        var bot = WithdrawalBot(profileId);
        return bot?.Decision?.EnemyDecisions?.CurrentWithdrawalReason != null && bot.ContactMotion?.WithdrawalWeaving == true;
    }

    /// <summary>Game-thread, read-only action for one profile. Doors retain their existing wire format.</summary>
    public static string GetActiveTacticalAction(string profileId)
    {
        if (
            !SAINPlugin.NativeStartupComplete
            || string.IsNullOrEmpty(profileId)
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || bot == null
            || bot.BotActivation == null
            || !bot.BotActive
            || bot.IsDead
            || !bot.SAINLayersActive
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return null;
        }

        var door = GetActiveDoorTactic(profileId);
        if (door != null)
        {
            return door;
        }

        if (bot.FriendlyFire?.HoldingForSquadmate == true)
        {
            return "SAIN:Action:Friendly fire:Holding fire for squadmate";
        }

        if (bot.Grenade?.GrenadeReactionClass?.GasVariant is { } gas)
        {
            return gas switch
            {
                "CS" => "SAIN:Action:Gas exposure:In CS cloud",
                "RDA-68" => "SAIN:Action:Gas exposure:In RDA-68 cloud",
                "RDA-78" => "SAIN:Action:Gas exposure:In RDA-78 cloud",
                _ => "SAIN:Action:Gas exposure:In gas cloud",
            };
        }

        if (bot.Grenade?.GrenadeReactionClass?.MovingFromGrenade() is { } escape)
        {
            return escape;
        }

        var meds = bot.BotOwner.Medecine;
        if (meds?.SurgicalKit?.Using == true)
        {
            return "SAIN:Action:Surgery:Operating";
        }

        if (meds?.FirstAid?.Using == true)
        {
            return "SAIN:Action:First aid:Treating injury";
        }

        if (meds?.Stimulators?.Using == true)
        {
            return "SAIN:Action:First aid:Using a stim";
        }

        if (bot.AfterContact.DisplayAction is { } support)
        {
            return support;
        }

        if (bot.Squad?.SquadInfo?.ObservedAssault.Display(bot) is { } assault)
        {
            return assault;
        }

        if (bot.Squad?.SquadInfo?.Siege.Display(bot) is { } siege)
        {
            return siege;
        }

        if (bot.Squad?.SquadInfo?.CoordinatedThrow.Display(bot) is { } squadThrow)
        {
            return squadThrow;
        }

        if (bot.SquadCombat?.DisplayAction() is { } positioning)
        {
            return positioning;
        }

        if (
            bot.BotActivation.CurrentAction is SAIN.Layers.Combat.Solo.RushEnemyAction
            && bot.Decision.EnemyDecisions?.ReplayPush is { } push
        )
        {
            return push;
        }

        if (bot.RecentTactic.Read(Time.time) is { } recent)
        {
            return recent;
        }

        if (bot.Suppression?.SuppressingTarget == true && bot.ManualShoot?.Shooting == true)
        {
            return "SAIN:Action:Suppression:Firing";
        }

        if (bot.Decision?.EnemyDecisions?.ExecutedAvoidance == true)
        {
            return "SAIN:Action:Breaking contact:Withdrawing";
        }

        if (bot.Mover?.HoldingPostCombatReady == true && bot.GoalEnemy == null && !bot.Player.MovementContext._isInPatrol)
        {
            return "SAIN:Action:After combat:Weapon ready";
        }

        if (bot.Cover?.FacingContactWhileWalking == true)
        {
            return "SAIN:Action:Moving to cover:Facing the threat";
        }

        if (bot.AimDownSightsController?.SightsLoweredWhileMoving == true)
        {
            return "SAIN:Action:Moving:Lowered sights";
        }

        return null;
    }
}
