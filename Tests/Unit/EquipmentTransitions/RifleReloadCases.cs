using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using static EFT.InventoryLogic.EquipmentSlot;

internal static class RifleReloadCases
{
    internal static void Run(Action<bool, string> check)
    {
        SidearmCases.Run(check);
        CombatReloadCases.Run(check);
        LastRoundCases.Run(check);
        IndoorReturn(check);
        var bot = new BotComponent();
        var selector = bot.BotOwner.WeaponManager.Selector;
        var player = bot.BotOwner.GetPlayer;
        bot.DoorTactic.OwnsIdleSelection = true;
        SAINPlugin.LoadedPreset.TacticalWeaponSwitch = false;
        check(!RifleReloadCheck.AllowIdleUpdate(selector), "Cd3ux: keep the idle selector out of the empty-hands phase");
        bot.DoorTactic.OwnsIdleSelection = false;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "Selector resumes after door ownership ends");
        SAINPlugin.LoadedPreset.TacticalWeaponSwitch = true;
        var held = new Player.FirearmController();
        player.HandsController = held;
        var svds = new Weapon { Magazine = new() { Count = 5 } };
        var rsass = new Weapon { Magazine = new() { Count = 8 } };
        player.Inventory.Equipment.GetSlot(FirstPrimaryWeapon).ContainedItem = svds;
        player.Inventory.Equipment.GetSlot(SecondPrimaryWeapon).ContainedItem = rsass;
        held.Item = svds;
        int swaps = 0, reloads = 0;

