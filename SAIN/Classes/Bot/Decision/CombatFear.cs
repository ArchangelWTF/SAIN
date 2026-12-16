using System;
using System.Collections.Generic;
using System.Numerics;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.SAINComponent.Classes.Decision;

// Each GameWorldComponent owns one history. Group identity and timestamps expire with the raid.
internal sealed class CombatFearHistory
{
    private readonly List<(object Group, Vector3 Position, double Time)> _deaths = new(64);
    private readonly List<double> _humanKills = new(32);

    internal void Record(object group, Vector3 position, bool humanKill, double now)
    {
        if (group != null)
        {
            if (_deaths.Count == 64)
            {
                _deaths.RemoveAt(0);
            }

            _deaths.Add((group, position, now));
        }

        if (humanKill)
        {
            if (_humanKills.Count == 32)
            {
                _humanKills.RemoveAt(0);
            }

            _humanKills.Add(now);
        }
    }

    internal bool SawGroupLoss(object group, Vector3 position, double now, double memory)
    {
        // COMET first finds a group death within 30 seconds, then applies the configured memory to that event.
        foreach (var death in _deaths)
        {
            double age = now - death.Time;
            if (ReferenceEquals(death.Group, group) && age >= 0 && age < 30 && Vector3.DistanceSquared(death.Position, position) < 1600)
            {
                return age < memory;
            }
        }

        return false;
    }

    internal double PlayerStreak(bool facingHuman, double now)
    {
        if (!facingHuman)
        {
            return 0;
        }

        int count = 0;
        foreach (double time in _humanKills)
        {
            if (now >= time && now - time < 300 && ++count == 5)
            {
                break;
            }
        }

        return count * .05;
    }
}

internal static class CombatFear
{
    internal static double Level(
        TacticalFearSettings settings,
        EPersonality personality,
        double health,
        bool loss,
        bool outnumbered,
        bool heavySuppression,
        double streak
    )
    {
        if (settings?.Enabled != true)
        {
            return 0;
        }

        if (!settings.Base.TryGetValue(personality, out double baseline))
        {
            baseline = settings.Base[EPersonality.Normal];
        }

        if (!settings.Sensitivity.TryGetValue(personality, out double sensitivity))
        {
            sensitivity = settings.Sensitivity[EPersonality.Normal];
        }

        double pressure =
            settings.Injury * (1 - health)
            + (loss ? settings.AllyDeath : 0)
            + (outnumbered ? settings.Outnumbered : 0)
            + (heavySuppression ? settings.HeavySuppression : 0)
            + Math.Clamp(streak, 0, .25);
        return Math.Clamp((baseline + sensitivity * pressure) * settings.Multiplier, 0, 1);
    }
}
