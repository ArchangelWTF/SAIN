namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x=x, y=y, z=z;
        public static Vector3 up => new(0,1,0);
        public float sqrMagnitude => x*x + y*y + z*z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b,a.y*b,a.z*b);
    }
    public static class Physics
    {
        public static bool Cover;
        public static bool Linecast(Vector3 a, Vector3 b, int mask) => Cover;
    }
    public static class Time { public static float time; }
    public class Transform { public Vector3 position; }
}
namespace EFT
{
    public class GrenadeSettings
    {
        public enum CollisionSounds { frag, smoke }
        public CollisionSounds CollisionSound;
    }
    public class Throwable
    {
        public event Action<Throwable> DestroyEvent;
        public void Destroy() => DestroyEvent?.Invoke(this);
    }
    public class Grenade : Throwable
    {
        public int Id;
        public object WeaponSource = new InventoryLogic.ThrowWeap();
        public GrenadeSettings GrenadeSettings = new();
        public UnityEngine.Transform transform = new();
    }
    public class SmokeGrenade : Grenade { }
}
namespace EFT.InventoryLogic { public class ThrowWeap { public bool IsDummy; public string ThrowType = "normal"; } }
public static class LayersMaskController { public static int HighPolyWithTerrainMask = 1; }
public static class Logger { public static void LogError(Exception error) { } }
namespace SAIN.Models.Enums { public enum EGrenadeReaction { None, Scatter, Push } }
namespace SAIN.SAINComponent.SubComponents
{
    public class GrenadeTrackerClass(TestBot b, EFT.Grenade grenade, UnityEngine.Vector3 point, float t, bool observe)
    {
        public EFT.Grenade Grenade = grenade;
        public UnityEngine.Vector3 DangerPoint = point;
        public float TimeThrown = UnityEngine.Time.time;
    }
}
public class TestBot { public string ProfileId="owner"; public UnityEngine.Vector3 Position; public bool Allowed = true; }
public static class TacticalRoleScope { public static bool Supports(TestBot b) => true; }
public static class TacticalIntegration { public static bool Allows(TestBot b) => b.Allowed; }
namespace SAIN.SAINComponent.Classes.WeaponFunction
{
    using SAIN.Models.Enums;
    using SAIN.SAINComponent.SubComponents;
    public partial class GrenadeReactionClass
    {
        internal static class GlobalSettings { internal static Settings General = new(); }
        internal class Settings { public bool TrackOwnGrenades=true; public float OwnGrenadeRefresh=.1f, OwnGrenadeExitPadding=4, OwnGrenadeDepartureGrace=.7f; }
        public TestBot Bot = new();
        public GrenadeTrackerClass DangerGrenade;
        public EGrenadeReaction Reaction;
        private void SetReaction(EGrenadeReaction value, float distance) => Reaction=value;
        public void Add(EFT.Grenade grenade) => RegisterOwnProjectile(grenade);
        public void Explode(string owner, int id) => OwnProjectileExploded(owner,id);
        public void Tick(float time) { UnityEngine.Time.time=time; DangerGrenade=null; Reaction=EGrenadeReaction.None; UpdateOwnDanger(); }
        public void Clear() => ClearOwnProjectiles();
    }
}
