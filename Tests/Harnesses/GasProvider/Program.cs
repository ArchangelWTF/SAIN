using BepInEx.Bootstrap;
using EFT;
using Manimal.CSGas;
using Manimal.CSGas.Gas;
using SAIN.Interop;
using UnityEngine;

int checks = 0;
void Require(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    checks++;
}

var provider = new ManimalGasBridge();
Require(!provider.Discover() && !provider.HasTrackedVolumes, "optional provider absent");
var assembly = typeof(CsGasCloud).Assembly;
Require(!provider.Bind(assembly, new Version(3, 0, 0)), "unknown version isolated");
foreach (var entry in new[] { (GasVariant.Cs, "CS"), (GasVariant.Rda68, "RDA-68"), (GasVariant.Rda78, "RDA-78") })
{
    Require(provider.Bind(assembly, new Version(2, 0, 1)), provider.Status);
    Time.Set(1);
    var cloud = new CsGasCloud { Variant = entry.Item1 };
    provider.Add(cloud, false);
    Require(provider.Owns(cloud._smoke) && !provider.Owns(new SmokeGrenade()), "canister identity");
    Require(provider.Inside(default, out var id, out _, out _, out var label) && label == entry.Item2, "sphere variant");
    Require(!provider.ExposureReady(id), "initial delay");
    Time.Set(5);
    var volume = cloud._emitter = new VolumetricGasEmitter();
    provider.Add(volume, true, cloud._smoke);
    cloud.Dead = true;
    Require(provider.Inside(default, out id, out _, out _, out label) && label == entry.Item2, "volume retains its variant");
    Time.Set(6);
    Require(provider.ExposureReady(id), "volume retains canister birth");
    foreach (string protection in new[] { "None", "Respirator", "Full" })
        Require(provider.Protection(new Player { Protection = protection }) == protection, "provider protection");
    Require(!provider.Inside(new Vector3(12, 0, 0), out _, out _, out _), "outside the actual volume");
    provider.Clear();
    Require(!provider.HasTrackedVolumes, "clear raid-owned volumes");
}
Require(provider.Bind(assembly, new Version(2, 0, 1)), "provider for retained source test");
var lateCloud = new CsGasCloud { Variant = GasVariant.Cs };
lateCloud._smoke.WeaponSource = new GasItem { TemplateId = "6a9854955358fa10380b8509" };
var earlyVolume = lateCloud._emitter = new VolumetricGasEmitter();
provider.Add(earlyVolume, true, lateCloud._smoke);
provider.Add(lateCloud, false);
lateCloud.Dead = true;
Require(provider.Inside(default, out _, out _, out _, out var fromItem) && fromItem == "RDA-78",
    "emitter registered before cloud keeps the world item's template after canister removal");
string path = Environment.GetEnvironmentVariable("SAIN_CSGAS_CLIENT") ??
    "C:/Games/SPT-4.1/BepInEx/plugins/CSGas/CSGasClient.dll";
ManimalContractTests.Run(path);
Console.WriteLine($"{checks} gas provider checks passed");
