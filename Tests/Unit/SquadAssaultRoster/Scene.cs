using SAIN.BotController.Classes;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
namespace EFT { }
namespace UnityEngine
{
    internal static class Time { public static float time; }
    internal record struct Vector3(float X) { public float sqrMagnitude => X*X; public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.X-b.X); }
}
namespace UnityEngine.AI { internal enum NavMeshPathStatus { PathComplete,PathPartial } }
namespace SAIN.Preset.Shared.Enums { internal enum ESquadDecision { None,PushSuppressedEnemy,HoldPositions } internal enum ESelfActionType { None,FirstAid } }
namespace SAIN.Preset.Shared.Models.Preset.Personalities { internal enum EPersonality { Normal,Custom,None } }
namespace SAIN.Layers.Combat.Solo { internal class RushEnemyAction {} internal class FreezeAction {} }
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    internal class Enemy
    {
        public string EnemyProfileId="target"; public float TimeSinceLastKnownUpdated,PathLength=20;
        public Enemy Path=>this; public UnityEngine.AI.NavMeshPathStatus PathToEnemyStatus;
        public Enemy Events=>this; public Enemy PersonalOpportunity=>this;
        public bool IsInterrupted(float now)=>false; public bool IsOpen(float now)=>true; public int GetObservedOpponent()=>1;
    }
}
namespace SAIN.BotController.Classes
{
    internal class Squad { public Squad SquadInfo=>this; public Dictionary<string,BotComponent> Members=new(); }
}
namespace SAIN.Components
{
    internal class BotComponent(string id,Squad squad)
    {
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
        public double Chance; public bool ChooseSquadRole(string id,float now,double chance,double caution){ Chance=chance; return chance>.1; }
        public double AssaultCaution(Enemy e)=>0;
    }
}
namespace SAIN.SAINComponent.Classes.Decision
{
    static class TacticalRoleScope { public static bool Supports(BotComponent bot)=>true; }
    static class TacticalIntegration { public static bool Allows(BotComponent bot)=>true; }
    static class SquadAssaultEvidence { public static float Score(int memory,float now,bool opening)=>1; }
    static class SAINPlugin { internal static Settings LoadedPreset=new(); }
    class Settings
    {
        public Settings GlobalSettings=>this; public Settings General=>this; public Settings TacticalDifficulty=>this;
        public Dictionary<EPersonality,double> AssaultChance = new(); public bool CoordinateSquadAssault=true;
        public float SquadAssaultWeakness=.5f,AssaultRetry=20;
    }
}
