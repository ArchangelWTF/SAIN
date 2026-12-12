using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

var bot = new BotComponent { DiagnosticJournal = new DiagnosticJournalStub() };
var gun = new Weapon();
var lamp = gun.Add("lamp", true, 3);
var laser = gun.Add("laser", false, 1);
var hand = new Player.FirearmController(gun);
bot.Player.HandsController = hand;
bot.BotOwner.WeaponManager.CurrentWeapon = gun;
var controller = new WeaponDeviceController();
var settings = new TacticalDeviceSettings();
int checks = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    checks++;
}
bool Tick(float now, bool on)
{
    Time.time = now;
    return controller.Update(bot, on, settings);
}
bool Batch(params (string id, bool on, int mode)[] expected) =>
    hand.Sent.Last().Select(c => (c.Id, c.IsActive, c.LightMode)).SequenceEqual(expected);

Check(Tick(0, true) && Batch(("laser", true, 1)), "Only the disagreeing laser receives the initial command");
Tick(.1f, true);
Check(hand.Sent.Count == 1 && laser.IsActive && lamp.IsActive, "Confirmed devices remain quiet");
Check(bot.ReplayReceipts.SequenceEqual(new[] { ("W08", "devices on") }), "One ON receipt and no duplicate on the settled poll");
Check(bot.DiagnosticJournal.Entries.Any(e => e.Feature == "L02" && e.Stage == "confirmed"),
    "Debug records the confirmed lamp change after observing the physical devices");
hand.Ignores = "laser";
Tick(.3f, false);
Check(hand.Sent.Count == 1, "Rapid inversion does not cause a second click");
Tick(1.55f, false);
Check(Batch(("lamp", false, 3), ("laser", false, 1)) && !lamp.IsActive && laser.IsActive,
    "Each command carries its own mode even when one accessory ignores the request");
Check(bot.ReplayReceipts.Count == 1, "A partially rejected switch-off does not announce OFF");
Tick(1.75f, false);
Check(hand.Sent.Count == 2, "Unconfirmed change is given time to settle");
Tick(2.5f, false);
Check(Batch(("laser", false, 1)) && hand.Sent.Count == 3, "Only the unconfirmed accessory is retried");
Tick(3.4f, false);
Check(hand.Sent.Count == 3, "Two unsuccessful commands pause this accessory");
lamp.IsActive = true;
Tick(3.6f, false);
Check(Batch(("lamp", false, 3)) && hand.Sent.Count == 4, "Paused laser does not block the lamp");

gun.Mods.Remove(laser.Item);
gun.Add("replacement", true, 2);
controller.InventoryChanged();
Tick(4.2f, false);
Check(Batch(("replacement", false, 2)), "Attachment replacement is visible before a periodic scan");
Check(bot.ReplayReceipts.Skip(1).SequenceEqual(new[] { ("W08", "devices dark") }), "Ordinary switch-off reports once all current devices are off");
hand.Busy = true;
Tick(5.8f, true);
Check(hand.Sent.Count == 5, "Busy hands do not send a command");
hand.Busy = false;
Tick(5.9f, true);
Check(Batch(("lamp", true, 3), ("replacement", true, 2)), "Both mounts are restored when hands are ready");
controller.BeforeHolster(bot, new Player.FirearmController(new Weapon()), settings);
Check(hand.Sent.Count == 6, "An unrelated firearm callback cannot switch off the held weapon");
controller.BeforeHolster(bot, hand, settings);
Check(Batch(("lamp", false, 3), ("replacement", false, 2)), "Holstering extinguishes both mounts in their selected modes");
Check(bot.ReplayReceipts.SequenceEqual(new[] {
    ("W08", "devices on"), ("W08", "devices dark"), ("W08", "devices on"), ("W08", "devices dark")
}), "Normal changes and holstering emit exactly one receipt per confirmed transition");
bot.Owned = false;
Check(!Tick(6, true) && hand.Sent.Count == 7, "No action after a control handoff");
bot.Owned = true;
gun.Add("lamp", false, 0);
Tick(8, true);
Check(hand.Sent.Count == 7, "Duplicate IDs are refused without issuing ambiguous commands");
gun.Mods.RemoveAt(2);
for (int i = 0; i < 15; i++) gun.Add("extra-" + i, false, 0);
controller.InventoryChanged();
Tick(9, true);
Check(hand.Sent.Count == 7, "Oversized mount list cannot issue a partial command");
gun.Mods.RemoveAt(16);
controller.InventoryChanged();
Tick(10, true);
Check(hand.Sent.Count == 8 && hand.Sent.Last().Length == 16, "Supported mount count recovers without changing weapons");
var cohort = Enumerable.Range(0,17).Select(i =>
{
    var b = new BotComponent(); var w = new Weapon();
    b.Player.HandsController = new Player.FirearmController(w); b.BotOwner.WeaponManager.CurrentWeapon = w;
    return (Bot:b, Weapon:w, Controller:new WeaponDeviceController());
}).ToArray();
void UpdateCohort(float now)
{
    Time.time = now;
    foreach (var member in cohort) member.Controller.Update(member.Bot,true,settings);
}
UpdateCohort(0);
Check(cohort.All(b=>b.Weapon.Scans==1), "Immediate initial discovery");
for (int tick=1;tick<=100;tick++)
{
    int prior = cohort.Sum(b=>b.Weapon.Scans);
    UpdateCohort(tick * .1f);
    Check(cohort.Sum(b=>b.Weapon.Scans)-prior <= 1, "Periodic device scans staggered over 17 slots");
}
Check(cohort.All(b=>b.Weapon.Scans==3), "Two full maintenance cycles");
UpdateCohort(501);
int late = cohort.Sum(b=>b.Weapon.Scans);
UpdateCohort(501);
Check(cohort.All(b=>b.Weapon.Scans==4) && cohort.Sum(b=>b.Weapon.Scans)==late, "No catch-up scans on a repeated late frame");
cohort[0].Controller.InventoryChanged(); UpdateCohort(501);
Check(cohort[0].Weapon.Scans==5, "Urgent inventory change bypasses periodic phase");
Console.WriteLine($"{checks} multi-device checks passed against the native controller.");
