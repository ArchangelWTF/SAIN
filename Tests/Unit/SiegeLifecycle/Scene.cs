namespace UnityEngine
{
    public static class Time { public static float time; }
    public record struct Vector3(float x,float y,float z)
    {
        public static Vector3 up=>new(0,1,0);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    }
}
namespace EFT { public enum EnvironmentType { Outdoor,Indoor } }
namespace SAIN.Preset.Shared.Enums { public enum ESelfActionType { None,FirstAid } }
namespace SAIN.Preset.Shared.Models.Preset.Personalities
{ public enum EPersonality { Normal,Chad,GigaChad,Wreckless,Rat,Coward,Timmy,SnappingTurtle,Custom1 } }
namespace DrakiaXYZ.BigBrain.Brains { public class CustomLayer { public class ActionData {} } }
namespace EFT { internal record BotOwner(SAIN.Components.BotComponent Bot); }
namespace SAIN.Preset.Shared.Enums { public enum ESquadDecision { None,WatchBuildingExit } }
namespace SAIN.Layers
{
    internal interface IBotAction {}
    internal abstract class BotAction(EFT.BotOwner owner, string name)
    {
        protected Components.BotComponent Bot => owner.Bot;
        public string Name { get; } = name;
        public virtual void Start() { Bot.BotActivation.CurrentAction=this; }
        public abstract void Update(DrakiaXYZ.BigBrain.Brains.CustomLayer.ActionData data);
        public virtual void OnSteeringTicked() {}
        public virtual void Stop() {}
    }
}
namespace SAIN
{
    public class General { public bool WatchBuildingExits=true; }
    public class Settings { public General General=new(); }
    public class ActivePreset { public Settings GlobalSettings=new(); }
    public static class SAINPlugin { public static ActivePreset LoadedPreset=new(); }
    internal static class TacticalRoleScope { public static bool Supports(Components.BotComponent b)=>b.Supported; }
    internal static class TacticalIntegration { public static bool Allows(Components.BotComponent b)=>b.Allowed; }
}
namespace SAIN.SAINComponent.Classes.SquadPlay
{
    using UnityEngine;
    internal class SiegeExit(string id,Vector3 center)
    {
        internal string Id=id;
        internal Vector3 Center=center;
        internal bool Resolved=true;
        internal Func<Vector3,bool> Visible;
        internal bool IsResolved(object registry,bool loaded)=>Resolved && loaded;
        internal bool VisibleFrom(Vector3 eye,double range)=>Visible(eye) && (Center-eye).sqrMagnitude<=range*range;
    }
    internal class SiegeBuilding { public List<SiegeExit> Exits=new(); }
    internal class Rooms
    {
        internal SiegeBuilding Map;
        internal bool Complete=true;
        internal object Doors=new();
        internal SiegeBuilding Find(Vector3 point,object controller,out string reason,out string door)
        { reason=Map == null ? "unresolved-exit-door" : "mapped"; door="missing"; return Map; }
    }
    internal class DoorHandler { internal Rooms TacticalRooms=new(); internal object ResolveController()=>this; }
}
namespace SAIN.BotController.Classes
{
    using SAIN.Components;
    internal class Squad
    {
        internal Dictionary<string,BotComponent> Members=new();
        internal BotComponent LeaderComponent;
        internal SAINComponent.Classes.SquadPlay.SquadSiege Siege=new();
    }
}
namespace SAIN.Components
{
    using UnityEngine;
    using SAIN.BotController.Classes;
    using SAIN.SAINComponent.Classes.SquadPlay;
    using SAIN.Preset.Shared.Enums;
    using SAIN.Preset.Shared.Models.Preset.Personalities;
    internal class Place { public float TimeSincePositionUpdated; public Vector3 Position; }
    internal class Places
    {
        public Place LastSeenPlace=new(), LastSquadSeenPlace;
        public Place LastKnownPlace=>LastSeenPlace ?? LastSquadSeenPlace;
        public float TimeLastKnownUpdated=>0;
        public bool SearchedAllKnownLocations=>false;
    }
    internal class Toggle(bool start)
    {
        public bool Value=start;
        public event Action<bool> OnToggle;
        public void CheckToggle(bool value, float now)
        {
            if (value==Value) return;
            Value=value;
            OnToggle?.Invoke(value);
        }
    }
    internal class Enemy
    {
        public bool Active=true, IsVisible;
        public BotComponent Bot;
        public Enemy Events=>this;
        public Toggle OnEnemyKnownChanged=new(true), OnSearch=new(false);
        public bool EnemyKnown=>OnEnemyKnownChanged.Value;
        public static bool IsEnemyActive(Enemy enemy)=>enemy.Active;
        public string EnemyProfileId="contact";
        public Vector3 EnemyPosition;
        public Places KnownPlaces=new();
    }
    internal class SquadData { public Squad SquadInfo=new(); }
    internal class Player { public EFT.EnvironmentType Environment; public Vector3 Velocity; }
    internal class Location { public bool IsIndoors; }
    internal class Memory { public Location Location=new(); public bool IsUnderFire; }
    internal class Owner { public Memory Memory=new(); }
    internal class DoorTactic { public bool Active; }
    internal class Decision
    {
        public ESelfActionType CurrentSelfDecision;
        public ESquadDecision CurrentSquadDecision=ESquadDecision.WatchBuildingExit;
        public Decision EnemyDecisions=>this;
        public bool LeaveQuietly(Enemy enemy)=>false;
    }
    internal class Danger { public Vector3? GrenadeDangerPoint; }
    internal class Contacts { public List<Enemy> KnownEnemies=new(); }
    internal class Info { public EPersonality Personality; }
    internal class Activation { public object CurrentAction; public Toggle BotActiveToggle=new(true); }
    internal class SearchProbe
    {
        public SearchProbe Decider=>this;
        public void ReportTacticalSearch(Enemy enemy,string reason,float duration,float quiet) {}
    }
    internal class Transform { public Vector3 EyePosition; }
    internal class Movement
    {
        public Movement CharacterController=>this;
        public float TargetMoveSpeed=.65f;
        public int Brakes;
        public void SetTargetMoveSpeed(float speed)=>TargetMoveSpeed=speed;
        public void StopForSiege(){ Brakes++; SetTargetMoveSpeed(0); }
        public void LookToPoint(Vector3 point) {}
    }
    public class BotComponent(string id)
    {
        internal Movement Mover=new();
        internal Movement PlayerComponent=>Mover;
        internal Movement Steering=>Mover;
        internal SearchProbe Search=new();
        internal string Id=id;
        internal bool BotActive=true, IsDead, SAINLayersActive=true, Supported=true, Allowed=true;
        internal SquadData Squad=new(); internal Enemy GoalEnemy=new(); internal Transform Transform=new();
        internal Vector3 Position; internal Player Player=new(); internal Memory Memory=new(); internal Owner BotOwner=new();
        internal DoorTactic DoorTactic=new(); internal Decision Decision=new(); internal Danger Grenade=new();
        internal Contacts EnemyController=new(); internal Info Info=new(); internal Activation BotActivation=new();
    }
    internal record Entry(string Actor,string Stage,string Target,string Exit);
    internal class Journal
    {
        internal List<Entry> Entries=new();
        internal bool WritesActions;
        internal List<(string Stage, string Target, float Exits)> Probes=new();
        internal void Record(BotComponent bot,string kind,string stage,string detail,float value,string target)
        {
            if(kind!="siege-probe") throw new Exception("Unexpected diagnostic");
            Probes.Add((stage,target,value));
        }
        internal void Record(BotComponent bot,string kind,string stage,string target,string detail)=>
            Entries.Add(new(bot.Id,stage,target,detail));
    }
    internal class GameWorldComponent
    { internal static GameWorldComponent Instance=new(); internal DoorHandler Doors=new(); internal Journal TacticalJournal=new(); }
}

namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class EnemyData
    {
        internal Components.Enemy Enemy;
    }
}
namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses
{
    public partial class EnemyKnownChecker
    {
        public string LastSearchRelease { get; private set; }
        internal bool ReleaseSearch;
        private string CheckTacticalSearch(float now)=>ReleaseSearch ? "visited" : null;
        public int WatchResets;
        private void ClearSearchWatch() => WatchResets++;
    }
}
