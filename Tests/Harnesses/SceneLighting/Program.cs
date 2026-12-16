using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

int checks = 0;
void Check(bool ok, string why)
{
    if (!ok) throw new Exception(why);
    checks++;
}
void Near(float actual, float expected, string why) => Check(Math.Abs(actual - expected) < .0001f, why);
var target = new EFT.Player();
var fixture = new Light { intensity = 2f, range = 6f };
float Scene(params Light[] lights)
{
    UnityEngine.Object.Scene = lights;
    var sampler = new SceneExposure();
    sampler.RefreshFixtures(Time.time);
    return sampler.Read(target, Vector3.up, Time.time, false);
}
TOD_Sky.Instance = null;
Check(Scene() < 0, "missing signals defer to native");
Near(ExposureResponse.Multiplier(float.NaN, 50), 1, "invalid exposure defers to native");
LightmapSettings.lightProbes = new LightProbes();
LightProbes.Intensity = 0.4f;
Near(Scene(), .4f, "baked illumination");
LightmapSettings.lightProbes = null;
fixture.transform.position = new Vector3(1, 1, 0);
Physics.Wall = true;
Near(Scene(fixture), 0, "light behind a wall gives no illumination");
Physics.Wall = false;
fixture.type = LightType.Spot;
fixture.transform.forward = Vector3.right;
Near(Scene(fixture), 0, "spotlight points away");
fixture.transform.forward = Vector3.left;
Check(Scene(fixture) >= .6f, "spotlight cone illuminates target");
fixture.enabled = false;
fixture.Owner = new CullingLightObject { CurrentLightIntensity = 2 };
Check(Scene(fixture) >= .6f, "Fika guest's fixture survives distance culling");
((CullingLightObject)fixture.Owner).IsLightEnabled = false;
Near(Scene(fixture), 0, "switched-off fixture stays off");
fixture.Parent = target;
Check(Scene(fixture) < 0, "held devices excluded from scene lamps");
fixture.Parent = new Camera();
Check(Scene(fixture) < 0, "render-camera lights excluded");
fixture.Parent = null;
fixture.Owner = null;
fixture.enabled = true;
UnityEngine.Object.Scene = [fixture];
var once = new SceneExposure();
once.RefreshFixtures(Time.time);
int searches = UnityEngine.Object.Searches;
once.RefreshFixtures(Time.time + 60);
Check(UnityEngine.Object.Searches == searches, "lights are searched once while the scenes stay the same");
UnityEngine.SceneManagement.SceneManager.sceneCount++;
once.RefreshFixtures(Time.time);
Check(UnityEngine.Object.Searches == searches + 1, "a newly loaded scene is searched");
var lampPosition = fixture.transform.position;
fixture.transform.position += Vector3.right * 2;
Check(once.Read(new EFT.Player(), Vector3.up, Time.time, false) < 0, "a light that left its place is ignored");
fixture.transform.position = lampPosition;
fixture.gameObject.activeInHierarchy = false;
Check(Scene(fixture) < 0, "an inactive lamp gives no light");
fixture.gameObject.activeInHierarchy = true;
Physics.Wall = true;
Physics.Lines = 0;
Check(
    Scene(Enumerable.Repeat(fixture, 12).ToArray()) < 0 && Physics.Lines == 8,
    "dense occluded lights defer to SAIN within the ray budget"
);
Physics.Wall = false;
Check(
    ExposureResponse.Check(2, 20, false, false, 0, -10, -10, false, false) == ExposureReason.Sample,
    "unseen targets have no implicit memory at raid start"
);
Check(
    ExposureResponse.Check(10, 20, false, true, 15, 15, 15, false, false) == ExposureReason.Sample,
    "future timestamps do not grant memory"
);
TOD_Sky.Instance = new() { SunDirection = Vector3.up };
Physics.Roof = true;
UnityEngine.Object.Scene = [];
foreach (bool nvg in new[]{ false, true })
foreach (bool lamp in new[]{ false, true })
foreach (float hitAge in new[]{ 8f, 8.01f })
foreach (float seenAge in new[]{ 10f, 10.01f })
{
    var expected = seenAge <= 10 ? ExposureReason.Contact : hitAge <= 8 ? ExposureReason.Hit :
        nvg ? ExposureReason.NightVision : lamp ? ExposureReason.Light : ExposureReason.Sample;
    Check(ExposureResponse.Check(32, 29, false, true, 32-seenAge, 32-hitAge, -1, nvg, lamp) == expected,
        "Independent recent sight, damage, NVG and white light");
}
Check(ExposureResponse.Multiplier(0,6)==1 && System.Math.Abs(ExposureResponse.Multiplier(0,30)-1.35f)<.00001
    && ExposureResponse.Multiplier(0,31)==ExposureResponse.Multiplier(0,30), "Six to thirty metres, capped at 1.35");
SamplingChecks.RunCrowdedScene(Check);
Console.WriteLine($"Scene lighting: {checks} checks passed.");
