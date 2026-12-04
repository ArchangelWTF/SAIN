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
SamplingChecks.RunCrowdedScene(Check);
Console.WriteLine($"Scene lighting: {checks} checks passed.");
