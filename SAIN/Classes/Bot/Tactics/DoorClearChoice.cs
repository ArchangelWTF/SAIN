using System;
using System.Text;

namespace SAIN.SAINComponent.Classes.Tactics;

internal static class DoorClearChoice
{
    internal static bool MayRelease(bool planned, float currentChance)
    {
        return planned && currentChance > 0f;
    }

    internal static (bool Real, int Fakes) Choose(
        bool haveNade,
        float chance,
        float depth,
        bool camping,
        bool moving,
        float weakness,
        bool healthy,
        bool pusher,
        bool allowFakes,
        Func<float> roll,
        StringBuilder why
    )
    {
        float wNade = haveNade ? chance / 55f : 0f;
        float wDash = 1f;
        if (haveNade && chance > 0f)
        {
            if (camping)
            {
                wNade += 1.5f;
                why?.Append("he's gone quiet in there -> grenade; ");
            }

            if (depth >= 2.5f)
            {
                wNade += 1f;
                why?.Append($"deep in the room ({depth:0.0}m) -> grenade; ");
            }
            else if (depth < 1.5f && camping)
            {
                wNade += 1f;
                why?.Append("holding right behind the door -> never dash into that, grenade; ");
                wDash *= 0.3f;
            }
        }

        if (moving)
        {
            wDash += 1.5f;
            why?.Append("he's moving (not set up) -> dash now; ");
        }

        if (weakness >= 0.5f)
        {
            wDash += 1f;
            why?.Append($"he's weak -> dash; ");
        }

        if (healthy && pusher)
        {
            wDash += 0.5f;
        }

        bool real = haveNade && roll() * (wNade + wDash) < wNade;
        int fakes = 0;
        if (haveNade && allowFakes && !moving)
        {
            float r = roll();
            fakes = camping
                ? (
                    r < 0.2f ? 0
                    : r < 0.65f ? 1
                    : 2
                )
                : (r < 0.5f ? 0 : 1);
        }

        why?.Append($"weights grenade {wNade:0.0} / dash {wDash:0.0}");
        return (real, fakes);
    }
}
