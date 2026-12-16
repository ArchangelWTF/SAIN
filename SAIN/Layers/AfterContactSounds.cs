using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.Layers;

// Keep recent sound positions even after the last combat target dies.
internal sealed class AfterContactSounds
{
    private readonly (PlayerComponent source, Vector3 position, float at, bool shot)[] _sounds = new (
        PlayerComponent,
        Vector3,
        float,
        bool
    )[256];
    private int _next;
    private int _count;

    internal void Record(PlayerComponent source, SAINSoundType type, Vector3 position)
    {
        bool shot = type is SAINSoundType.Shot or SAINSoundType.SuppressedShot;
        if (
            !shot
            && type
                is not (
                    SAINSoundType.FootStep
                    or SAINSoundType.Sprint
                    or SAINSoundType.Jump
                    or SAINSoundType.Land
                    or SAINSoundType.Door
                    or SAINSoundType.DoorBreach
                )
        )
        {
            return;
        }

        if (source == null || !TacticalIntegration.Enabled || !SAINPlugin.LoadedPreset.GlobalSettings.General.RecoverAfterContact)
        {
            return;
        }

        float now = Time.time;
        if (shot && now - source.LastRecoveryShot < .5f)
        {
            return;
        }

        if (shot)
        {
            source.LastRecoveryShot = now;
        }

        _sounds[_next] = (source, position, now, shot);
        _next = (_next + 1) % _sounds.Length;
        if (_count < _sounds.Length)
        {
            _count++;
        }
    }

    internal Vector3? Listen(BotComponent bot, out bool approaching)
    {
        float nearestStep = 625f;
        float nearestShot = 4900f;
        Vector3? step = null;
        Vector3? shot = null;
        for (int i = 1; i <= _count; i++)
        {
            var sound = _sounds[(_next - i + _sounds.Length) % _sounds.Length];
            float age = Time.time - sound.at;
            if (age > 6f)
            {
                break;
            }

            if (
                sound.source == null
                || sound.source.Player?.HealthController?.IsAlive != true
                || sound.source.ProfileId == bot.ProfileId
                || bot.Squad?.Members?.ContainsKey(sound.source.ProfileId) == true
            )
            {
                continue;
            }

            float distance = (sound.position - bot.Position).sqrMagnitude;
            if (!sound.shot && age < 3f && distance < nearestStep)
            {
                nearestStep = distance;
                step = sound.position;
            }

            if (sound.shot && distance < nearestShot)
            {
                nearestShot = distance;
                shot = sound.position;
            }
        }

        approaching = step.HasValue;
        return step ?? shot;
    }
}
