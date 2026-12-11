using System.Reflection;
using EFT;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace Comfort.Common
{
    public static class Singleton<T> where T : class { public static T Instance; }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) => type.GetMethod(name);
    }
}

namespace SPT.Reflection.Patching
{
    public abstract class ModulePatch { protected abstract MethodBase GetTargetMethod(); }
    public class PatchPrefixAttribute : Attribute;
}

namespace EFT
{
    public enum EPhraseTrigger { OnDeath, OnBeingHurt, OnAgony, OnBreath, HandBroken, LegBroken, OnFirstContact, OnFight, MumblePhrase, Roger, NeedAmmo, OnGrenade }
    public enum WildSpawnType { assault, pmcUSEC, pmcBEAR, bossTagilla, pmcBot, exUsec, followerBully, assaultGroup }
    public class SpawnSettings { public WildSpawnType Role; }
    public class ProfileInfo { public SpawnSettings Settings = new(); }
    public class Profile { public ProfileInfo Info = new(); public bool PlayerScavMarker; }
    public enum ETagStatus { None }
    public enum EPhysicalCondition { OnPainkillers }
    public class HealthController { public bool IsAlive = true; }
    public class MovementContext
    {
        public bool OnPainkillers;
        public bool PhysicalConditionIs(EPhysicalCondition condition) => condition == EPhysicalCondition.OnPainkillers && OnPainkillers;
    }
    public class Transform(Player owner)
    {
        public T GetComponentInParent<T>() where T : class => owner as T;
    }
    public class BifacialTransform { public Transform Original; }
    public class GameWorld
    {
        public Dictionary<int, Player> Players { get; } = new();
        public bool TryGetAlivePlayer(int id, out Player player) => Players.TryGetValue(id, out player);
    }
    public class BaseSpeaker
    {
        public int Id;
        public bool OnDemandOnly = true;
        public BifacialTransform TrackTransform = new();
        public void PlayDirect(EPhraseTrigger trigger, int index) { }
        public void PlayExternal(object bank, EPhraseTrigger trigger, ETagStatus tags, int? importance) { }
        public List<EPhraseTrigger> Played { get; } = [];
        public void Play(EPhraseTrigger phrase, ETagStatus health, bool aggressive, object data) => Played.Add(phrase);
    }
    public class Player
    {
        public string ProfileId = "managed";
        public bool IsAI;
        public Profile Profile = new();
        public ETagStatus HealthStatus;
        public HealthController HealthController { get; } = new();
        public MovementContext MovementContext { get; } = new();
        public BaseSpeaker Speaker { get; } = new();
        public bool IsYourPlayer;
        public Player() { Speaker.TrackTransform.Original = new Transform(this); }
        public void ApplyHitDebuff() { }
        public void Say() { }
    }
    public class BotOwner(Player player)
    {
        public Player GetPlayer => player;
        public string ProfileId => player.ProfileId;
        public HealthController HealthController => player.HealthController;
    }
    public class BotTalk
    {
        public BotOwner _owner;
        public void Say() { }
        public void ManualUpdate() { }
    }
}

namespace SAIN.Components
{
    public class Hearing
    {
        public List<(EPhraseTrigger Phrase, Player Player)> Calls { get; } = [];
        public void PlayerTalked(EPhraseTrigger phrase, ETagStatus mask, Player player) => Calls.Add((phrase, player));
    }
    public class BotManagerComponent
    {
        public static BotManagerComponent Instance;
        public Hearing BotHearing { get; } = new();
    }
    public class BotVoice
    {
        public bool PlayerInEarshot = true;
        public void GroupSay(EPhraseTrigger phrase, object mask, bool aggressive, float chance) { }
    }
    public class BotComponent { public BotVoice Talk { get; } = new(); }
}

namespace SAIN
{
    using Components;
    public class GlobalSettings { public TalkSettings Talk { get; } = new(); }
    public class TestPreset { public GlobalSettings GlobalSettings { get; } = new(); }
    public static class SAINPlugin { public static TestPreset LoadedPreset { get; } = new(); }
    public static class SAINEnableClass
    {
        public static bool IsPlayerScav(Profile profile) => profile.PlayerScavMarker;
        public static BotComponent Bot { get; } = new();
        public static bool GetSAIN(string id, out BotComponent bot)
        {
            bot = Bot;
            return id == "managed";
        }
    }
}
