using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.WeaponFunction;

int passed = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    passed++;
}

var settings = new TacticalDeviceSettings();
bool Ambush(bool known = true, bool visible = false, bool searching = false, float age = 1, float distance = 10, float speed = 0)
    => LightDiscipline.StayDark(settings, known, visible, searching, age, distance, speed);

Check(Ambush(), "a hidden known contact");
Check(!Ambush(known:false), "unknown contact");
Check(!Ambush(visible:true), "return control immediately on sight");
Check(!Ambush(searching:true), "native search lighting");
Check(!Ambush(age:60) && Ambush(age:59.9f), "lifetime boundary");
Check(!Ambush(distance:60) && Ambush(distance:59.9f), "distance boundary");
Check(!Ambush(speed:1.2f) && Ambush(speed:1.19f), "speed boundary");
Check(!Ambush(age:float.NaN) && !Ambush(speed:-1), "missing contact data");
settings.StayDark = false;
Check(!Ambush(), "independent ambush switch");
settings.Enabled = false;
settings.StayDark = true;
Check(Ambush(), "ambush works when normal device management is off");

var discipline = new LightDiscipline();
bool Hold(float t, float speed, bool seen = false, bool search = false) =>
    discipline.HoldDark(settings, t, true, seen, search, 1, 25, speed);
for (int i = 0; i < 340; i++)
    Check(Hold(i * .1f, (i & 1) == 0 ? 1.07f : 1.34f), "Customs walking cadence must not toggle the lights");
Check(!Hold(34.5f, 1.34f), "sustained walking releases the hold");
Check(Hold(35, 0) && !Hold(35.1f, 0, true), "visibility overrides the hold");
Check(Hold(36, 0) && !Hold(36.1f, 0, search:true), "search overrides the hold");
Check(Hold(37, 0), "ambush before weapon change");
discipline.Release();
Check(!Hold(37.1f, 2), "no inherited hold");
bool Rest(float time, bool eligible = true, float speed = 0) => discipline.RestDue(settings, time, eligible, speed);
Check(!Rest(0) && !Rest(2) && Rest(2.1f, speed:.5f), "strict delay, inclusive speed");
Check(!Rest(3, speed:.51f) && !Rest(4), "movement releases the episode");
Check(!Rest(7) && !Rest(12) && Rest(12.2f), "release preserves the ten-second cooldown");
discipline.Release();
Check(!Rest(13) && !Rest(17), "weapon handoff preserves cooldown");
Check(!Rest(1) && Rest(3.1f), "new raid clock resets cooldown");
Check(!Rest(15,false) && !Rest(16) && Rest(19), "rest must restart after combat");
Check(!Rest(float.NaN) && !Rest(25), "bad clock cannot issue a command");
settings.RestLights = false;
Check(!Rest(32), "independent rest switch");

settings = new TacticalDeviceSettings();
var switchGuard = new DeviceTransition();
Check(switchGuard.Allow(false,630), "Initial ambush");
switchGuard.Sent(false,630);
Check(!switchGuard.Allow(true,630.044) && !switchGuard.Allow(false,630.2), "No 44 ms inversion or repeated click");
Check(switchGuard.Allow(true,631.51), "A stable change is accepted");
switchGuard.Sent(true,631.51);
switchGuard.Sent(false,634);
switchGuard.Sent(true,636);
Check(!switchGuard.Allow(true,637) && switchGuard.Allow(false,638), "Suppress renewed clicks without preventing darkness");
switchGuard.Sent(false,638);
Check(!switchGuard.Allow(true,647.99) && switchGuard.Allow(true,648), "A burst expires without another polarity change");
Check(switchGuard.Allow(true,1), "Reset after clock rollback");
var lamp = new DeviceCommandClock();
var laser = new DeviceCommandClock();
Check(lamp.ShouldSend(true,false,0,settings), "issue the first command");
lamp.Sent(0,settings);
Check(!lamp.ShouldSend(true,false,.5,settings), "wait for native confirmation");
Check(laser.ShouldSend(true,false,.5,settings), "independent accessory clock");
Check(lamp.ShouldSend(true,false,1,settings), "retry after timeout");
lamp.Sent(1,settings);
Check(!lamp.ShouldSend(true,false,2,settings) && !lamp.ShouldSend(true,false,61.9,settings), "second failed attempt backs off");
Check(lamp.ShouldSend(true,false,62,settings), "retry at end of pause");
lamp.Sent(62,settings);
Check(!lamp.ShouldSend(true,true,62.1,settings), "observe confirmation");
Check(!lamp.ShouldSend(false,true,62.1,settings) && lamp.ShouldSend(false,true,62.3,settings), "contradictory requests keep minimum spacing");
lamp.Sent(62.3,settings);
lamp.Suspend();
Check(lamp.ShouldSend(false,true,62.6,settings), "handoff clears pending confirmation");
settings.ContactLifetime = float.NaN;
settings.CommandInterval = -8;
settings.InitialPause = 20;
settings.MaximumPause = 2;
settings.Update();
Check(settings.ContactLifetime == 60 && settings.CommandInterval == .1f && settings.MaximumPause == 20,
    "defaults and bounds after preset load");
Console.WriteLine($"{passed} tactical lighting checks passed.");
