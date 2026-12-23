using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
        public static Vector3 operator *(Vector3 a, float k) => new(a.x*k, a.y*k, a.z*k);
        public static Vector3 operator /(Vector3 a, float k) => a * (1f/k);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x + a.y*b.y + a.z*b.z;
        public float sqrMagnitude => Dot(this, this);
        public float magnitude => System.MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => this / magnitude;
    }

    static class Random
    {
        public static float value;
        public static Vector3 insideUnitCircle => new(.45f, .05f, 0);
        public static float Range(float min, float max) => (min + max) / 2f;
    }

    static class Time { public static float time; }
    enum QueryTriggerInteraction { Collide, Ignore }
    static class LayersMaskController { public const int Foliage = 2, HighPolyWithTerrainMask = 4; }
    static class Physics
    {
        public static bool Leaves;
        public static int Probes, Rays, BlockRay;
        public static bool CheckSphere(Vector3 center, float radius, int mask, QueryTriggerInteraction type)
        {
            if (mask != 2 || type != QueryTriggerInteraction.Collide) throw new System.Exception("Foliage mask");
            Probes++;
            return Leaves;
        }
        public static bool Raycast(Vector3 start, Vector3 line, float distance, int mask, QueryTriggerInteraction type)
        {
            if (mask != 4 || type != QueryTriggerInteraction.Ignore) throw new System.Exception("Solid mask");
            return ++Rays == BlockRay;
        }
    }
}

namespace SAIN.Models.Enums { public enum EShootReason { None, Suppress, Prefire } }
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy
    {
        public bool EnemyKnown = true, IsVisible, IsZombie, WithinPersonalityWindow = true;
        public Vector3? LastKnownPosition = new Vector3(0, 0, 15);
        public object EnemyPlayer => this;
        public string EnemyProfileId => "enemy";
    }
}

namespace SAIN.SAINComponent.Classes.WeaponFunction
{
    static class TacticalPresetPermissions { public static bool Suppress; }
    static class TacticalRoleScope { public static bool Supports(Actor actor, object target) => actor.Eligible; }
    static class TacticalIntegration
    {
        public static bool Awake;
        public static bool Allows(Actor actor) => actor.Authority;
        public static bool IsAwakeTarget(string id) => Awake;
    }

    public sealed class Actor
    {
        public Actor Info => this;
        public Actor PersonalitySettings => this;
        public Actor General => this;
        public Actor Decision => this;
        public Actor EnemyDecisions => this;
        public Actor Transform => this;
        public Actor WeaponData => this;
        public Actor ManualShoot => this;
        public Actor FriendlyFire => this;
        public Actor Steering => this;
        public bool Eligible = true, Authority = true, TARGET_SUPPRESS_TOGGLE = true;
        public bool SAINLayersActive = true, BotActive = true, ExecutedAvoidance, Wait, Ally;
        public Enemy GoalEnemy = new(), ObservedShotTarget;
        public Vector3 Position, FirePort = new(0, 1, 0), PointDirection = new(0, 0, 1);
        public Vector3 ShootPosition, Look;
        public int Events;
        public float Angle;
        public ESelfActionType CurrentSelfDecision;
        public EShootReason Reason;
        public bool WithholdShot(Enemy enemy) => Wait;
        public float AngleToPointFromLookDir(Vector3 point) => Angle;
        public void LookToPoint(Vector3 point) => Look = point;
        public bool UpdateFriendlyFireStatus(Vector3 aim, Vector3 origin, Vector3 direction, Actor actor) => !Ally;
        public void OnTacticalManeuver(string code, string description) => Events++;
    }

    public partial class SAINBotSuppressClass
    {
        public readonly Actor Bot = new();
        public readonly SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass GlobalSettings =
            SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass.CreateDetached();
        private Enemy EnemyBeingSuppressed;
        private float _suppressTime;
        public bool SuppressingTarget;
        public bool Pending => _foliageCue != null;
        public bool Attempt() => Pending && TryFoliageBurst(_foliageCue);
        public bool Continuing() => _firingAtSound && Time.time <= _suppressTime && CanContinueFoliageBurst();
        public bool Owns() => OwnsFoliageShot();
        private bool CanSuppressEnemy(Enemy enemy) => enemy.WithinPersonalityWindow;
        private bool SuppressPosition(Vector3 pos, Enemy enemy)
        {
            if (Bot.Ally) return false;
            Bot.ShootPosition = pos;
            Bot.ObservedShotTarget = EnemyBeingSuppressed = enemy;
            Bot.Reason = EShootReason.Suppress;
            return SuppressingTarget = true;
        }
    }
}
