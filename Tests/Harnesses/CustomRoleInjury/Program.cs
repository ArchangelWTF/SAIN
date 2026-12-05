using EFT;
using EFT.Ballistics;
using SAIN;
using SAIN.Components;
using SAIN.Preset;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

int checks = 0;
void Require(bool pass, string reason)
{
    checks++;
    if (!pass) throw new InvalidOperationException(reason);
}

foreach (string registration in new[] { "base", "list" })
{
    var test = new Trial(registration);
    test.Hit();
    var known = test.HitByEnemy.EnemyWhoLastShotMe;
    Require(known != null && known.Status.Hits == 1, registration + ": native hit runs once");
    Require(test.Group.Adds == 1 && test.Bot.Memory.Reports == 1, registration + ": group fallback and under-fire run once");
    Require(test.HitByEnemy.CustomRoleInjuryCount == 1, registration + ": one successful custom response");
    var report = known.KnownPlaces.Reports.Single();
    Require(report.position == test.Shooter.Position && report.soundType == SAINSoundType.Shot
        && report.placeType == EEnemyPlaceType.Injury && report.isDanger && !report.shallReportToSquad,
        registration + ": exact personal injury report");
    Require(test.Bot.Memory.Enemy == known && test.Bot.Memory.Position == report.position, registration + ": same contact and position");

    test.Shooter.Position = new Vector3(40, 2, 8);
    test.Hit();
    Require(known.KnownPlaces.Reports.Count == 2 && known.KnownPlaces.Reports[1].position == test.Shooter.Position,
        registration + ": next injury refreshes immediately");
    Require(test.Group.Adds == 1 && test.Bot.Memory.Reports == 2 && known.Status.Hits == 2,
        registration + ": contact reused and each injury counted once");
}

foreach (string scenario in new[] { "absent", "empty", "no-host", "A15", "disabled" })
{
    var test = new Trial(scenario);
    test.Group.RegisterExisting(test.Shooter);
    var known = test.Bot.EnemyController.CheckAddEnemy(test.Shooter);
    test.Bot.AllowImpact = scenario != "no-host";
    test.Bot.HandledDistantHit = scenario == "A15";
    SAINPlugin.LoadedPreset.GlobalSettings.Mind.CustomRoleInjuryReports = scenario != "disabled";
    test.Hit();
    Require(known.Status.Hits == 1 && test.HitByEnemy.EnemyWhoLastShotMe == known, scenario + ": native hit retained");
    Require(test.HitByEnemy.CustomRoleInjuryCount == 0 && known.KnownPlaces.Reports.Count == 0
        && test.Bot.Memory.Reports == 0, scenario + ": custom response skipped");
}
foreach (string scenario in new[] { "ally", "neutral", "dead", "no-shooter", "no-group", "already-listed", "unavailable" })
{
    var test = new Trial("base");
    test.Group.Ally = scenario == "ally";
    test.Group.Hostile = scenario != "neutral";
    test.Shooter.HealthController.IsAlive = scenario != "dead";
    if (scenario == "no-group") test.Bot.BotOwner.BotsGroup = null;
    if (scenario == "already-listed") test.Group.RegisterExisting(test.Shooter);
    test.Bot.EnemyController.NoEnemyInfo = scenario is "unavailable" or "already-listed";
    test.Hit(withShooter: scenario != "no-shooter");
    Require(test.HitByEnemy.CustomRoleInjuryCount == 0 && test.Bot.Memory.Reports == 0, scenario + ": no reveal");
    Require(test.Group.Adds == (scenario == "unavailable" ? 1 : 0), scenario + ": group registration count");
}
var failingObserver = new Trial("base");
failingObserver.Group.RegisterExisting(failingObserver.Shooter);
var existing = failingObserver.Bot.EnemyController.CheckAddEnemy(failingObserver.Shooter);
existing.KnownPlaces.ObserverThrows = true;
failingObserver.Hit();
Require(failingObserver.HitByEnemy.CustomRoleInjuryCount == 0, "observer exception does not mark the response complete");
Require(existing.Status.Hits == 1 && failingObserver.HitByEnemy.EnemyWhoLastShotMe == existing,
    "native hit still runs after an external observer throws");
existing.KnownPlaces.ObserverThrows = false;
failingObserver.Hit();
Require(failingObserver.HitByEnemy.CustomRoleInjuryCount == 1 && existing.Status.Hits == 2,
    "the next hit still reaches both registered and native handlers");
var journal=GameWorldComponent.Instance.TacticalJournal;
Require(journal.Hits==0,"Disabled journal received no hit events");
journal.Recording=true;
new Trial("base").Hit();
Require(journal.Hits==1,"Enabled journal receives one event per hit");
Console.WriteLine($"{checks} P07 checks passed.");

sealed class Trial
{
    public BotComponent Bot { get; } = new();
    public BotGroup Group { get; }
    public BotHitByEnemyClass HitByEnemy { get; }
    public Player Shooter { get; } = new();

    public Trial(string registration)
    {
        Group = Bot.BotOwner.BotsGroup;
        HitByEnemy = new BotHitByEnemyClass(Bot);
        SAINPlugin.LoadedPreset.GlobalSettings.Mind.CustomRoleInjuryReports = true;
        BotTypeDefinitions.BotTypes.Clear();
        if (registration != "absent")
        {
            BotTypeDefinitions.BotTypes[Bot.Info.Profile.WildSpawnType] = new BotType
            {
                BaseBrain = registration is "empty" or "list" ? null : "Custom",
                BrainsToApply = registration == "list" ? ["Custom"] : [],
            };
        }
    }

    public void Hit(bool withShooter = true) => HitByEnemy.GetHit(
        new DamageInfo { Player = withShooter ? new DamageSource { iPlayer = Shooter } : null }, default, 1);
}
