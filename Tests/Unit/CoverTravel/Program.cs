using EFT;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes;
using UnityEngine;
using UnityEngine.AI;

var window = new FacingWindow();
window.Observe(1f,true);
if (window.Ready(1.25f)) throw new Exception("A single sample is insufficient");
window.Observe(1.1f,false);
window.Observe(1.2f,true);
window.Observe(1.3f,true);
if (window.Ready(1.3f)) throw new Exception("Turning through the contact cone");
window.Observe(1.45f,true);
if (!window.Ready(1.45f) || window.Ready(2f)) throw new Exception("Sustained or stale facing");
window.Observe(1.46f,false);
if (window.Ready(1.46f)) throw new Exception("Turning away must clear the indication immediately");
var settings = new TacticalCoverTravelSettings();
int checks = 0;
void Check(bool expected, float sightAge, float distance, float cover)
{
    bool actual = settings.FaceContact(sightAge,distance*distance,cover*cover);
    if (actual != expected)
        throw new Exception($"Travel decision for age={sightAge}, contact={distance} m, cover={cover} m: {actual}");
    checks++;
}

Check(true,0,20,10);
Check(true,3.999f,30,8.001f);
Check(false,4,30,9);
Check(false,0,30.001f,9);
Check(false,1,20,8);
Check(false,1,20,2);
Check(false,-.01f,20,10);
Check(false,float.NaN,20,10);
Check(false,0,float.NaN,10);
Check(false,0,20,float.PositiveInfinity);
settings.Enabled = false;
Check(false,0,10,20);
settings.Enabled = true;
settings.CloseDistance = 13;
settings.VisionAge = 1.5f;
settings.ShortDash = 5;
Check(true,1,12,5.1f);
Check(false,1,12,5);
Check(false,1,13.1f,8);
Check(false,1.5f,12,8);
settings.CloseDistance = float.NaN;
settings.ShortDash = 85;
settings.VisionAge = 0;
settings.Update();
if (settings.CloseDistance != 30 || settings.ShortDash != 12 || settings.VisionAge != .5f) throw new Exception("Settings bounds");
void Observe(bool expected, float angle, float speed = 1f, float distance = 12f)
{
    float radians = angle * MathF.PI / 180;
    if (expected != CoverTravelObservation.Facing(speed * speed, MathF.Sin(radians), MathF.Cos(radians), 0, distance))
        throw new Exception($"Travel observation at {angle} degrees, {speed} m/s, {distance} m");
    checks++;
}
// Customs, M3-snakexxx at 18:47 and DUMBOLDORE at 08:22.
Observe(true, 30);
Observe(false, 178);
Observe(false, 102);
Observe(true, -44);
Observe(false, 46);
Observe(false, 0, 0);
Observe(false, 0, 1, 0);
Observe(false, float.NaN);

void Require(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}

// The bot lost the player while reloading just beyond 30 m, then kept
// walking away with a full rifle even though the sight line was open.
var travel = new SAINCoverClass();
var bot = travel.Bot;
var enemy = bot.GoalEnemy;
var path = bot.ActivePath;
Time.time = 4.27f;
bot.HaveBullets = false;
bot.Reloading = true;
bot.AimStatus = AimStatus.AimComplete;
travel.Tick();
Require(bot.Requested == new Vector3(0, 1.3f, 30.3f) && bot.AimStatus == AimStatus.NoTarget, "Reload kept stale aim or faced the route");
Require(!travel.FacingContactWhileWalking, "The first frame must not count as sustained facing");
Time.time += .25f;
// In Woods the current point failed a later cover scan mid-reload.
// The bot was still walking the same route with an open line of fire.
travel.CoverPoint_MovingTo.IsBad = true;
travel.Tick();
Require(bot.Requested == new Vector3(0, 1.3f, 30.3f) && path.Requests == 0, "A cover rescan turned a limping reloader away");
Require(travel.FacingContactWhileWalking, "The actual gaze did not register");
bot.LookDirection = new(0, 0, -1);
Require(!travel.FacingContactWhileWalking, "A request cannot replace actual gaze");
Time.time = 6.97f;
bot.Reloading = false;
bot.HaveBullets = true;
enemy.IsVisible = false;
enemy.TimeSinceSeen = 1.27f;
travel.Tick();
Require(bot.Requested == new Vector3(0, 1.3f, 30.3f), "Failed to look back at the remembered position after reload");
travel.CoverPoint_MovingTo.IsBad = false;
travel.Player.Injury = EPhysicalCondition.RightLegDamaged;
travel.CoverPoint_MovingTo.Position = new(0, 0, -6);
travel.Tick();
Require(bot.Requested?.z > 0 && path.Requests == 0, "A short route cannot require an impossible sprint or cancel the existing one");
travel.Player.CanSprint = true;
travel.Tick();
Require(bot.Requested?.z < 0 && path.SprintReason == "runToCover" && path.Requests == 0, "Sprint must resume immediately");

