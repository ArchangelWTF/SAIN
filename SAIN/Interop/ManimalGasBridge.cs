#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace SAIN.Interop;

// Optional, version-pinned read-only integration. No copied gas simulation or hard DLL reference.
internal sealed class ManimalGasBridge
{
    internal const string Guid = "com.manimal.csgas";
    private Type _cloud = null!;
    private Type _emitter = null!;
    private FieldInfo _exploded = null!;
    private FieldInfo _cloudEmitter = null!;
    private FieldInfo _smoke = null!;
    private FieldInfo _origin = null!;
    private FieldInfo _finished = null!;
    private FieldInfo _until = null!;
    private FieldInfo _lifetime = null!;
    private FieldInfo _pointRadius = null!;
    private FieldInfo _requiresLineOfSight = null!;
    private MethodInfo _contains = null!;
    private MethodInfo _protection = null!;
    private MethodInfo _start = null!;
    private MethodInfo _create = null!;
    private FieldInfo? _variantField;
    private object? _csVariant;
    private object? _rda68Variant;
    private object? _rda78Variant;

    private readonly struct TrackedComponent
    {
        private readonly WeakReference<Component> _reference;
        internal readonly int Id;
        internal readonly float Born;

        internal TrackedComponent(Component c, float? born = null)
        {
            _reference = new(c);
            Id = c.GetInstanceID();
            Born = born ?? Time.time;
        }

        internal bool TryGetTarget(out Component? c)
        {
            return _reference.TryGetTarget(out c);
        }
    }

    private readonly List<TrackedComponent> _clouds = new();
    private readonly List<TrackedComponent> _emitters = new();

    // Scalar labels survive a canister disappearing; components remain weakly referenced.
    private readonly Dictionary<int, string> _emitterVariants = new();

    internal bool HasTrackedVolumes
    {
        get { return _clouds.Count != 0 || _emitters.Count != 0; }
    }

    internal bool Ready;
    internal string Status = "Manimal-CSGas absent";
    internal string Provider = "Manimal-CSGas";

    internal bool Bind(Assembly assembly, System.Version version)
    {
        Ready = false;
        Clear();
        _variantField = null;
        _csVariant = _rda68Variant = _rda78Variant = null;
        Provider = "Manimal-CSGas " + version;
        bool variants = version == new System.Version(2, 0, 1);
        if (!variants && version != new System.Version(2, 0, 0))
        {
            Status = "Unsupported Manimal-CSGas version " + version;
            return false;
        }

        try
        {
            _cloud = assembly.GetType("Manimal.CSGas.Gas.CsGasCloud", true)!;
            _emitter = assembly.GetType("Manimal.CSGas.Gas.VolumetricGasEmitter", true)!;
            var plugin = assembly.GetType("Manimal.CSGas.Plugin", true)!;

            FieldInfo F(Type t, string name, Type expected, bool isStatic = false)
            {
                var f = AccessTools.Field(t, name);
                if (f == null || f.FieldType != expected || f.IsStatic != isStatic)
                {
                    throw new MissingMemberException(t.FullName + "." + name);
                }

                return f;
            }

            _exploded = F(_cloud, "_exploded", typeof(bool));
            _cloudEmitter = F(_cloud, "_emitter", _emitter);
            _smoke = F(_cloud, "_smoke", typeof(SmokeGrenade));
            _origin = F(_emitter, "_origin", typeof(Vector3));
            _finished = F(_emitter, "_finished", typeof(bool));
            _until = F(_emitter, "_emitUntil", typeof(float));
            _lifetime = F(_emitter, "_particleLifetime", typeof(float));
            _pointRadius = F(plugin, "GasPointRadiusM", typeof(ConfigEntry<float>), true);
            _requiresLineOfSight = F(plugin, "GasRequiresLineOfSight", typeof(ConfigEntry<bool>), true);
            if (variants)
            {
                var kind = assembly.GetType("Manimal.CSGas.GasVariant", true)!;
                _variantField = F(_cloud, "Variant", kind);
                _csVariant = F(kind, "Cs", kind, true).GetValue(null);
                _rda68Variant = F(kind, "Rda68", kind, true).GetValue(null);
                _rda78Variant = F(kind, "Rda78", kind, true).GetValue(null);
                if (
                    _csVariant == null
                    || _rda68Variant == null
                    || _rda78Variant == null
                    || ReferenceEquals(_csVariant, _rda68Variant)
                    || ReferenceEquals(_csVariant, _rda78Variant)
                    || ReferenceEquals(_rda68Variant, _rda78Variant)
                )
                {
                    throw new MissingMemberException("gas variants");
                }
            }

            _contains =
                AccessTools.Method(_emitter, "IsInside", new[] { typeof(Vector3), typeof(float) })
                ?? throw new MissingMethodException("gas IsInside");
            _protection =
                AccessTools.Method(_cloud, "GetProtection", new[] { typeof(Player) }) ?? throw new MissingMethodException("gas protection");
            _start = AccessTools.Method(_cloud, "Start", Type.EmptyTypes) ?? throw new MissingMethodException("gas Start");
            _create =
                AccessTools.Method(
                    _emitter,
                    "Create",
                    variants
                        ? new[] { typeof(SmokeGrenade), typeof(GameObject), typeof(Color) }
                        : new[] { typeof(SmokeGrenade), typeof(GameObject) }
                ) ?? throw new MissingMethodException("gas Create");
            if (
                _contains.IsStatic
                || _contains.ReturnType != typeof(bool)
                || !_protection.IsStatic
                || !_protection.ReturnType.IsEnum
                || string.Join(",", Enum.GetNames(_protection.ReturnType)) != "None,Respirator,Full"
                || _start.IsStatic
                || _start.ReturnType != typeof(void)
                || !_create.IsStatic
                || _create.ReturnType != _emitter
            )
            {
                throw new MissingMemberException("gas contract");
            }

            Ready = true;
            Status = Provider + " compatible" + (variants ? " (CS, RDA-68, RDA-78)" : " (CS)");
            return true;
        }
        catch (Exception e)
        {
            Ready = false;
            Status = "Manimal-CSGas contract unavailable: " + e.GetBaseException().Message;
            return false;
        }
    }

