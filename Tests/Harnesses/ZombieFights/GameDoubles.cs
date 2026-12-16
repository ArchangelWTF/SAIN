using System;
using System.Collections.Generic;
using SAIN.Layers.Combat.Solo;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    }
    public static class Time { public static float time; }
}
namespace DrakiaXYZ.BigBrain.Brains
{
    public class CustomLayer { public class ActionData; }
}
namespace EFT
{
    public class BotOwner { public WeaponManagerDouble WeaponManager = new(); }
    public class WeaponManagerDouble { public MeleeDouble Melee = new(); }
    public class MeleeDouble { public void RunToEnemyUpdate() { } }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy
    {
        public bool IsZombie, IsVisible, Armed;
        public Vector3? LastKnownPosition = new(0, 0, 0);
        public float KnownDistance, RealDistance, TimeSinceSeen, TimeSinceLastKnownUpdated;
        public StatusDouble Status = new();
        public PathDouble Path = new();
        public bool IsShooter() => Armed && !IsZombie;
    }
    public class StatusDouble { public bool ShotMeRecently, ShotAtMeRecently; }
    public class PathDouble { public object PathToEnemy = new(); }
}
namespace SAIN.Layers.Combat.Solo
{
    public interface IBotAction;
    public abstract class BotAction(EFT.BotOwner owner, string name) : IBotAction
    {
        protected EFT.BotOwner BotOwner => owner;
        public BotDouble Bot = new();
        public string Name => name;
        public bool CanShoot;
        protected bool TryShootAnyTarget(Enemy enemy) { Bot.Shots++; return CanShoot; }
        public abstract void Update(DrakiaXYZ.BigBrain.Brains.CustomLayer.ActionData data);
        public virtual void OnSteeringTicked() { }
        public virtual void Stop() { }
    }
    public class BotDouble
    {
        public Enemy GoalEnemy;
        public Vector3 Position;
        public bool IsDead;
        public int Shots;
        public MoverDouble Mover = new();
        public SquadDouble Squad = new();
        public SteeringDouble Steering = new();
    }
    public class SquadDouble { public bool BotInGroup = true; public Dictionary<string, BotDouble> Members = []; }
    public class SteeringDouble
    {
        public bool Known, Looked;
        public bool SteerByPriority(Enemy enemy, bool random) => Known && !random;
        public bool LookToLastKnownEnemyPosition(Enemy enemy) => Looked = true;
    }
    public class MoverDouble
    {
        public string Last = "";
        public DogFightDouble DogFight;
        public MoverDouble() => DogFight = new(this);
        public void SetTargetPose(float pose) { }
        public void Stop() => Last = "stop";
        public bool WalkToPointByWay(object path) { Last = "hunt"; return true; }
    }
    public class DogFightDouble(MoverDouble mover)
    {
        public bool Reset;
        public void DogFightMove(bool aggressive, Enemy enemy) => mover.Last = aggressive ? "advance" : "back";
        public void ResetDogFightStatus() => Reset = true;
    }
}

internal class EnemyList : List<Enemy>
{
    public enum EBotListSortType { ByRealDistance }
    public void SortBy(EBotListSortType type) => Sort((a, b) => a.RealDistance.CompareTo(b.RealDistance));
    public void FilterByPredicateNonAlloc(List<Enemy> result, Predicate<Enemy> match)
    {
        result.Clear();
        result.AddRange(FindAll(match));
    }
}
internal partial class Targets
{
    public EnemyList KnownEnemies = [], VisibleEnemies = [];
    public Enemy _goalEnemy;
    private readonly List<Enemy> _preAllocList = [];
    public Enemy Close() => FindCloseZombie();
    public Enemy Visible() => SelectVisibleEnemy(.75f, .33f);
}
