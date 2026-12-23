using System;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

var count = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    count++;
}

Vector3 estimate = new(0, 0, 15);
SAINBotSuppressClass Reset()
{
    Time.time = 10;
    UnityEngine.Random.value = .1f;
    TacticalIntegration.Awake = TacticalPresetPermissions.Suppress = Physics.Leaves = true;
    Physics.Probes = Physics.Rays = Physics.BlockRay = 0;
    return new();
}

void Hear(SAINBotSuppressClass s, bool shot = false) => s.HearFoliageCue(s.Bot.GoalEnemy, estimate, 10, shot);

var s = Reset();
Check(!s.Attempt() && Physics.Probes == 0, "Silent target");
s.HearFoliageCue(new(), estimate, 10, true);
s.HearFoliageCue(s.Bot.GoalEnemy, estimate, 8, false);
s.HearFoliageCue(s.Bot.GoalEnemy, estimate, 10.1f, false);
s.HearFoliageCue(s.Bot.GoalEnemy, new(float.NaN, 0, 0), 10, true);
Check(!s.Pending && Physics.Probes == 0, "Different contact, stale sound or invalid estimate");
s.Bot.GoalEnemy.IsZombie = true;
Hear(s);
Check(!s.Pending && Physics.Probes == 0, "No suppression against zombies");
foreach (Action<Actor> block in new Action<Actor>[]
{
    a => a.GoalEnemy.EnemyKnown = false,
    a => a.GoalEnemy.IsVisible = true,
    a => a.GoalEnemy.WithinPersonalityWindow = false,
    a => a.Wait = true,
    a => a.ExecutedAvoidance = true,
    a => a.Eligible = false,
    a => a.Authority = false,
    a => a.SAINLayersActive = false,
    a => a.BotActive = false,
    a => a.TARGET_SUPPRESS_TOGGLE = false,
    a => TacticalPresetPermissions.Suppress = false,
    a => TacticalIntegration.Awake = false,
    a => a.CurrentSelfDecision = ESelfActionType.FirstAid,
})
{
    s = Reset();
    block(s.Bot);
    Hear(s);
    Check(!s.Pending && Physics.Probes == 0, "Ineligible before hearing");
    s = Reset();
    Hear(s);
    block(s.Bot);
    Time.time += .5f;
    Check(!s.Attempt() && s.Bot.Events == 0, "Blocked during reaction time");
    s = Reset();
    Hear(s);
    Time.time += .5f;
    Check(s.Attempt() && s.Continuing(), "Eligible reaction");
    block(s.Bot);
    Check(!s.Continuing(), "Blocked during burst");
}

s = Reset();
s.GlobalSettings.General.BushSuppression.Enabled = false;
Hear(s, true);
Check(!s.Pending && Physics.Probes == 0, "Disabled bush suppression skips foliage queries");
s.GlobalSettings.General.BushSuppression.Enabled = true;
Hear(s);
s.GlobalSettings.General.BushSuppression.Enabled = false;
Time.time += .5f;
Check(!s.Attempt() && s.Bot.Events == 0, "Disabled during reaction");
s = Reset();
Hear(s);
Time.time += .5f;
Check(s.Attempt() && s.Continuing(), "Burst starts before disabling");
s.GlobalSettings.General.BushSuppression.Enabled = false;
Check(!s.Continuing(), "Disabled during burst");

foreach (bool shot in new[] { false, true })
{
    s = Reset();
    var settings = s.GlobalSettings.General.BushSuppression;
    settings.GunshotChance = shot ? 0f : 100f;
    settings.RustleChance = shot ? 100f : 0f;
    UnityEngine.Random.value = 0f;
    Hear(s, shot);
    Check(!s.Pending && Physics.Probes == 0, "Zero chance skips the roll and leaves the other sound available");
    UnityEngine.Random.value = 1f;
    Hear(s, !shot);
    Check(s.Pending, "100 percent accepts the upper RNG bound");
    s = Reset();
    settings = s.GlobalSettings.General.BushSuppression;
    settings.Cooldown = .5f;
    settings.RustleChance = settings.GunshotChance = 75f;
    UnityEngine.Random.value = .76f;
    Hear(s, shot);
    Check(!s.Pending, "Rejected above custom threshold");
    UnityEngine.Random.value = .74f;
    Time.time = 10.49f;
    s.HearFoliageCue(s.Bot.GoalEnemy, estimate, Time.time, shot);
    Check(!s.Pending && Physics.Probes == 1, "Cooldown starts even on refusal");
    Time.time = 10.5f;
    s.HearFoliageCue(s.Bot.GoalEnemy, estimate, Time.time, shot);
    Check(s.Pending && Physics.Probes == 2, "Custom cooldown and chance");
    Time.time = 11f;
    s.HearFoliageCue(s.Bot.GoalEnemy, estimate, Time.time, shot);
    Check(Physics.Probes == 2, "Short cooldown cannot reset a pending reaction");
}

