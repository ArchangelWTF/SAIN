using EFT;
using EFT.InventoryLogic;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.Components.Helpers;

public class SAINSoundTypeHandler
{
    private const float SHOT_CYCLE_TIME = 1.5f;

    public static void AISoundFileChecker(string sound, Player player)
    {
        if (player == null || player.HealthController?.IsAlive == false)
        {
            return;
        }

        SAINSoundType soundType = SAINSoundType.None;
        var Item = player.HandsController?.Item;
        float soundDist = 20f;

        if (Item != null)
        {
            if (Item is ThrowWeap)
            {
                if (sound == "Pin")
                {
                    soundType = SAINSoundType.GrenadePin;
                    soundDist = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_GrenadePinDraw;
                }

                if (sound == "Draw")
                {
                    soundType = SAINSoundType.GrenadeDraw;
                    soundDist = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_GrenadePinDraw;
                }
            }
            else if (Item is Meds)
            {
                soundType = SAINSoundType.Heal;
                soundDist = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_Healing;
                if (sound == "CapRemove" || sound == "Inject")
                {
                    soundDist *= 0.5f;
                }
            }
            else
            {
                soundType = SAINSoundType.Reload;
                soundDist = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_Reload;
                // Working a bolt or pump plays the same kind of sound as a reload
                if (
                    GameWorldComponent.TryGetPlayerComponent(player, out var component)
                    && Time.time - component.TimeLastShot < SHOT_CYCLE_TIME
                )
                {
                    soundType = SAINSoundType.GearSound;
                }
            }
        }

        // Empty hands and unrelated grenade animations have no matching AI sound.
        if (soundType == SAINSoundType.None)
        {
            return;
        }

        BotManagerComponent.Instance?.BotHearing.PlayAISound(player.ProfileId, soundType, player.Position + Vector3.up, soundDist, 1f);
    }
}
