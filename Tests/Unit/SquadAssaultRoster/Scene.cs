global using Random = UnityEngine.Random;
global using BotSquadContainer = SAIN.BotController.Classes.Squad;
using SAIN.BotController.Classes;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
namespace EFT { public enum ETagStatus { Healthy, Injured, BadlyInjured, Dying } }
namespace SAIN.Models.Enums { public enum EEnemyAction { None, UsingSurgery } }
namespace SAIN.SAINComponent.Classes.Info { }
namespace UnityEngine
{
    internal static class Time { public static float time; }
    internal static class Random { internal const float value=.1f; }
    public record struct Vector3(float X)
    {
        public float magnitude=>Math.Abs(X);
        public Vector3 normalized=>new(Math.Sign(X));
        public static float Dot(Vector3 a,Vector3 b)=>a.X*b.X;
        public float sqrMagnitude => X*X;
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.X-b.X);
    }
}
namespace UnityEngine.AI { public enum NavMeshPathStatus { PathComplete,PathPartial } }
namespace SAIN.Preset.Shared.Enums
{
    public enum ECombatDecision { None,Freeze,Search,Retreat }
    public enum ESquadDecision
    {
        None,PushSuppressedEnemy,HoldPositions,CoverSquadThrow,WatchBuildingExit,
        GroupSearch,Suppress,Help,Search,Regroup
    }
    public enum ESelfActionType { None,FirstAid }
}
namespace SAIN.Preset.Shared.Models.Preset.Personalities { public enum EPersonality { Normal,Custom,None } }
namespace SAIN.Layers.Combat.Solo { internal class RushEnemyAction {} internal class FreezeAction {} }
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy
    {
        public Enemy EnemyPlayer=>this;
        public Enemy Status=>this;
        public string ProfileId=>EnemyProfileId;
        public EFT.ETagStatus HealthStatus;
        public SAIN.Models.Enums.EEnemyAction VulnerableAction;
        public bool IsVisible,Seen,IsInPronePose;
        public object SuppressionTarget;
        public float TimeSinceSeen;
        public Vector3 EnemyPosition;
        public string EnemyProfileId="target"; public float TimeSinceLastKnownUpdated,PathLength=20;
        public Enemy Path=>this; public UnityEngine.AI.NavMeshPathStatus PathToEnemyStatus;
        public Enemy Events=>this; public Enemy PersonalOpportunity=>this;
        public bool IsInterrupted(float now)=>false; public bool IsOpen(float now)=>true; public Enemy GetObservedOpponent()=>this;
        public (string Value,float Confidence,float ObservedAt) Injury = ("possibly-injured",1,3);
    }
}
namespace SAIN.BotController.Classes
{
    public class Squad
    {
        public Squad SquadInfo=>this;
        public Dictionary<string,BotComponent> Members=new();
        public bool BotInGroup=true, IAmLeader;
        public BotComponent LeaderComponent;
        public Squad CoordinatedThrow=>this;
        public Squad Siege=>this;
        public Squad ObservedAssault=>this;
        public bool ShouldHold(BotComponent bot)=>false;
        public bool TryHold(BotComponent bot)=>false;
        public bool TryDecision(BotComponent bot,Enemy enemy,out ESquadDecision decision)
        { decision=ESquadDecision.None; return false; }
        public bool SquadIsSuppressEnemy(string id,out BotComponent mate)
        { mate=LeaderComponent; return mate?.GoalEnemy?.EnemyProfileId==id; }
    }
}
namespace SAIN.Components
{
    public class BotComponent(string id,Squad squad)
    {
        public BotComponent DiagnosticJournal => this;
        public void Detail(BotComponent bot,string id,string stage,object info,string target) { }
        public ECombatDecision CurrentCombatDecision;
        public BotComponent Transform=>this;
        public BotComponent PlayerComponent=>this;
        public BotComponent Equipment=>this;
        public BotComponent GearInfo=>this;
        public BotComponent Health=>this;
        public BotComponent PersonalitySettings=>this;
        public BotComponent Rush=>this;
        public bool HasEarPiece,CanRushEnemyReloadHeal=true,CanSprintPlayer=true;
        public bool HasEnemy=>GoalEnemy!=null;
        public float AmmoRatio=>1;
        public EFT.ETagStatus HealthStatus;
        public Enemy SafePass;
        public bool WithholdShot(Enemy enemy)=>enemy!=null && enemy==SafePass && !IsUnderFire;
        public string ProfileId=id; public Squad Squad=squad; public object BotsGroup=squad;
        public bool BotActive=true,IsDead,IsUnderFire,Reloading,Low;
        public object GrenadeDangerPoint,CurrentAction; public ESquadDecision CurrentSquadDecision;
        public ESelfActionType CurrentSelfDecision; public EPersonality Personality;
        public Enemy GoalEnemy=new(); public List<Enemy> KnownEnemies=new(); public Vector3 Position;
        public BotComponent EnemyController=>this; public BotComponent Decision=>this; public BotComponent SquadDecisions=>this;
        public BotComponent EnemyDecisions=>this; public BotComponent SelfActionDecisions=>this; public BotComponent Info=>this;
        public BotComponent BotOwner=>this; public BotComponent Memory=>this; public BotComponent Grenade=>this;
        public BotComponent WeaponManager=>this; public BotComponent Reload=>this; public BotComponent BotActivation=>this;
        public bool LowOnAmmo(float threshold)=>Low;
        public bool WantsFirstAid,IsSearching;
        public double Chance; public bool ChooseSquadRole(string id,float now,double chance,double caution){ Chance=chance; return chance>.1; }
        public double AssaultCaution(Enemy e)=>0;
    }
}
namespace SAIN.SAINComponent.Classes.Decision
{
    public class BotBase(BotComponent bot)
    {
        protected BotComponent Bot=>bot;
        protected BotComponent BotOwner=>bot;
    }
    static class TacticalRoleScope { public static bool OwnsNativeCorrections(BotComponent bot)=>true; public static bool Supports(BotComponent bot)=>true; }
    static class TacticalIntegration { public static bool Allows(BotComponent bot)=>true; }
    static class SquadAssaultEvidence { public static float Score(SAIN.SAINComponent.Classes.EnemyClasses.Enemy memory,float now,bool opening)=>1; }
    static class SAINPlugin { internal static Settings LoadedPreset=new(); }
    class Settings
    {
        public Settings GlobalSettings=>this; public Settings General=>this; public Settings TacticalDifficulty=>this;
        public Dictionary<EPersonality,double> AssaultChance = new(); public bool CoordinateSquadAssault=true;
        public float SquadAssaultWeakness=.5f,AssaultRetry=20;
    }
}
