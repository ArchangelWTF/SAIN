using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using static EFT.InventoryLogic.EquipmentSlot;

internal static class SidearmCases
{
    internal static void Run(Action<bool, string> check)
    {
        var bot = new BotComponent();
        var selector = bot.BotOwner.WeaponManager.Selector;
        var player = bot.BotOwner.GetPlayer;
        var equipment = player.Inventory.Equipment;
        var main = new Weapon { Magazine = new() { Count = 2 } };
        var pistol = new Weapon { Magazine = new() { Count = 6 } };
        equipment.GetSlot(FirstPrimaryWeapon).ContainedItem = main;
        equipment.GetSlot(Holster).ContainedItem = pistol;
        var hands = new Player.FirearmController { Item = main };
        player.HandsController = hands;

        bool NativeDraw()
        {
            bool returning = hands.Item == pistol;
            if (returning && !RifleReloadCheck.AllowsDefaultPrimary(selector)) return false;
            var slot = returning ? selector._mainWeapon : Holster;
            if (!RifleReloadCheck.AllowsDraw(selector, slot, returning)) return false;
            hands.Item = returning ? main : pistol;
            selector.EquipmentSlot = slot;
            return true;
        }

        // Three alternating runs recorded on Factory (74, 30) and Woods (10).
        // Only the observed lengths are known here. Exercise both possible native paths.
        foreach (bool scoped in new[] { false, true })
        foreach (int length in new[] { 74, 30, 10 })
        {
            int swaps = 0;
            for (int i = 0; i < length; i++)
            {
                using var scope = scoped ? new RifleReloadCheck(bot) : default;
                if (NativeDraw()) swaps++;
            }
            check(swaps == 0 && hands.Item == main, "No automatic oscillation with one primary and a holster");
        }
        using (new RifleReloadCheck(bot))
        {
            check(RifleReloadCheck.AllowsDraw(selector, Holster, true), "Ranked W02 is distinct from an automatic fallback");
            main.Magazine.Count = 0;
            foreach (var care in new[] { ESelfActionType.Surgery, ESelfActionType.FirstAid, ESelfActionType.Stims })
            {
                bot.Decision.CurrentSelfDecision = care;
                check(RifleReloadCheck.CareHasPriority(bot) && !NativeDraw(), "A selected treatment keeps its turn");
            }
            bot.Decision.CurrentSelfDecision = ESelfActionType.None;
            hands.Busy = true;
            check(!NativeDraw(), "Do not interrupt an interaction");
            hands.Busy = false;
            hands.Reloading = true;
            check(!NativeDraw(), "Do not interrupt a reload");
            hands.Reloading = false;
            pistol.Magazine.Count = 0;
            check(!NativeDraw() && RifleReloadCheck.AllowsDraw(selector, Scabbard), "Two dry slots do not alternate");
            pistol.Magazine.Count = 6;
            check(NativeDraw() && !NativeDraw() && hands.Item == pistol, "One fallback, no immediate dry return");
        }
        check(!NativeDraw(), "Automatic return to an empty primary remains blocked after the query");
        check(RifleReloadCheck.AllowsDraw(selector, FirstPrimaryWeapon, true), "W03 can explicitly restore a reloadable primary");
        main.Magazine.Count = 1;
        bot.Decision.CurrentSelfDecision = ESelfActionType.Surgery;
        check(!NativeDraw(), "Default return must wait for pending surgery");
        player.HandsController = new MedicalHands();
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "EFT may restore equipment from medical hands");
        player.HandsController = hands;
        bot.Decision.CurrentSelfDecision = ESelfActionType.None;
        check(NativeDraw() && !NativeDraw(), "One return after recovery, no reverse fallback");
        equipment.GetSlot(FirstPrimaryWeapon).ContainedItem = null;
        equipment.GetSlot(SecondPrimaryWeapon).ContainedItem = main;
        selector._mainWeapon = selector.EquipmentSlot = SecondPrimaryWeapon;
        main.Magazine.Count = 0;
        check(NativeDraw() && !NativeDraw(), "The second primary can be the main slot");
        bot.SAINLayersActive = false;
        check(NativeDraw() && NativeDraw(), "ORBIT owns both directions after handoff");
        bot.SAINLayersActive = true;
        SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch = false;
        check(NativeDraw() && NativeDraw(), "Tactics off leaves both native paths untouched");
        SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch = true;
        Console.WriteLine("Primary/holster, treatment, fallback, return and handoff cases passed.");
    }
}
