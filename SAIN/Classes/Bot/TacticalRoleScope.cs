using EFT;
using SAIN.Components;

namespace SAIN.SAINComponent.Classes;

internal static class TacticalRoleScope
{
    // SAIN caches both SPT player-scav naming conventions in BotProfile.IsPlayerScav.
    // Only the assault role uses that marker in COMET's audience.
    internal static bool Supports(BotComponent bot) => MatchesRole(bot, allowOtherRoles: false);

    internal static bool OwnsNativeCorrections(BotComponent bot) =>
        bot?.BotActive == true && !bot.GameEnding && Supports(bot) && TacticalIntegration.Allows(bot);

    // Native custom-role fixes also cover separately registered AI types.
    internal static bool AllowsCustomRole(BotComponent bot) => MatchesRole(bot, allowOtherRoles: true);

    private static bool MatchesRole(BotComponent bot, bool allowOtherRoles)
    {
        var profile = bot?.Info?.Profile;
        if (profile == null || bot.Player?.IsAI != true || !TacticalIntegration.Enabled)
            return false;
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General;
        return profile.WildSpawnType switch
        {
            WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR => settings.TacticsForPmcs,
            WildSpawnType.assault when profile.IsPlayerScav => settings.TacticsForAiPlayerScavs,
            _ => allowOtherRoles
        };
    }
}
