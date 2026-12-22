global using EFT;

namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => x*x+y*y+z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k) => new(a.x*k,a.y*k,a.z*k);
    }
    public sealed class Transform
    {
        public Vector3 position;
        public Transform parent;
        public string name;
        public int Inverses;
        public Vector3 InverseTransformPoint(Vector3 p) { Inverses++; return p-position; }
        public Vector3 TransformPoint(Vector3 p) => p+position;
    }
    public sealed class Collider
    {
        public Transform transform=new();
        public Bounds bounds=new(new(1,1,1));
        public Vector3 ClosestPoint(Vector3 p) => p;
    }
    public record struct Bounds(Vector3 size)
    {
        public Vector3 center;
        public float SqrDistance(Vector3 point)
        {
            static float Gap(float value, float middle, float length) => MathF.Max(0, MathF.Abs(value - middle) - length / 2);
            return new Vector3(Gap(point.x, center.x, size.x), Gap(point.y, center.y, size.y), Gap(point.z, center.z, size.z)).sqrMagnitude;
        }
    }
    public readonly record struct RaycastHit(Collider Hit, int Id = 0)
    {
        public static int Lookups;
        public Collider collider { get { Lookups++; return Hit; } }
        public int colliderInstanceID => Id == 0 && Hit != null ? 1 : Id;
    }
    public struct LayerMask { }
    public struct Quaternion { public static Quaternion identity => default; }
    public static class Random
    {
        public static int Draws;
        public static Vector3 insideUnitSphere => new(++Draws * .0125f, .22f, -.4f);
    }
    public static class Time { public static float time; }
    public static class Physics
    {
        public static Collider[] Hits=[];
        public static int OverlapBoxNonAlloc(Vector3 origin,Vector3 extents,Collider[] dest,Quaternion rot,LayerMask mask)
        { Array.Copy(Hits,dest,Hits.Length); return Hits.Length; }
    }
}
namespace EFT
{
    public enum EBodyPart { Head }
    public enum EBodyPartColliderType { Head }
    public sealed class BifacialTransform { }
    public sealed class BodyPartCollider
    {
        public EBodyPartColliderType BodyPartColliderType;
        public UnityEngine.Collider Collider=new();
        public UnityEngine.Transform transform=>Collider.transform;
    }
}
namespace SAIN.Models.Structs
{
    public struct SAINBodyPartRaycast
    {
        public UnityEngine.Vector3 CastPoint;
        public EFT.EBodyPart PartType;
        public EFT.EBodyPartColliderType ColliderType;
    }
}
namespace SAIN.SAINComponent.SubComponents.CoverFinder
{
    public class CoverPoint { }
}
