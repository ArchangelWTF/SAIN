using System;
using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal static class RecoilDecay
{
    internal static float RecoveryMultiplier(EWeaponClass category, float marksman, float sniper)
    {
        return category switch
        {
            EWeaponClass.marksmanRifle => marksman,
            EWeaponClass.sniperRifle => sniper,
            _ => 1f,
        };
    }

    // At one physics step this is SAIN's original decay. AI ticks can span several steps.
    internal static void Advance(
        ref float horizontal,
        ref float vertical,
        double elapsed,
        float fixedStep,
        float coefficient,
        float multiplier,
        out bool finished
    )
    {
        finished = false;
        if (
            !double.IsFinite(elapsed)
            || elapsed < 0
            || !float.IsFinite(fixedStep)
            || fixedStep <= 0
            || !float.IsFinite(coefficient)
            || !float.IsFinite(multiplier)
        )
        {
            return;
        }

        float retention = Math.Clamp(1f - fixedStep * coefficient * multiplier, 0f, 1f);
        float factor = elapsed == 0 ? 1f : (float)Math.Pow(retention, elapsed / fixedStep);
        horizontal *= factor;
        vertical *= factor;
        finished = Math.Abs(horizontal) <= .001f && Math.Abs(vertical) <= .001f;
        if (finished)
        {
            horizontal = vertical = 0f;
        }
    }
}
