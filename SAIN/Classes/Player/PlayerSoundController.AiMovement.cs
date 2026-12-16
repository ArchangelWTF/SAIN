using System.Collections.Generic;
using CommonAssets.Scripts.Audio;
using EFT.Weather;
using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Components.BotController;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.Classes;

public sealed partial class PlayerSoundController
{
    private List<SoundEvent> _movementSounds;
    private MovementSoundStamp _step;
    private MovementSoundStamp _jump;
    private MovementSoundStamp _land;

    internal void CaptureAiMovement(EAudioMovementState movement, float volume)
    {
        if (!SAINPlugin.NativeStartupComplete || TacticalRoleScope.HumanOpponentsOnly)
        {
            return;
        }

        var hearing = SAINPlugin.LoadedPreset?.GlobalSettings?.Hearing;
        var options = hearing?.MovementSounds;
        if (
            options?.Enabled != true
            || !(volume > 0)
            || float.IsInfinity(volume)
            || !PlayerComponent.IsActive
            || TacticalIntegration.ProviderStatus != "native"
            || !TacticalIntegration.IsAwakeTarget(Player.ProfileId)
            || PlayerComponent.AIData?.AISoundPlayer?.ShallPlayAISound() != true
        )
        {
            return;
        }

        SAINSoundType type;
        float range;
        bool gait = false;
        ref var stamp = ref _step;
        switch (movement)
        {
            case EAudioMovementState.Run:
            case EAudioMovementState.Duck:
            case EAudioMovementState.Sprint:
                if (!options.Footsteps)
                {
                    return;
                }

                bool sprint = movement == EAudioMovementState.Sprint;
                type = sprint ? SAINSoundType.Sprint : SAINSoundType.FootStep;
                gait = options.GaitBasedRange;
                var motion = Player.MovementContext;
                if (gait && motion == null)
                {
                    return;
                }

                range =
                    gait
                        ? FootstepAudibility.Range(
                            options,
                            sprint,
                            movement == EAudioMovementState.Duck,
                            motion.CovertEfficiency > .9f,
                            motion.ClampedSpeed,
                            motion.MaxSpeed
                        )
                    : sprint ? hearing.BaseSoundRange_Sprint
                    : hearing.BaseSoundRange_Footstep;
                break;
            case EAudioMovementState.Jump:
                if (!options.JumpsAndLandings)
                {
                    return;
                }

                type = SAINSoundType.Jump;
                stamp = ref _jump;
                range = hearing.BaseSoundRange_Jump;
                break;
            case EAudioMovementState.Land:
                if (!options.JumpsAndLandings)
                {
                    return;
                }

                type = SAINSoundType.Land;
                stamp = ref _land;
                range = hearing.MaxSoundRange_FallLanding;
                break;
            default:
                return;
        }

        bool bunker = PlayerComponent.AIData.PlayerLocation.InBunker;
        bool outdoors = Player.AIData.EnvironmentId == 0;
        if (gait)
        {
            volume = outdoors && !bunker ? Mathf.Lerp(1f, .2f, WeatherController.Instance?.WeatherCurve?.Rain ?? 0f) : 1f;
        }
        else
        {
            range *= options.RangeMultiplier;
            volume *= hearing.FootstepAudioMultiplier;
            var weather = SAINWeatherClass.Instance;
            if (!bunker && weather != null)
            {
                volume *= outdoors ? weather.RainSoundModifierOutdoor : weather.RainSoundModifierIndoor;
            }
        }

        if (
            !(range > 0 && volume > 0)
            || float.IsInfinity(range * volume)
            || _movementSounds?.Count >= 3
            || !stamp.Accept(Time.time, true, options.MinimumInterval)
        )
        {
            return;
        }

        (_movementSounds ??= new(3)).Add(new SoundEvent(type, Player.Position, PlayerComponent, range, volume, 343f, gait));
    }

    internal void DispatchAiMovement()
    {
        if (_movementSounds == null || _movementSounds.Count == 0)
        {
            return;
        }

        if (!TacticalRoleScope.HumanOpponentsOnly && PlayerComponent.IsActive && TacticalIntegration.IsAwakeTarget(Player.ProfileId))
        {
            foreach (var other in PlayerComponent.OtherPlayersData.DataHashSet)
            {
                var bot = other?.OtherPlayerComponent?.BotComponent;
                if (bot == null || !TacticalRoleScope.Supports(bot, Player))
                {
                    continue;
                }

                float distance = other.DistanceData.Distance;
                foreach (var sound in _movementSounds)
                {
                    if (
                        distance <= sound.BaseRangeWithVolume
                        && (sound.UseGaitRange || other.IsInHearingRadius_Footsteps)
                        && TacticalIntegration.Allows(bot)
                    )
                    {
                        bot.Hearing.HearingInput.CheckAddSoundToCache(sound, distance);
                    }
                }
            }
        }

        _movementSounds.Clear();
    }
}
