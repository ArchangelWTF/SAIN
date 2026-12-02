using System.Reflection;
using EFT;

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
    public enum EPhraseTrigger { OnDeath, OnBeingHurt, OnAgony, OnBreath, HandBroken, LegBroken, OnFirstContact }
    public enum ETagStatus { None }
    public enum EPhysicalCondition { OnPainkillers }
    public class HealthController { public bool IsAlive = true; }
    public class MovementContext
    {
        public bool OnPainkillers;
        public bool PhysicalConditionIs(EPhysicalCondition condition) => condition == EPhysicalCondition.OnPainkillers && OnPainkillers;
    }
    public class Speaker
    {
        public List<EPhraseTrigger> Played { get; } = [];
        public void Play(EPhraseTrigger phrase, ETagStatus health, bool aggressive, object data) => Played.Add(phrase);
    }
    public class Player
    {
        public string ProfileId = "test-pmc";
        public bool IsAI;
        public ETagStatus HealthStatus;
        public HealthController HealthController { get; } = new();
        public MovementContext MovementContext { get; } = new();
        public Speaker Speaker { get; } = new();
        public void ApplyHitDebuff() { }
        public void Say() { }
    }
    public class BotTalk
    {
        public Player _owner;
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
    public class VoiceSettings { public bool DisableBotTalkPatching; }
    public class GlobalSettings { public VoiceSettings Talk { get; } = new(); }
    public class Preset { public GlobalSettings GlobalSettings { get; } = new(); }
    public static class SAINPlugin { public static Preset LoadedPreset { get; } = new(); }
    public static class SAINEnableClass
    {
        public static BotComponent Bot { get; } = new();
        public static bool GetSAIN(string id, out BotComponent bot)
        {
            bot = Bot;
            return id == "test-pmc";
        }
    }
}
