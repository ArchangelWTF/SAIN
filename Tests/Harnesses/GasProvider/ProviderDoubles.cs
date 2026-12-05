using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Dead;

        public static bool operator ==(Object? a, Object? b) =>
            ReferenceEquals(a, b)
            || (b is null && a?.Dead == true)
            || (a is null && b?.Dead == true);

        public static bool operator !=(Object? a, Object? b) => !(a == b);

        public override bool Equals(object? o) => ReferenceEquals(this, o);

        public override int GetHashCode() => base.GetHashCode();
    }

    public class Component : Object
    {
        static int next;
        private int id = ++next;

        public int GetInstanceID() => id;

        public Transform transform = new();
        public GameObject gameObject = new();
    }

    public class GameObject
    {
        public bool activeInHierarchy = true;
    }

    public struct Color { }

    public class Transform
    {
        public Vector3 position,
            lossyScale = new(1, 1, 1);
    }

    public class SphereCollider : Component
    {
        public float radius = 4;
    }

    public struct Vector3(float x, float y, float z)
    {
        public float x = x,
            y = y,
            z = z;
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this * (1 / magnitude) : new();

        public static Vector3 operator +(Vector3 a, Vector3 b) =>
            new(a.x + b.x, a.y + b.y, a.z + b.z);

        public static Vector3 operator -(Vector3 a, Vector3 b) =>
            new(a.x - b.x, a.y - b.y, a.z - b.z);

        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);

        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;

        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
    }

    public struct Quaternion(float angle)
    {
        float angle = angle;

        public static Quaternion Euler(float x, float y, float z) => new(y);

        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            double a = q.angle * Math.PI / 180;
            return new(
                (float)(v.x * Math.Cos(a) + v.z * Math.Sin(a)),
                v.y,
                (float)(-v.x * Math.Sin(a) + v.z * Math.Cos(a))
            );
        }
    }

    public static class Mathf
    {
        public static int RoundToInt(float v) => (int)Math.Round(v);

        public static float Max(float a, float b) => Math.Max(a, b);

        public static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);
    }

    public static class Physics
    {
        public static bool Wall;

        public static bool Linecast(Vector3 a, Vector3 b, int mask) => Wall;
    }

    public static class Time
    {
        public static float time = 10,
            realtimeSinceStartup = 10;
        public static int frameCount;

        public static void Set(float t)
        {
            time = realtimeSinceStartup = t;
            frameCount++;
        }
    }
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T>(T v)
    {
        public T Value = v;
    }
}

namespace BepInEx.Bootstrap
{
    public class Info
    {
        public object Instance = new Manimal.CSGas.Plugin();
        public Metadata Metadata = new();
    }

    public class Metadata
    {
        public Version Version = new(2, 0, 0);
    }

    public static class Chainloader
    {
        public static Dictionary<string, Info> PluginInfos = new();
    }
}

namespace HarmonyLib
{
    public class Harmony
    {
        public void Patch(
            MethodInfo? m,
            HarmonyMethod? prefix = null,
            HarmonyMethod? postfix = null
        )
        {
            if (m == null)
                throw new MissingMethodException();
        }
    }

    public class HarmonyMethod(Type t, string n)
    {
        public int priority;
    }

    public static class Priority
    {
        public const int First = 800;
    }

    public static class AccessTools
    {
        const BindingFlags Flags =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static;

        public static FieldInfo? Field(Type t, string n) => t.GetField(n, Flags);

        public static MethodInfo? Method(Type t, string n, Type[]? args = null) =>
            args == null ? t.GetMethod(n, Flags) : t.GetMethod(n, Flags, null, args, null);
    }
}

namespace EFT
{
    public class Player
    {
        public string Protection = "None";
        public Hands HandsController = new();
    }

    public class Hands
    {
        public bool Busy;

        public bool IsInInteractionStrictCheck() => Busy;
    }

    public class Grenade : Component
    {
        public GrenadeSettings GrenadeSettings = new();
    }

    public class SmokeGrenade : Grenade
    {
        public SmokeSettings _smokeGrenadeSettings = new();
        public GasItem? WeaponSource;
    }
    public class GasItem { public string TemplateId = ""; }

    public class SmokeSettings
    {
        public SphereCollider _emissionArea = new();
    }

    public static class LayersMaskController
    {
        public const int GrenadeObstaclesColliderMask = 1;
    }

}
namespace Manimal.CSGas
{
    public class Plugin
    {
        public static BepInEx.Configuration.ConfigEntry<float> GasPointRadiusM = new(1.8f);
        public static BepInEx.Configuration.ConfigEntry<bool> GasRequiresLineOfSight = new(true);
    }

    public sealed class GasVariant
    {
        public static readonly GasVariant Cs = new(),
            Rda68 = new(),
            Rda78 = new();
    }
}

namespace Manimal.CSGas.Gas
{
    public class CsGasCloud : Component
    {
        internal enum GasProtection
        {
            None,
            Respirator,
            Full,
        }

        public bool _exploded = true;
        public VolumetricGasEmitter? _emitter;
        public EFT.SmokeGrenade _smoke = new();

        private void Start() { }

        public Manimal.CSGas.GasVariant Variant = Manimal.CSGas.GasVariant.Cs;
        public static int ProtectionCalls;

        private static GasProtection GetProtection(EFT.Player p)
        {
            ProtectionCalls++;
            return Enum.Parse<GasProtection>(p.Protection);
        }
    }

    public class VolumetricGasEmitter : Component
    {
        public Vector3 _origin;
        public bool _finished;
        public float _emitUntil = 30,
            _particleLifetime = 15;
        public Func<Vector3, bool> Test = p => p.sqrMagnitude < 25;

        public bool IsInside(Vector3 p, float radius) =>
            !(_finished && Time.time >= _emitUntil + _particleLifetime) && Test(p);

        public static VolumetricGasEmitter Create(
            EFT.SmokeGrenade smoke,
            GameObject templateSource
        ) => new();

        public static VolumetricGasEmitter Create(
            EFT.SmokeGrenade smoke,
            GameObject templateSource,
            Color tint
        ) => new();
    }
}

namespace EFT
{
    public class GrenadeSettings
    {
        public enum CollisionSounds
        {
            frag,
            smoke,
        }

        public CollisionSounds CollisionSound;
    }
}
namespace SAIN.Interop { internal static class GasIntegration { internal static void GasCloudCreated() { } internal static void GasEmitterCreated() { } } }
