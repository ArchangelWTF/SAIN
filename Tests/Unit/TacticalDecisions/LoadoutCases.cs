using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.Decision;

internal static class LoadoutCases
{
    internal static void Run()
    {
        var settings = new TacticalLoadoutSettings();
        int checks = 0;
        // Expected values from COMET LoadoutTests at 26cffd44, including optics on unusual weapon classes.
        void Check(EWeaponClass weapon, double close, double far, double ideal, bool bolt = false,
            bool auto = false, int rpm = 600, bool optic = false, bool dot = false)
        {
            var actual = CombatLoadout.Read(settings, weapon, bolt, auto, rpm, optic, dot);
            if (actual != (close, far, ideal))
                throw new Exception($"Loadout {weapon}: got {actual}, expected {(close,far,ideal)}");
            checks++;
        }
        Check(EWeaponClass.Default, .45, .25, 20);
        Check(EWeaponClass.pistol, .45, .05, 8);
        Check(EWeaponClass.shotgun, 1, .05, 8);
        Check(EWeaponClass.smg, 1, .05, 12);
        Check(EWeaponClass.assaultRifle, .45, .25, 25, dot: true);
        Check(EWeaponClass.assaultRifle, .45, .5, 35, optic: true, dot: true);
        Check(EWeaponClass.assaultRifle, .7, .25, 20, auto: true, rpm: 699);
        Check(EWeaponClass.assaultRifle, .9, .25, 20, auto: true, rpm: 700);
        Check(EWeaponClass.marksmanRifle, .25, .55, 30);
        Check(EWeaponClass.marksmanRifle, .25, .8, 50, optic: true);
        Check(EWeaponClass.marksmanRifle, 0, .55, 40, bolt: true);
        Check(EWeaponClass.sniperRifle, .25, .55, 40);
        Check(EWeaponClass.sniperRifle, 0, 1, 70, bolt: true, optic: true);
        Check(EWeaponClass.assaultCarbine, 0, .55, 35, bolt: true);
        Check(EWeaponClass.assaultCarbine, 0, 1, 60, bolt: true, optic: true);
        settings.RifleScope = 92;
        Check(EWeaponClass.assaultRifle, .45, .5, 92, optic: true);
        settings.RifleScope = float.NaN;
        settings.Shotgun = 200;
        settings.Update();
        Check(EWeaponClass.assaultRifle, .45, .5, 35, optic: true);
        Check(EWeaponClass.shotgun, 1, .05, 150);
        settings.Enabled = false;
        Check(EWeaponClass.sniperRifle, .5, 0, 30, bolt: true, optic: true);
        Console.WriteLine($"{checks} tactical loadout profiles passed.");
    }
}
