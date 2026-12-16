using Comfort.Common;
using EFT;

namespace SAIN.SAINComponent.Classes.Talk;

internal static class BotVoiceFilter
{
    internal static bool AllowPlayback(BaseSpeaker speaker, EPhraseTrigger phrase)
    {
        if (phrase == EPhraseTrigger.OnDeath)
        {
            return true;
        }

        var origin = speaker.TrackTransform?.Original;
        var owner = origin != null ? origin.GetComponentInParent<Player>() : null;
        if (owner == null || !ReferenceEquals(owner.Speaker, speaker))
        {
            var world = Singleton<GameWorld>.Instance;
            if (world == null || !world.TryGetAlivePlayer(speaker.Id, out owner) || !ReferenceEquals(owner.Speaker, speaker))
            {
                return true;
            }
        }

        return !IsMuted(owner, phrase);
    }

    internal static bool IsMuted(Player player, EPhraseTrigger phrase)
    {
        if (
            phrase == EPhraseTrigger.OnDeath
            || player == null
            || player.IsYourPlayer
            || SAINPlugin.LoadedPreset?.GlobalSettings?.Talk?.MuteBotPainVoices != true
        )
        {
            return false;
        }

        // EFT sets OnDemandOnly from !aiControlled when it creates the speaker, including on observed Fika players.
        if (!player.IsAI && player.Speaker?.OnDemandOnly != false)
        {
            return false;
        }

        // EFT also uses the agony bank for deaths caused by something other than a weapon.
        if (phrase == EPhraseTrigger.OnAgony && player.HealthController?.IsAlive == false)
        {
            return false;
        }

        var profile = player.Profile;
        return profile?.Info?.Settings?.Role switch
        {
            WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR => true,
            WildSpawnType.assault => SAINEnableClass.IsPlayerScav(profile),
            _ => false,
        };
    }
}