        void NativeReloadCheck(bool hasSpare = false)
        {
            // EFT checks return-to-main first at 87 m. If refused, it searches for a
            // magazine; failure there asks the selector for the opposite slot.
            if (held.Item == rsass && RifleReloadCheck.AllowsDefaultPrimary(selector) && Draw(FirstPrimaryWeapon)) return;
            if (hasSpare) { reloads++; return; }
            Draw(held.Item == svds ? SecondPrimaryWeapon : FirstPrimaryWeapon);
        }
        bool Draw(EquipmentSlot slot)
        {
            if (!RifleReloadCheck.AllowsDraw(selector, slot)) return false;
            held.Item = slot == FirstPrimaryWeapon ? svds : rsass;
            selector.EquipmentSlot = slot;
            swaps++;
            return true;
        }
        for (int second = 0; second < 60; second++) NativeReloadCheck();
        check(swaps == 60, "Unprotected native reload checks alternate the two rifles each second");
        swaps = 0;
        for (int second = 0; second < 60; second++)
        {
            using var query = new RifleReloadCheck(bot);
            NativeReloadCheck();
        }
        check(swaps == 0 && held.Item == svds, "A loaded SVDS stays in hand while SAIN looks for a spare");
        using (new RifleReloadCheck(bot))
        {
            NativeReloadCheck(hasSpare: true);
            check(reloads == 1 && swaps == 0, "A real spare is still proposed for reloading");
            svds.Magazine.Count = 0;
            bot.Decision.CurrentSelfDecision = ESelfActionType.FirstAid;
            NativeReloadCheck();
            bot.Decision.CurrentSelfDecision = ESelfActionType.None;
            player.HandsController = new MedicalHands();
            NativeReloadCheck();
            check(swaps == 0, "A selected treatment and medical hands both retain priority");
            player.HandsController = held;
            bot.BotOwner.Medecine.Using = true;
            NativeReloadCheck();
            check(swaps == 0, "Native medical ownership remains protected before the hands change");
            bot.BotOwner.Medecine.Using = false;
            NativeReloadCheck();
            check(swaps == 1 && held.Item == rsass, "Dry SVDS hands over once to the loaded RSASS");
            for (int tick = 0; tick < 60; tick++) NativeReloadCheck();
            check(swaps == 1 && !RifleReloadCheck.AllowsDraw(selector, Scabbard), "Keep a usable backup despite repeated reload and melee requests");
            rsass.Magazine.Count = 0;
            NativeReloadCheck();
            check(swaps == 1 && RifleReloadCheck.AllowsDraw(selector, Scabbard), "Two dry rifles cannot ping-pong and retain the close melee escape");
            svds.Magazine.Count = 8;
            svds.MalfState.State = Weapon.EMalfunctionState.Misfire;
            NativeReloadCheck();
            check(swaps == 1 && RifleReloadCheck.AllowsDraw(selector, Holster), "A jammed alternative is skipped and the sidearm remains available");
            svds.MalfState.State = Weapon.EMalfunctionState.None;
            svds.Magazine.AmmoCompatible = false;
            NativeReloadCheck();
            check(swaps == 1, "Incompatible cartridges do not qualify a backup");
            svds.Magazine.AmmoCompatible = true;
            var secondBot = new BotComponent();
            using (new RifleReloadCheck(secondBot))
                check(RifleReloadCheck.AllowsDraw(selector, FirstPrimaryWeapon), "Nested evaluation belongs to its own bot");
            NativeReloadCheck();
            check(swaps == 2 && held.Item == svds, "A newly usable primary is eligible again");
        }
        check(RifleReloadCheck.AllowsDraw(selector, SecondPrimaryWeapon), "Explicit range selection works outside a reload query");
        held.Item = rsass;
        rsass.Magazine.Count = 1;
        svds.Magazine.Count = 0;
        selector.EquipmentSlot = SecondPrimaryWeapon;
        check(!RifleReloadCheck.AllowsDefaultPrimary(selector), "Losing contact cannot automatically redraw an empty main over a loaded backup");
        player.HandsController = new MedicalHands();
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "Returning from actual medical hands uses EFT's normal path");
        player.HandsController = held;
        bot.SAINLayersActive = false;
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "ORBIT regains ordinary slot control on handoff");
        player.HandsController = new MedicalHands();
        bot.BotOwner.Medecine.Using = true;
        for (int i = 0; i < 82; i++)
            check(!RifleReloadCheck.AllowIdleUpdate(selector), "Idle updates leave ORBIT first aid and surgery alone");
        selector.EquipmentSlot = FirstPrimaryWeapon;
        check(RifleReloadCheck.TryMedicalReturn(selector) && selector.Drawn == SecondPrimaryWeapon,
            "Medical completion restores the usable slot directly");
        selector.Refuse = true;
        check(!RifleReloadCheck.TryMedicalReturn(selector), "A refused return preserves native completion");
        selector.Refuse = false;
        selector.EquipmentSlot = SecondPrimaryWeapon;
        check(!RifleReloadCheck.TryMedicalReturn(selector), "No intervention when the previous slot is usable");
        bot.BotOwner.Medecine.Using = false;
        player.HandsController = held;
        check(!RifleReloadCheck.AllowIdleUpdate(selector), "The first idle tick cannot undo medical restoration before W03");
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "An explicit ORBIT request can still select the other slot");
        svds.Magazine.Count = 1;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "Idle selection resumes when the main slot is usable");
        svds.Magazine.Count = 0;
        bot.Info.Returned = rsass;
        for (int tick = 0; tick < 60; tick++)
            check(!RifleReloadCheck.AllowsDefaultPrimary(selector), "A W03 return survives idle ticks across handoff");
        check(RifleReloadCheck.AllowsDraw(selector, FirstPrimaryWeapon), "Explicit inventory draws remain available");
        svds.Magazine.Count = 1;
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "Recovered main slot ends the handoff guard");
        svds.Magazine.Count = 0;
        bot.Info.Returned = svds;
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "Return ownership does not transfer to a different item");
        bot.SAINLayersActive = true;
        svds.Magazine.Count = 1;
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "Default return resumes as soon as the primary can fire");
        SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch = false;
        using (new RifleReloadCheck(bot)) NativeReloadCheck();
        check(swaps == 3, "Disabling tactical switching preserves the original selector");
        Console.WriteLine("Dual-rifle reload, care, native return and handoff regression passed.");
    }

    private static void IndoorReturn(Action<bool, string> check)
    {
        var bot = new BotComponent { SAINLayersActive = false };
        var player = bot.BotOwner.GetPlayer;
        var selector = bot.BotOwner.WeaponManager.Selector;
        var bolt = new Weapon { BoltAction = true, Magazine = new() { Count = 10 } };
        var rifle = new Weapon { WeapClass = "assaultRifle", Magazine = new() { Count = 30 } };
        player.Inventory.Equipment.GetSlot(FirstPrimaryWeapon).ContainedItem = bolt;
        player.Inventory.Equipment.GetSlot(SecondPrimaryWeapon).ContainedItem = rifle;
        player.HandsController = new Player.FirearmController { Item = rifle };
        selector.EquipmentSlot = SecondPrimaryWeapon;
        player.AIData.EnvironmentId = 1;
        SAINPlugin.LoadedPreset.TacticalWeaponSwitch = true;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "A second rifle alone does not give SAIN ownership");
        bot.Info.RangeDraw = rifle;
        for (int tick = 0; tick < 60; tick++)
            check(!RifleReloadCheck.AllowIdleUpdate(selector), "Keep the indoor W05 rifle during patrol");
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "An explicit return to main still works");
        player.AIData.EnvironmentId = 0;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "Leave the native selector alone outdoors");
        player.Environment = EnvironmentType.Indoor;
        check(!RifleReloadCheck.AllowIdleUpdate(selector), "Indoor environment also protects the W05 selection");
        rifle.Magazine.Count = 0;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "An empty rifle cannot block a usable primary");
        rifle.Magazine.Count = 30;
        rifle.MalfState.State = Weapon.EMalfunctionState.Misfire;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "A jammed rifle cannot block a usable primary");
        rifle.MalfState.State = Weapon.EMalfunctionState.None;
        SAINPlugin.LoadedPreset.TacticalWeaponSwitch = false;
        check(RifleReloadCheck.AllowIdleUpdate(selector), "Disabling weapon tactics releases the rifle");
        SAINPlugin.LoadedPreset.TacticalWeaponSwitch = true;
    }
}

