extern alias MathUnity;
global using Color = MathUnity::UnityEngine.Color;
global using Mathf = MathUnity::UnityEngine.Mathf;
global using Vector3 = MathUnity::UnityEngine.Vector3;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static Light[] Scene = [];

        public static int Searches;
        public static T[] FindObjectsByType<T>(FindObjectsInactive _, FindObjectsSortMode __)
        {
            Searches++;
            return (T[])(object)Scene;
        }
    }

    public enum FindObjectsInactive
    {
        Include,
    }

    public enum FindObjectsSortMode
    {
        None,
    }

    public enum LightType
    {
        Directional,
        Point,
        Spot,
    }

    public enum QueryTriggerInteraction
    {
        Ignore,
    }

    public class Camera;

    public class GameObject
    {
        public bool activeInHierarchy = true;
    }

    public class Transform
    {
        public Vector3 position,
            forward = Vector3.forward;
    }

    public class Light : Object
    {
        public GameObject gameObject = new();
        public Transform transform = new();
        public LightType type = LightType.Point;
        public bool enabled = true;
        public float intensity = 1f,
            range = 10f,
            spotAngle = 45f;
        public Color color = Color.white;
        public object? Parent,
            Owner;

        public T? GetComponentInParent<T>(bool includeInactive)
            where T : class => Parent as T;

        public T? GetComponent<T>()
            where T : class => Owner as T;
    }

    public static class Time
    {
        public static float time,
            realtimeSinceStartup;
        public static int frameCount;
    }

    public static class Physics
    {
        public static bool Roof,
            Wall;
        public static int Lines;

        public static bool Raycast(
            Vector3 origin,
            Vector3 direction,
            float distance,
            int mask,
            QueryTriggerInteraction trigger
        ) => Roof;

        public static bool Linecast(
            Vector3 from,
            Vector3 to,
            int mask,
            QueryTriggerInteraction trigger
        )
        {
            Lines++;
            return Wall;
        }
    }

    public static class LightmapSettings
    {
        public static LightProbes? lightProbes;
    }

    public class LightProbes
    {
        public int count = 1;
        public static float Intensity;

        public static void GetInterpolatedProbe(
            Vector3 eye,
            object? renderer,
            out LightProbes probe
        ) => probe = new();

        public void Evaluate(Vector3[] directions, Color[] colors) =>
            Array.Fill(colors, new Color(Intensity, Intensity, Intensity));
    }
}

public class CullingLightObject
{
    public bool IsLightEnabled = true;
    public float CurrentLightIntensity = 1f;
}

public class TOD_Sky
{
    public static TOD_Sky? Instance;
    public bool Initialized = true;
    public Vector3 SunDirection;
}

public static class LayersMaskController
{
    public const int HighPolyWithTerrainMask = 1;
}

namespace UnityEngine.SceneManagement
{
    public static class SceneManager
    {
        public static int sceneCount = 1;
    }
}

namespace EFT
{
    public class Player
    {
        public bool IsYourPlayer;
    }
}

