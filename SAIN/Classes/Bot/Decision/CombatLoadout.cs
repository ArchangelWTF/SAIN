using System;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class CombatLoadout
{
    internal static (double Close, double Long, double Range) Read(
        TacticalLoadoutSettings settings,
        EWeaponClass weapon,
        bool bolt,
        bool automatic,
        int rpm,
        bool optic,
        bool dot
    )
    {
        if (settings?.Enabled != true)
        {
            return (.5, 0, 30);
        }

        bool sniper = weapon == EWeaponClass.sniperRifle;
        bool marksman = weapon == EWeaponClass.marksmanRifle;
        bool shortGun = weapon is EWeaponClass.smg or EWeaponClass.shotgun;
        double close =
            bolt ? 0
            : shortGun ? 1
            : automatic ? (rpm >= 700 ? .9 : .7)
            : marksman || sniper ? .25
            : .45;
        double longRange =
            (bolt || sniper) && optic ? 1
            : marksman && optic ? .8
            : bolt || sniper || marksman ? .55
            : optic ? .5
            : shortGun || weapon == EWeaponClass.pistol ? .05
            : .25;
        double range = weapon switch
        {
            EWeaponClass.sniperRifle => optic ? settings.BoltScope : settings.BoltIron,
            EWeaponClass.marksmanRifle when bolt => optic ? settings.BoltScope : settings.BoltIron,
            EWeaponClass.marksmanRifle => optic ? settings.DmrScope : settings.DmrIron,
            EWeaponClass.pistol => settings.Pistol,
            EWeaponClass.shotgun => settings.Shotgun,
            EWeaponClass.smg => settings.Smg,
            _ => optic ? settings.RifleScope
            : dot ? settings.RifleDot
            : settings.RifleIron,
        };
        if (bolt && !sniper && !marksman)
        {
            range = Math.Max(range, optic ? 60 : 35);
        }

        return (close, longRange, range);
    }
}