    internal bool Discover()
    {
        try
        {
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out var p))
            {
                Ready = false;
                Clear();
                Status = "Manimal-CSGas absent";
                return false;
            }

            if (p.Instance == null)
            {
                Ready = false;
                Status = "Manimal-CSGas did not load";
                return false;
            }

            return Bind(p.Instance.GetType().Assembly, p.Metadata.Version);
        }
        catch (Exception e)
        {
            Ready = false;
            Status = "Manimal-CSGas unavailable: " + e.GetBaseException().Message;
            return false;
        }
    }

    internal void Hook(Harmony h)
    {
        h.Patch(_start, postfix: new HarmonyMethod(typeof(GasIntegration), nameof(GasIntegration.GasCloudCreated)));
        h.Patch(_create, postfix: new HarmonyMethod(typeof(GasIntegration), nameof(GasIntegration.GasEmitterCreated)));
    }

    internal void Add(Component c, bool volume, SmokeGrenade? source = null)
    {
        if (!Ready || c == null)
        {
            return;
        }

        var list = volume ? _emitters : _clouds;
        Prune();
        foreach (var w in list)
        {
            if (w.TryGetTarget(out var v) && ReferenceEquals(v, c))
            {
                return;
            }
        }

        if (list.Count >= 64)
        {
            throw new InvalidOperationException("gas cloud safety limit");
        }

        float born = Time.time;
        string label = _variantField == null ? "CS" : SourceVariant(source) ?? "Unknown";
        if (volume && source != null)
        {
            foreach (var w in _clouds)
            {
                if (w.TryGetTarget(out var v) && v != null && ReferenceEquals(_smoke.GetValue(v), source))
                {
                    born = w.Born;
                    if (label == "Unknown")
                    {
                        label = Variant(v);
                    }

                    break;
                }
            }
        }

        list.Add(new(c, born));
        if (volume)
        {
            _emitterVariants[c.GetInstanceID()] = label;
        }
    }

    private static string? SourceVariant(SmokeGrenade? grenade)
    {
        return grenade?.WeaponSource?.TemplateId.ToString() switch
        {
            "6a5d6a5f4ed8c025a0a2cff0" => "CS",
            "6a9854e0788619fe8502a6b7" => "RDA-68",
            "6a9854955358fa10380b8509" => "RDA-78",
            _ => null,
        };
    }

    private string Variant(Component c)
    {
        if (_variantField == null)
        {
            return "CS";
        }

        var source = SourceVariant(_smoke.GetValue(c) as SmokeGrenade);
        if (source != null)
        {
            return source;
        }

        var kind = _variantField.GetValue(c);
        return ReferenceEquals(kind, _csVariant) ? "CS"
            : ReferenceEquals(kind, _rda68Variant) ? "RDA-68"
            : ReferenceEquals(kind, _rda78Variant) ? "RDA-78"
            : "Unknown";
    }

    private void Prune()
    {
        // At most 64 entries; keep label storage bounded even when grenades are destroyed between samples.
        for (int i = _emitters.Count - 1; i >= 0; i--)
        {
            if (!_emitters[i].TryGetTarget(out var c) || c == null)
            {
                _emitterVariants.Remove(_emitters[i].Id);
                _emitters.RemoveAt(i);
            }
        }

        _clouds.RemoveAll(w => !w.TryGetTarget(out var c) || c == null);
    }

    internal string Protection(Player p)
    {
        return _protection.Invoke(null, new object[] { p })?.ToString() ?? throw new InvalidOperationException("missing gas protection");
    }

    internal bool Inside(Vector3 head, out string id, out Vector3 center, out int active)
    {
        return Inside(head, out id, out center, out active, out _);
    }

    internal bool Inside(Vector3 head, out string id, out Vector3 center, out int active, out string variant)
    {
        id = "";
        variant = "";
        center = default;
        active = 0;
        bool found = false;
        if (!Ready)
        {
            return false;
        }

        Prune();
        float radius = ((ConfigEntry<float>)_pointRadius.GetValue(null)!).Value;
        if (float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0 || radius > 5)
        {
            throw new InvalidOperationException("invalid gas radius");
        }

        foreach (var w in _emitters)
        {
            if (w.TryGetTarget(out var c) && c != null && c.gameObject.activeInHierarchy)
            {
                if ((bool)_finished.GetValue(c)! && Time.time >= (float)_until.GetValue(c)! + (float)_lifetime.GetValue(c)!)
                {
                    continue;
                }

                active++;
                if ((bool)_contains.Invoke(c, new object[] { head, radius })!)
                {
                    found = true;
                    id = "volume:" + c.GetInstanceID();
                    center = (Vector3)_origin.GetValue(c)!;
                    variant = _emitterVariants.TryGetValue(c.GetInstanceID(), out var label) ? label : "Unknown";
                }
            }
        }

        foreach (var w in _clouds)
        {
            if (w.TryGetTarget(out var c) && c != null && c.gameObject.activeInHierarchy && (bool)_exploded.GetValue(c)!)
            {
                // A live emitter is authoritative, including its lingering cloud after the canister disappears.
                if (_cloudEmitter.GetValue(c) is Component e && e != null)
                {
                    continue;
                }

                var grenade = _smoke.GetValue(c) as SmokeGrenade;
                if (grenade == null)
                {
                    continue;
                }

                var area = grenade._smokeGrenadeSettings?._emissionArea;
                if (area == null || !area.gameObject.activeInHierarchy)
                {
                    continue;
                }

                active++;
                var scale = area.transform.lossyScale;
                float size = area.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                var pos = area.transform.position;
                if ((head - pos).sqrMagnitude > size * size)
                {
                    continue;
                }

                if (
                    ((ConfigEntry<bool>)_requiresLineOfSight.GetValue(null)!).Value
                    && Physics.Linecast(pos, head, LayersMaskController.GrenadeObstaclesColliderMask)
                )
                {
                    continue;
                }

                found = true;
                id = "sphere:" + c.GetInstanceID();
                center = pos;
                variant = Variant(c);
            }
        }

        return found;
    }

    internal bool Owns(Grenade grenade)
    {
        if (!Ready || grenade == null)
        {
            return false;
        }

        foreach (var w in _clouds)
        {
            if (w.TryGetTarget(out var c) && c != null && ReferenceEquals(_smoke.GetValue(c), grenade))
            {
                return true;
            }
        }

        return false;
    }

    internal bool ExposureReady(string id)
    {
        foreach (var w in _emitters)
        {
            if (id == "volume:" + w.Id)
            {
                return Time.time - w.Born >= 5;
            }
        }

        foreach (var w in _clouds)
        {
            if (id == "sphere:" + w.Id)
            {
                return Time.time - w.Born >= 5;
            }
        }

        return false;
    }

    internal void Clear()
    {
        _clouds.Clear();
        _emitters.Clear();
        _emitterVariants.Clear();
    }
}
