using System;
using EFT;
using SAIN.Helpers;
using SAIN.Interop;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeReactionClass
{
    private float gasIntensity;
    private float lastGasSample = -1f;
    private float nextCough;
    private float nextGasFlash;
    private int gasStep;
    private bool hearingAffected;
    private TemporaryStatModifiers gasModifiers;
    internal string GasVariant { get; private set; }

    private bool AccountsForGas(Grenade grenade)
    {
        return grenade is SmokeGrenade
            && GlobalSettings.General.ReactToGas
            && GasIntegration.Owns(grenade)
            && TacticalRoleScope.Supports(Bot)
            && TacticalIntegration.Allows(Bot);
    }

    private bool IgnoreSmoke(Grenade grenade, float age)
    {
        if (grenade is not SmokeGrenade && grenade.GrenadeSettings.CollisionSound != GrenadeSettings.CollisionSounds.smoke)
        {
            return false;
        }
        if (AccountsForGas(grenade))
        {
            return age >= 5f;
        }
        return UsesPersonalContact
            || GlobalSettings.General.ReactToGas
                && GasIntegration.Provider.Ready
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
    }

    private void UpdateGasExposure()
    {
        var source = GasIntegration.Provider;
        if (!source.Ready || !GlobalSettings.General.ReactToGas)
        {
            if (lastGasSample >= 0)
            {
                ClearGasExposure();
            }
            return;
        }
        if (!source.HasTrackedVolumes && lastGasSample < 0)
        {
            return;
        }
        float now = Time.time;
        var settings = GlobalSettings.General;
        if (lastGasSample >= 0 && now - lastGasSample < Mathf.Clamp(settings.GasSampleInterval, .1f, .5f) && now >= lastGasSample)
        {
            return;
        }
        if (!TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            ClearGasExposure();
            return;
        }
        try
        {
            float delta = lastGasSample < 0 ? 0f : Mathf.Clamp(now - lastGasSample, 0f, .5f);
            lastGasSample = now;
            bool inside = source.Inside(Bot.Transform.EyePosition, out var cloud, out var center, out _, out var variant);
            GasVariant = inside ? variant : null;
            string protection = inside || gasIntensity > 0 ? source.Protection(Player) : "None";
            bool exposed = inside && protection != "Full" && source.ExposureReady(cloud);
            gasIntensity = Mathf.Clamp01(
                gasIntensity
                    + (
                        exposed
                            ? delta / Mathf.Clamp(settings.GasExposureRamp, 1f, 15f)
                            : -delta / Mathf.Clamp(settings.GasExposureRecovery, 1f, 30f)
                    )
            );
            UpdateGasModifiers(protection);
            if (exposed && gasIntensity > 0 && protection == "None" && now >= nextCough)
            {
                nextCough = now + Mathf.Clamp(settings.GasCoughInterval, 1f, 15f);
                Bot.Talk.Say(EPhraseTrigger.OnBreath, ETagStatus.Dying, false, false);
            }
            if (exposed && gasIntensity >= .35f && now >= nextGasFlash)
            {
                nextGasFlash = now + 2f;
                Bot.Flashed.ApplyGasFlash(3f, center);
            }
            if (!inside && gasIntensity == 0 && !source.HasTrackedVolumes)
            {
                ClearGasExposure();
            }
        }
        catch (Exception error)
        {
            GasIntegration.Disable(error);
            ClearGasExposure();
        }
    }

    private void UpdateGasModifiers(string protection)
    {
        int step = Mathf.RoundToInt(gasIntensity * 10);
        bool affectHearing = protection == "None";
        if (gasStep == step && (step == 0 || hearingAffected == affectHearing))
        {
            return;
        }
        RemoveGasModifiers();
        gasStep = step;
        hearingAffected = affectHearing;
        if (step == 0)
        {
            return;
        }
        var effect = BotOwner.Settings.FileSettings.Change;

        float Lerp(float multiplier)
        {
            return Mathf.Lerp(1f, multiplier, step / 10f);
        }

        gasModifiers = new TemporaryStatModifiers(
            Lerp(effect.FLASH_PRECICING),
            Lerp(effect.FLASH_ACCURATY),
            Lerp(effect.FLASH_GAIN_SIGHT),
            Lerp(effect.FLASH_SCATTERING),
            Lerp(effect.FLASH_SCATTERING),
            Lerp(effect.FLASH_VISION_DIST),
            affectHearing ? Lerp(effect.FLASH_HEARING) : 1f
        );
        BotOwner.Settings.Current.Apply(gasModifiers.Modifiers);
    }

    private void RemoveGasModifiers()
    {
        if (gasModifiers == null)
        {
            return;
        }
        BotOwner.Settings.Current.Dismiss(gasModifiers.Modifiers);
        gasModifiers = null;
    }

    private void ClearGasExposure()
    {
        RemoveGasModifiers();
        GasVariant = null;
        gasIntensity = nextGasFlash = nextCough = 0;
        gasStep = 0;
        lastGasSample = -1f;
    }
}
