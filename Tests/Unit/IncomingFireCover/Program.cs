using SAIN.SAINComponent.Classes;
using EFT;
using EFT.Ballistics;
using SAIN;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

int checks = 0;
void Require(bool condition, string caseName)
{
    checks++;
    if (!condition)
    {
        throw new InvalidOperationException(caseName);
    }
}

foreach (float minimum in new[] { 10f, 80f, 125f, 500f })
{
    Require(IncomingFireCover.Qualifies(minimum * minimum, minimum, true, false), $"Inclusive threshold at {minimum}");
    Require(!IncomingFireCover.Qualifies((minimum - .01f) * (minimum - .01f), minimum, true, false), $"Below {minimum}");
}
foreach (float invalidDistance in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -10f })
{
    Require(!IncomingFireCover.Qualifies(invalidDistance, 80f, true, false), $"Invalid distance {invalidDistance}");
}
foreach (float invalidSetting in new[] { 9f, 501f, float.NaN, float.PositiveInfinity })
{
    Require(!IncomingFireCover.Qualifies(600f * 600f, invalidSetting, true, false), $"Invalid setting {invalidSetting}");
}
Require(!IncomingFireCover.Qualifies(80f * 80f, 80f, false, false), "Explosion");
Require(!IncomingFireCover.Qualifies(80f * 80f, 80f, true, true), "Delayed damage");
Require(IncomingFireCover.Sector(0, 0, -1) == 0, "North");
Require(IncomingFireCover.Sector(-1, 0, 0) == 90, "East");
Require(IncomingFireCover.Sector(0, 0, 1) == 180, "South");
Require(IncomingFireCover.Sector(1, 0, 0) == 270, "West");
Require(IncomingFireCover.Sector(-1, 0, -1) == 90, "45 degree boundary");
Require(IncomingFireCover.Sector(-.99f, 0, -1) == 0, "One side of sector boundary");
Require(IncomingFireCover.Sector(float.NaN, 0, -1) == null, "Invalid direction");
Require(IncomingFireCover.Sector(0, float.PositiveInfinity, -1) == null, "Invalid elevation");
Require(IncomingFireCover.Sector(.01f, 1, 0) == null, "Nearly vertical");
Require(IncomingFireCover.Sector(0, 0, .00001f) == null, "Degenerate vector");

var memory = new IncomingFireCover();
Require(!memory.WantsCover("A", 0, false, false), "No impact");
memory.Remember("A", 1f);
Require(!memory.WantsCover("B", 2f, true, true), "Wrong enemy can't consume A's hit");
Require(memory.WantsCover("A", 3.99f, false, false), "Active for three seconds");
memory.Selected = memory.Accepted = true;
memory.Remember("A", 3.99f);
Require(memory.Selected && memory.Accepted, "Burst on same contact stays a single episode");
Require(memory.WantsCover("A", 4f, false, false), "Burst extends duration");
memory.Expire(7f);
Require(!memory.Pending, "Expires without any decision tick");
memory.Remember("A", 8f);
Require(!memory.Selected && !memory.Accepted, "Fresh episode after expiration");
Require(!memory.WantsCover("A", 8f, true, false) && !memory.Pending, "Personal sight consumes reaction");
Require(!memory.WantsCover("A", 8.1f, false, false), "Occlusion doesn't resurrect an old hit");
memory.Remember("A", 9);
Require(!memory.WantsCover("A", 9, false, true), "Reaching safe cover consumes reaction");
memory.Remember("A", 10);
memory.Selected = memory.Accepted = true;
memory.Remember("B", 10.1f);
Require(!memory.Selected && !memory.Accepted && memory.WantsCover("B", 10.1f, false, false), "New shooter replaces old episode");
memory.Forget("A");
Require(memory.Pending, "Removing a different contact retains episode");
memory.Forget("B");
Require(!memory.Pending, "Removing the actual contact clears episode");
memory.Remember("A", 11f);
Require(!memory.WantsCover("A", 14f, false, false), "Exact expiration at the first subsequent decision");
foreach (string relation in new[] { "SAIN squad", "EFT group", "EFT member", "ally" })
{
    var trial = new Trial();
    Require(trial.Hit(), relation + ": real impact path arms an initially hostile target");
    switch (relation)
    {
        case "SAIN squad": trial.Bot.Squad.Members.Add(trial.Shooter.ProfileId, new()); break;
        case "EFT group": trial.Shooter.AIData.BotOwner.BotsGroup = trial.Bot.BotOwner.BotsGroup; break;
        case "EFT member": trial.Bot.BotOwner.BotsGroup.ContainsOwner = true; break;
        case "ally": trial.Bot.BotOwner.BotsGroup.Ally = true; break;
    }
    Require(!trial.Choose(), relation + ": native squad order remains available");
    trial.Bot.Squad.Members.Clear();
    trial.Shooter.AIData.BotOwner.BotsGroup = new();
    trial.Bot.BotOwner.BotsGroup.ContainsOwner = trial.Bot.BotOwner.BotsGroup.Ally = false;
    Require(!trial.Choose() && trial.Impact.LastIncomingFireSelectionTime < 0, relation + ": cancelled cue stays cancelled");
}
var mixed = new Trial();
Require(mixed.Hit(), "AI shooter accepted with unrestricted tactics");
TacticalRoleScope.HumanOpponentsOnly = true;
Require(!mixed.Choose() && !mixed.Hit(), "AI shooter excluded even with an older pending hit");
mixed.Shooter.IsAI = false;
Require(mixed.Hit() && mixed.Choose(), "human shooter can initiate distant-hit response");
TacticalRoleScope.HumanOpponentsOnly = false;

