using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.WeaponFunction;

var settings = new TacticalTravelAimSettings();
var policy = new TravelAim();
int checks = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    checks++;
}
bool Lower(float at, TravelAimRoute route = TravelAimRoute.Cover, string enemy = "A",
    bool wish = true, bool safe = true, float speed = 1, float sinceShot = 3) =>
    policy.Lower(settings, at, wish, route, enemy, safe, speed, sinceShot);

Check(!Lower(0, TravelAimRoute.None), "Unknown action");
Check(!Lower(.1f, wish:false), "Native sights already lowered");
Check(!Lower(.2f, speed:.149f), "Minimum horizontal velocity");
Check(!Lower(.3f, sinceShot:.299f), "Shot delay");
Check(Lower(.4f, speed:.15f, sinceShot:.3f), "Exact movement and firing boundaries");
Check(!Lower(.5f, safe:false), "Fire preparations, cover or busy hands can interrupt");
Check(!Lower(.7f) && Lower(1), "Stability after release");
Check(!Lower(1.1f, enemy:"B") && !Lower(1.2f, enemy:"B"), "Changing opponent releases ownership");
Check(Lower(1.6f, enemy:"B"), "New stable opponent");
Check(!Lower(1.7f, TravelAimRoute.Retreat,"B") && Lower(2.2f, TravelAimRoute.Retreat,"B"), "Route changes release before resuming");
settings.Retreat = false;
Check(!Lower(2.3f, TravelAimRoute.Retreat,"B"), "Independent retreat switch");
settings.Cover = false;
Check(!Lower(3), "Independent cover switch");
Check(Lower(3.1f, TravelAimRoute.Flee), "Grenade escape");
settings.Flee = false;
Check(!Lower(3.2f, TravelAimRoute.Flee), "Independent escape switch");
Check(Lower(4, TravelAimRoute.Push), "Non-firing push");
settings.Push = false;
Check(!Lower(4.1f, TravelAimRoute.Push), "Independent push switch");
settings.Cover = true;
Check(!Lower(5, speed:float.NaN) && !Lower(5, sinceShot:float.PositiveInfinity), "Invalid inputs");
Check(Lower(6) && !Lower(1) && Lower(1.5f), "Clock reset cannot strand the next encounter");
settings.Enabled = false;
Check(!Lower(1.6f) && !policy.Active, "Feature switch releases active movement");
settings.Stability = float.NaN;
settings.Refresh = 99;
settings.Update();
Check(settings.Stability == .4f && settings.Refresh == .2f, "Preset limits");
Console.WriteLine($"{checks} tactical travel aim checks passed.");
