using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using SAIN.Preset.Shared.Enums;

namespace UnityEngine { public readonly record struct Vector3(float x,float y,float z); static class Time { public static float realtimeSinceStartup; } }
namespace Satellite.Client
{
    static class World
    {
        internal static bool BrainsOff;
        internal static void Spot(StringBuilder b,string key,UnityEngine.Vector3 at) =>
            b.Append(",\"").Append(key).Append("\":").Append(JsonSerializer.Serialize(new[]{at.x,at.z,at.y}));
        internal static void Text(StringBuilder b,string s) => b.Append(JsonSerializer.Serialize(s));
    }
    static class SainSquads { public static void Clear() {} }
    static class ContactSharing { public static void Forget() {} }
    static class Recorded { public static void ForgetSights() {} }
}
namespace SAIN { static class Logger { public static void LogWarning(string message) => Console.Error.WriteLine(message); } }
namespace SAIN.SAINComponent.Classes
{
    static class TacticalRoleScope { public static bool Supports(Components.BotComponent b) => true; }
    static class TacticalIntegration { public static bool Allows(Components.BotComponent b) => true; }
}
namespace EFT { class Player { internal class FirearmController {} } }
namespace EFT.HealthSystem { interface IHeavyBleeding {} interface ILightBleeding {} interface IFracture {} }
enum EBodyPart { Arm, Leg }
namespace SAIN.Preset.Shared.Enums { enum ECombatDecision { Freeze, SeekCover, AvoidGrenade } enum ESquadDecision { None, HoldPositions } }
namespace SAIN.Components
{
    public partial class BotComponent
    {
        internal Journal DiagnosticJournal;
        internal Node GoalEnemy;
        internal void Start() => SyncReplay(true);
        internal void Tick() => replay.Sample();
        internal void End() => StopReplay();
        internal void Receipt(string f,string s) => replay.Maneuver(f,s);
        internal string ProfileId = "bot-A";
        internal bool IsDead => false;
        internal Node BotOwner = new(), Player = new(), Search = new(), Grenade = new(), Flashed = new(),
            DoorTactic = new(), SquadCombat = new(), Cover = new(), Decision = new(), Squad = new(), Medical = new(), AimDownSightsController = new();
    }
    internal class Journal { internal int Writes; internal void Detail(BotComponent bot, string feature, string stage, object data, string target) => Writes++; }
    internal class Node
    {
        public event Action<string,string,string,string> ActionObserved;
        public event Action<string,string,float,float> TacticalSearchObserved;
        internal void Door(string receipt,string plan="Peek",string step="Hold") => ActionObserved?.Invoke("bot-A",receipt,plan,step);
        internal void SearchEvent(string phase) => TacticalSearchObserved?.Invoke("opponent",phase,.7f,1f);
        internal Node Profile => this;
        internal string EnemyProfileId;
        internal string Nickname = "Replay bot";
        internal bool Using => FirstAid.Using || SurgicalKit.Using || Stimulators.Using;
        internal object HandsController = new EFT.Player.FirearmController();
        internal bool IsWeaponReady = true;
        internal Node WeaponManager => this;
        internal Node Selector => this;
        internal Node Decider => this;
        internal Node GrenadeReactionClass => this;
        internal Node EnemyDecisions => this;
        internal Node MovementContext => this;
        internal Node HealthController => this;
        internal Node Medecine => this;
        internal Node SquadInfo => this;
        internal Node ObservedAssault => this;
        internal readonly Med SurgicalKit = new(), FirstAid = new(), Stimulators = new();
        internal bool IsGrounded = true, SearchActive = true, IsFlashed, FacingContactWhileWalking, SightsLoweredWhileMoving, IsInPronePose, ExecutedAvoidance;
        internal ECombatDecision CurrentCombatDecision;
        internal ESquadDecision CurrentSquadDecision;
        internal string GasVariant, Movement, Action, AvoidanceReason, ReplayAvoidanceTarget;
        internal string TakeReplayAvoidanceReason() => AvoidanceReason;
        internal bool ReplayTargetInSight, Separating;
        internal bool SquadSeparating() => Separating;
        internal string MovingFromGrenade() => Movement;
        internal string DisplayAction() => Action;
        internal string Display(BotComponent b) => Action;
        internal float TimeSinceShot;
        internal bool Destroyed;
        internal readonly HashSet<Type> Effects = new();
        internal object FindActiveEffect<T>(EBodyPart p) => Effects.Contains(typeof(T)) ? this : null;
        internal bool IsBodyPartDestroyed(EBodyPart p) => Destroyed;
    }
    internal class Med { internal bool Using, _lastIsCanceled; internal EBodyPart? _bodyPartToHeal; }
}

namespace SAIN
{
    static class SAINPlugin { internal static Settings LoadedPreset=new(); }
    class Settings { public Settings GlobalSettings=>this;public Settings General=>this;public bool RecordEssentialTactics=true,RecordExtendedTactics; }
}
