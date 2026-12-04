namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x=x, y=y, z=z;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 zero=>default;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>this*(1/magnitude);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
    }
    public struct Rotation(float degrees)
    {
        public static Vector3 operator *(Rotation r,Vector3 axis)
        {
            double a=r.Degrees*Math.PI/180;
            return new((float)(axis.x*Math.Cos(a)-axis.z*Math.Sin(a)),axis.y,(float)(axis.x*Math.Sin(a)+axis.z*Math.Cos(a)));
        }
        private float Degrees=>degrees;
    }
    public class Transform { public Vector3 position; public Transform parent; public float heading; }
    public class Collider(object owner) { public T GetComponentInParent<T>() where T:class=>owner as T; }
    public struct RaycastHit { public Collider collider; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Mathf { public static float Lerp(float a,float b,float t)=>a+(b-a)*t; }
    public static class Physics
    {
        public static Func<bool,float,int,Collider[]> Results;
        public static readonly List<(bool sweep,float radius,int capacity)> Calls=[];
        public static readonly List<Vector3> SwingTips=[];
        public static int OverlapCapsuleNonAlloc(Vector3 a,Vector3 b,float radius,Collider[] hits,int mask,QueryTriggerInteraction trigger)
        {
            Calls.Add((false,radius,hits.Length));
            if (radius < .1f) SwingTips.Add(b);
            var injected=Results(false,radius,hits.Length);
            int n=Math.Min(hits.Length,injected.Length);
            Array.Copy(injected,hits,n);
            return n;
        }
        public static int CapsuleCastNonAlloc(Vector3 a,Vector3 b,float radius,Vector3 direction,RaycastHit[] hits,float length,int mask,QueryTriggerInteraction trigger)
        {
            Calls.Add((true,radius,hits.Length));
            var injected=Results(true,radius,hits.Length);
            int n=Math.Min(hits.Length,injected.Length);
            for(int i=0;i<n;i++) hits[i].collider=injected[i];
            return n;
        }
    }
}
namespace EFT { public class Player {} }
namespace EFT.Interactive
{
    using UnityEngine;
    public class WorldInteractiveObject
    {
        public static Vector3 GetRotationAxis(int forward,Transform transform)=>new Rotation(transform.heading)*new Vector3(1f,0f,0f);
    }
    public class Door : WorldInteractiveObject
    {
        public int DoorForward;
        public float CloseAngle,OpenAngle=90f;
        public Transform transform=new(){ parent = new Transform() };
        public Rotation GetDoorRotation(float a)=>new(a);
    }
}
public class LayersMaskController
{
    public const int PlayerStaticCollisionsMask=1,HighPolyWithTerrainMask=2,PlayerMask=4,PlayerStaticDoorMask=8;
}
