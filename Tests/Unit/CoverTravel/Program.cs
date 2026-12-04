using SAIN.Preset.Shared.GlobalSettings.Categories;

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
Console.WriteLine($"{checks + 1} cover travel boundary and settings checks passed.");