foreach (float radius in new[] { 0f, .5f, 1.1f, 5f })
{
    s = Reset();
    var settings = s.GlobalSettings.General.BushSuppression;
    settings.MaxDistance = 60f;
    settings.AimRadius = radius;
    var far = new Vector3(0, 0, 60f);
    s.Bot.GoalEnemy.LastKnownPosition = far;
    s.HearFoliageCue(s.Bot.GoalEnemy, far, Time.time, true);
    Time.time += .5f;
    Check(s.Attempt() && s.Continuing(), "Configured range beyond 37m passes both checks");
    Check(MathF.Abs(s.Bot.ShootPosition.x - .45f * radius) < .00001f, "Scatter around estimated sound");
}
s = Reset();
s.GlobalSettings.General.BushSuppression.MaxDistance = 14f;
Hear(s);
Check(!s.Pending && Physics.Probes == 0, "Shorter reaction range");
s = Reset();
s.Bot.GoalEnemy.LastKnownPosition = null;
Hear(s);
s.Bot.GoalEnemy.LastKnownPosition = new Vector3(7, 0, 15);
Hear(s);
s.Bot.GoalEnemy.LastKnownPosition = estimate;
s.Bot.Position = new(0, 0, -21);
Hear(s);
s.Bot.Position = estimate;
Hear(s);
Check(!s.Pending && Physics.Probes == 0, "No prior contact, remote contact or range failure");
s = Reset();
Physics.Leaves = false;
for (var i = 0; i < 10; i++) Hear(s, true);
Check(!s.Pending && Physics.Probes == 1, "Gunfire in the open");
s = Reset();
UnityEngine.Random.value = .5f;
Hear(s);
Check(!s.Pending, "Rustle roll rejected");
for (var i = 0; i < 39; i++)
{
    Time.time = 10 + i * .1f;
    s.HearFoliageCue(s.Bot.GoalEnemy, estimate, Time.time, true);
}
Check(!s.Pending && Physics.Probes == 1, "No reroll on subsequent bullets");
Time.time = 14.01f;
s.HearFoliageCue(s.Bot.GoalEnemy, estimate, Time.time, true);
Check(s.Pending && Physics.Probes == 2, "Gunshot accepted after cooldown");
Time.time += 1.26f;
Check(!s.Attempt(), "Expired cue");

s = Reset();
Hear(s);
Check(s.Pending && !s.Attempt() && Physics.Rays == 0, "No instant fire");
Time.time += .5f;
s.Bot.Angle = 19;
Check(s.Attempt() && s.Bot.Events == 0, "Look before firing");
Check(s.TurningToFoliageCue(s.Bot.GoalEnemy, out var point) && s.Bot.Look == point, "Steer to cue");
Check(!s.TurningToFoliageCue(new(), out _), "No steering override for another contact");
s.Bot.Angle = 0;
s.Bot.PointDirection = new(1, 0, 0);
Check(s.Attempt() && s.Bot.Events == 0, "Barrel still turning");
s.Bot.PointDirection = new(0, 0, 1);
s.Bot.GoalEnemy.LastKnownPosition = new Vector3(3, 0, 16);
Check(s.Attempt() && s.Bot.Events == 1 && s.Bot.ShootPosition == point && point.x != 0, "Fire at the noisy patch only");
Check(s.Continuing() && s.Owns(), "Own burst");
s.Bot.Ally = true;
Check(!s.Continuing(), "Friendly crossing");
s.Bot.Ally = false;
s.Bot.Reason = EShootReason.Prefire;
Check(!s.Owns() && !s.Continuing(), "Preserve unrelated prefire");
s.Bot.Reason = EShootReason.Suppress;
Time.time += .27f;
Check(!s.Continuing(), "Short burst");

foreach (var blocked in new[] { 1, 2, 0 })
{
    s = Reset();
    Hear(s);
    Time.time += .5f;
    Physics.BlockRay = blocked;
    s.Bot.Ally = blocked == 0;
    Check(!s.Attempt() && s.Bot.Events == 0, "Wall on aim or barrel ray, or friendly in lane");
}
s = Reset();
Hear(s);
Time.time += .5f;
s.Bot.Reason = EShootReason.Prefire;
Check(!s.Attempt() && s.Bot.Reason == EShootReason.Prefire, "No takeover");
s = Reset();
Hear(s);
Time.time += .5f;
s.Bot.GoalEnemy = new();
Check(!s.Attempt(), "Changed target");
Console.WriteLine($"{count} foliage reaction checks passed.");
