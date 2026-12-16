using EFT;
using SAIN.Components;

namespace SAIN.SAINComponent.Classes;

internal static class TacticalRoleScope
{
    internal static bool HumanOpponentsOnly
    {
        get { return Preset.Server.ServerConfigClient.HumanOpponentsOnly; }
    }

    internal static bool AllowsOpponent(BotComponent bot, IPlayer opponent)
    {
        if (HumanOpponentsOnly)
        {
            return opponent?.IsAI == false;
        }

        return opponent?.IsAI != true
            || !SAINPlugin.LoadedPreset.GlobalSettings.General.AILimit.LimitAIvsAIGlobal
            || bot.AILimit?.IsNearHuman == true;
    }

    // SAIN caches both SPT player-scav naming conventions in BotProfile.IsPlayerScav.
    // Only the assault role uses that marker in COMET's audience.
    internal static bool Supports(BotComponent bot, IPlayer opponent = null)
    {
        return MatchesRole(bot, false, opponent);
    }

    internal static bool OwnsNativeCorrections(BotComponent bot)
    {
        return bot?.BotActive == true && !bot.GameEnding && Supports(bot) && TacticalIntegration.Allows(bot);
    }

    // Native custom-role fixes also cover separately registered AI types.
    internal static bool AllowsCustomRole(BotComponent bot, IPlayer opponent = null)
    {
        return MatchesRole(bot, true, opponent);
    }

    private static bool MatchesRole(BotComponent bot, bool allowOtherRoles, IPlayer opponent)
    {
        var profile = bot?.Info?.Profile;
        if (profile == null || bot.Player?.IsAI != true || !TacticalIntegration.Enabled)
        {
            return false;
        }

        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General;
        // BotComponent.GoalEnemy checks native corrections, which consult this same scope.
        // Read the controller's selected contact directly. Per-contact sensors supply their own opponent.
        if (!AllowsOpponent(bot, opponent ?? bot.EnemyController?.GoalEnemy?.EnemyPlayer))
        {
            return false;
        }

        return profile.WildSpawnType switch
        {
            WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR => settings.TacticsForPmcs,
            WildSpawnType.assault when profile.IsPlayerScav => settings.TacticsForAiPlayerScavs,
            _ => allowOtherRoles,
        };
    }
}