namespace UnityEngine
{
    internal static class Time { public static float time; }
}

namespace EFT
{
    internal enum EnvironmentType { Outdoor, Indoor }
    internal interface IMedsController { }
    internal sealed class MedicalHands : IMedsController { }
    internal partial class Player
    {
        internal readonly TestAIData AIData = new();
        internal sealed class TestAIData { internal int EnvironmentId; }
        internal EnvironmentType Environment;
        internal readonly Inventory Inventory = new();
        internal object HandsController;
        internal partial class FirearmController
        {
            internal Item Item;
            internal bool Busy, Reloading;
            internal bool IsInInteraction() => Busy;
            internal bool IsInReloadOperation() => Reloading;
        }
    }
}
namespace SAIN.Components
{
    internal sealed class BotComponent
    {
        internal readonly TestOwner BotOwner = new();
        internal readonly TestDecision Decision = new();
        internal readonly DoorState DoorTactic = new();
        internal sealed class DoorState { internal bool OwnsIdleSelection; }
        internal readonly TestInfo Info = new();
        internal bool SAINLayersActive = true;
        internal BotComponent() => SAINEnableClass.Bots[BotOwner.ProfileId] = this;
    }
    internal sealed class TestDecision { internal ESelfActionType CurrentSelfDecision; }
    internal sealed class TestInfo
    {
        internal readonly LastRoundReserve Reserve = new();
        internal TestInfo WeaponInfo => this;
        internal Weapon Returned;
        internal Weapon RangeDraw;
        internal bool OwnsDraw(Weapon held, string feature) => feature == "W03" ? held == Returned : feature == "W05" && held == RangeDraw;
        internal void ReportRetainedRifle(Weapon held, Weapon other, string reason) { }
    }
    internal sealed class TestOwner
    {
        internal readonly string ProfileId = Guid.NewGuid().ToString();
        internal readonly Player GetPlayer = new();
        internal readonly TestWeaponManager WeaponManager = new();
        internal readonly TestMedicine Medecine = new();
        internal TestOwner() => WeaponManager.Selector._owner = this;
    }
    internal sealed class TestWeaponManager { internal readonly BotWeaponSelector Selector = new(); }
    internal sealed class TestMedicine { internal bool Using; }
}
internal sealed class BotWeaponSelector
{
    internal TestOwner _owner;
    internal bool Refuse;
    internal EquipmentSlot Drawn;
    internal bool TryChangeToSlot(EquipmentSlot slot, bool direct) { Drawn = slot; return !Refuse; }
    internal bool IsWeaponReady = true;
    internal EquipmentSlot _mainWeapon = FirstPrimaryWeapon, EquipmentSlot = FirstPrimaryWeapon;
}
namespace SAIN
{
    internal static class SAINEnableClass
    {
        internal static readonly Dictionary<string, BotComponent> Bots = new();
        internal static bool GetSAIN(string id, out BotComponent bot) => Bots.TryGetValue(id, out bot);
    }
    internal static class SAINPlugin { internal static readonly TestSettings LoadedPreset = new(); }
    internal sealed class TestSettings
    {
        internal TestSettings GlobalSettings => this;
        internal TestSettings General => this;
        internal TestSettings TacticalLoadout => this;
        internal bool TacticalWeaponSwitch = true;
    }
}
namespace SAIN.SAINComponent.Classes
{
    internal static class TacticalRoleScope { internal static bool OwnsNativeCorrections(BotComponent bot) => true; }
}
