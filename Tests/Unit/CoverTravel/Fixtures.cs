using EFT;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

// Keep the real cover steering and sample window. Only stub the engine inputs
// and record which direction and sprint requests actually reach the mover.
namespace UnityEngine
{
    internal static class Time { public static float time; }
    internal record struct Vector3(float x, float y, float z)
    {
        public static Vector3 up => new(0, 1, 0);
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => a + b * -1;
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
    }
}

namespace UnityEngine.AI { internal enum NavMeshPathStatus { PathComplete, PathPartial } }

namespace EFT
{
    internal enum EPhysicalCondition { None, LeftLegDamaged, RightLegDamaged }
    internal enum AimStatus { NoTarget, AimComplete }
    internal class Player
    {
        internal class FirearmController { }
        internal object HandsController = new FirearmController();
        internal Vector3 Velocity = new(0, 0, -1.5f);
        internal bool IsSprintEnabled, CanSprint;
        internal EPhysicalCondition Injury = EPhysicalCondition.LeftLegDamaged;
        internal bool PhysicalConditionIs(EPhysicalCondition c) => Injury == c;
        internal Player MovementContext => this;
    }
}

namespace SAIN.SAINComponent.Classes.Mover
{
    internal class IBotPathData
    {
        internal bool Moving = true, Crawling;
        internal NavMeshPathStatus PathStatus = NavMeshPathStatus.PathComplete;
        internal string SprintReason = "runToCover";
        internal int Requests;
        internal void RequestStartSprint(ESprintUrgency _, string reason) { Requests++; SprintReason = reason; }
        internal void RequestEndSprint(ESprintUrgency _, string reason) { Requests++; SprintReason = reason; }
    }
}

namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    internal class Enemy
    {
        internal bool Seen = true, IsVisible = true, CanShoot = true, InLineOfSight = true;
        internal float TimeSinceSeen;
        internal Enemy KnownPlaces => this;
        internal Place LastSeenPlace = new();
        internal Vector3? LastKnownPosition => LastSeenPlace?.Position;
    }

    internal class Place
    {
        internal Vector3 Position = new(0, 0, 30.3f);
        internal object Collider = new();
        internal Place CoverData => this;
        internal bool BotInThisCover, IsBad, Spotted;
    }
}

namespace SAIN.SAINComponent.Classes
{
    internal static class SAINPlugin
    {
        internal static class LoadedPreset
        {
            internal static class GlobalSettings
            {
                internal static class General { internal static readonly TacticalCoverTravelSettings CoverTravel = new(); }
            }
        }
    }
    internal static class TacticalIntegration { internal static bool Allows(TravelBot bot) => bot.Allowed; }
    internal static class TacticalRoleScope { internal static bool Supports(TravelBot bot) => bot.Supported; }

    internal class TravelBot
    {
        internal bool Allowed = true, Supported = true, SAINLayersActive = true, BotActive = true, IsDead, GameEnding;
        internal readonly Enemy GoalEnemy = new();
        internal readonly Vector3 Position = new();
        internal Vector3 LookDirection = new(0, 0, 1);
        internal TravelBot Mover => this;
        internal IBotPathData ActivePath = new();
        internal bool Moving => ActivePath.Moving;
        internal TravelBot ManualShoot => this;
        internal TravelBot Aim => this;
        internal TravelBot DoorOpener => this;
        internal TravelBot Flashed => this;
        internal TravelBot Steering => this;
        internal TravelBot Medecine => this;
        internal TravelBot Memory => this;
        internal TravelBot WeaponManager => this;
        internal TravelBot Reload => this;
        internal float UnderFireTime;
        internal EShootReason Reason;
        internal AimStatus AimStatus;
        internal bool Shooting, Using, Reloading, IsFlashed, ProtectEntryPath, HaveBullets = true;
        internal void LoseAimTarget() => AimStatus = AimStatus.NoTarget;
        internal Vector3? Requested;
        internal void LookToMovingDirection() => Requested = new(0, 0, -1);
        internal void LookToPoint(Vector3 p) => Requested = p;
    }

    public partial class SAINCoverClass
    {
        internal readonly Player Player = new();
        internal readonly TravelBot Bot = new();
        private TravelBot BotOwner => Bot;
        private bool CheckStartRun(Enemy enemy, out string reason) { reason = "restored"; return Player.CanSprint; }
        internal Place CoverInUse;
        internal Place CoverPoint_MovingTo = new() { Position = new(0, 0, -19) };
        internal void Tick()
        {
            Bot.Requested = null;
            UpdateTravelFacing(Bot.GoalEnemy);
            SteerCoverWalker(Bot.GoalEnemy, Bot.Reloading || Bot.Using);
        }
    }
}