void Guard(string reason, Action<SAINCoverClass> setup)
{
    var instance = new SAINCoverClass();
    setup(instance);
    instance.Tick();
    Require(!(instance.Bot.Requested?.z > 0) && instance.Bot.ActivePath.Requests == 0, reason);
}
Guard("No injury", x => x.Player.Injury = EPhysicalCondition.None);
Guard("Already sprinting", x => x.Player.IsSprintEnabled = true);
Guard("No weapon", x => x.Player.HandsController = null);
Guard("No rounds and no reload", x => x.Bot.HaveBullets = false);
Guard("Medicine", x => x.Bot.Using = true);
Guard("Blocked line of sight", x => x.Bot.GoalEnemy.InLineOfSight = false);
Guard("Blocked shot", x => x.Bot.GoalEnemy.CanShoot = false);
Guard("No personal sighting", x => x.Bot.GoalEnemy.LastSeenPlace = null);
Guard("Expired sighting", x => x.Bot.GoalEnemy.TimeSinceSeen = 4);
Guard("Door transit", x => x.Bot.ProtectEntryPath = true);
Guard("Flashed", x => x.Bot.IsFlashed = true);
Guard("Manual fire", x => x.Bot.Reason = EShootReason.Suppress);
Guard("Already shooting", x => x.Bot.Shooting = true);
Guard("Active aim", x => x.Bot.AimStatus = AimStatus.AimComplete);
Guard("Cover reached", x => x.CoverInUse = x.CoverPoint_MovingTo);
Guard("Already sheltered", x => x.CoverPoint_MovingTo.BotInThisCover = true);
Guard("Spotted cover", x => x.CoverPoint_MovingTo.Spotted = true);
Guard("A rejected point must not interrupt a sprint", x =>
{
    x.Player.Injury = EPhysicalCondition.None;
    x.Player.CanSprint = true;
    x.Bot.GoalEnemy.LastSeenPlace.Position = new(0, 0, 20);
    x.CoverPoint_MovingTo.IsBad = true;
});
Guard("Spotted cover during reload", x =>
{
    x.Bot.Reloading = true;
    x.CoverPoint_MovingTo.IsBad = true;
    x.CoverPoint_MovingTo.Spotted = true;
});
Guard("Crawling", x => x.Bot.ActivePath.Crawling = true);
Guard("Incomplete path", x => x.Bot.ActivePath.PathStatus = NavMeshPathStatus.PathPartial);
Guard("Tactics off", x => x.Bot.Allowed = false);
Guard("Unsupported role", x => x.Bot.Supported = false);
Guard("Dead", x => x.Bot.IsDead = true);
Guard("Ending", x => x.Bot.GameEnding = true);
Guard("No sighting under fire", x => { x.Bot.GoalEnemy.Seen = false; x.Bot.UnderFireTime = Time.time; });
var config = SAINPlugin.LoadedPreset.GlobalSettings.General.CoverTravel;
config.Enabled = false;
Guard("Setting off", _ => { });
config.Enabled = true;
config.VisionAge = .8f;
Guard("Custom memory", x => x.Bot.GoalEnemy.TimeSinceSeen = .9f);

Console.WriteLine($"{checks + 1} cover travel boundary and settings checks passed.");
