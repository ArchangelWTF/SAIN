using System;
using SAIN.Components;
using SAIN.Layers.Combat.Solo;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics;

namespace SAIN.Interop;

public static partial class SAINExternal
{
    /// <summary>
    /// On the game thread, gets SAIN:Door:&lt;Plan&gt;:&lt;Step&gt; for a bot executing a door tactic,
    /// or null when the bot has no active native door action.
    /// </summary>
    public static string GetActiveDoorTactic(string profileId)
    {
        if (
            !SAINPlugin.NativeStartupComplete
            || string.IsNullOrEmpty(profileId)
            || BotManagerComponent.Instance?.BotSpawnController == null
            || !SAINEnableClass.GetSAIN(profileId, out var bot)
            || bot == null
            || bot.BotActivation == null
        )
        {
            return null;
        }

        var tactic = bot.DoorTactic;
        bool entry = bot.DoorOpener?.HasTacticalEntry == true;
        if (
            (!entry && tactic?.Active != true)
            || !bot.SAINLayersActive
            || bot.ActiveLayer is not (ESAINLayer.Combat or ESAINLayer.Squad)
            || bot.TacticalOwner != "combat"
            || bot.Decision == null
            || bot.CurrentAction == null
        )
        {
            return null;
        }

        var settings = SAINPlugin.LoadedPreset?.GlobalSettings?.General;
        if (settings?.DoorTactics?.Enabled != true || !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            return null;
        }

        // A prepared plan yields its movement to the native entry controller until that entry ends.
        if (entry)
        {
            return settings.Doors.NativeDoorEntry
                ? bot.DoorOpener.ActiveEntryPhase switch
                {
                    DoorEntryAttempt.Stage.Approaching => "SAIN:Door:Entry:Approaching",
                    DoorEntryAttempt.Stage.Interacting when bot.DoorOpener.EntryBreachObserved => "SAIN:Door:Entry:Breached",
                    DoorEntryAttempt.Stage.Interacting => "SAIN:Door:Entry:Interacting",
                    DoorEntryAttempt.Stage.Crossing => "SAIN:Door:Entry:Crossing",
                    _ => null,
                }
                : null;
        }

        if (
            bot.ActiveLayer != ESAINLayer.Combat
            || bot.Decision.CurrentCombatDecision != ECombatDecision.DoorTactic
            || bot.CurrentAction is not DoorTacticAction action
            || !action.IsExecuting(tactic.LiveSession)
        )
        {
            return null;
        }

        if (tactic.Plan == DoorTacticClass.EPlan.Peek)
        {
            switch (tactic.Step, tactic.PeekStyle)
            {
                case (DoorTacticClass.EStep.PeekOut, 1):
                    return tactic.JumpedOut ? "SAIN:Door:JumpPeek:JumpOut" : "SAIN:Door:JumpPeek:PeekOut";
                case (DoorTacticClass.EStep.PeekBack, 1):
                    return tactic.JumpedBack ? "SAIN:Door:JumpPeek:JumpBack" : "SAIN:Door:JumpPeek:PeekBack";
                case (DoorTacticClass.EStep.PeekOut, 3):
                    return "SAIN:Door:GroundPeek:PeekOut";
                case (DoorTacticClass.EStep.PeekBack, 3):
                    return "SAIN:Door:GroundPeek:PeekBack";
            }
        }

        return DoorTacticNames.Get(tactic.Plan, tactic.Step);
    }

    private static class DoorTacticNames
    {
        private static readonly string[,] _names = new string[
            Enum.GetValues(typeof(DoorTacticClass.EPlan)).Length,
            Enum.GetValues(typeof(DoorTacticClass.EStep)).Length
        ];

        internal static string Get(DoorTacticClass.EPlan plan, DoorTacticClass.EStep step)
        {
            if (plan == DoorTacticClass.EPlan.None || step == DoorTacticClass.EStep.None)
            {
                return null;
            }

            return _names[(int)plan, (int)step] ??= $"SAIN:Door:{plan}:{step}";
        }
    }
}