var roleSwitch = new Trial();
Require(roleSwitch.Hit(), "Eligible PMC arms a cover request");
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.TacticsForPmcs = false;
Require(!roleSwitch.Choose() && !roleSwitch.Hit(), "Disabling PMCs clears the pending and future cover requests");
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.TacticsForPmcs = true;
Require(!roleSwitch.Choose(), "Re-enabling PMCs does not replay the earlier hit");

foreach (string provider in new[] { "hands", "door" })
{
    var trial = new Trial();
    Require(trial.Hit() && trial.Choose(), provider + ": A15 selected before the provider fails");
    trial.Bot.Player.HandsController.ThrowDuringCheck = provider == "hands";
    trial.Bot.BotOwner.DoorOpener.ThrowDuringCheck = provider == "door";
    Require(!trial.Choose(), provider + ": failure returns control to the native decision");
    trial.Bot.Player.HandsController.ThrowDuringCheck = trial.Bot.BotOwner.DoorOpener.ThrowDuringCheck = false;
    Require(!trial.Choose() && trial.Impact.LastIncomingFireAcceptedTime < 0, provider + ": the broken episode stays cleared");
    Require(trial.Hit() && trial.Choose(), provider + ": a fresh hit can start a new episode");
}
Require(Logger.Warnings == 1, "The failing providers generated one diagnostic");
var timed = new Trial();
Require(timed.Hit(), "Contact lifetime fixture");
SAINPlugin.LoadedPreset.GlobalSettings.Mind.TacticalContactLifetime = 6f;
timed.Contact.TimeSinceLastKnownUpdated = 6.01f;
Require(!timed.Choose(), "Custom lifetime blocks the old contact for the squad");
Require(timed.Impact.TrySelectIncomingFireCover(timed.Contact, ESquadDecision.None), "Lifetime applies to squad substitution only");
timed.Contact.TimeSinceLastKnownUpdated = 6f;
Require(timed.Choose(), "Custom lifetime includes the exact limit");
Require(!timed.Impact.TrySelectIncomingFireCover(timed.Contact, ESquadDecision.Retreat), "Squad retreat has priority");
timed.Impact.RecordIncomingFireDecision(ECombatDecision.SeekCover, timed.Contact);
Require(timed.Impact.LastIncomingFireAcceptedTime == Time.time, "Committed cover records native acceptance");
Console.WriteLine($"{checks} A15 checks passed.");

sealed class Trial
{
    public BotDouble Bot = new();
    public IPlayer Shooter = new() { ProfileId = "shooter", Position = new(100, 0, 0), AIData = new() };
    public Enemy Contact;
    public BotHitByEnemyClass Impact;

    public Trial()
    {
        Impact = new(Bot);
        Contact = new() { EnemyPlayer = Shooter };
        Bot.EnemyController.Enemy = Contact;
        Bot.Cover.CoverPoints.Add(new());
    }

    public bool Hit() => Impact.Receive(new DamageInfo { Player = new Source { iPlayer = Shooter } });
    public bool Choose() => Impact.TrySelectIncomingFireCover(Contact, ESquadDecision.Search);
}
