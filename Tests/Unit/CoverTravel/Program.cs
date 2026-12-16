using SAIN.Preset.Shared.GlobalSettings.Categories;

using SAIN.SAINComponent.Classes;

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
Console.WriteLine($"{checks + 1} cover travel boundary and settings checks passed.");
