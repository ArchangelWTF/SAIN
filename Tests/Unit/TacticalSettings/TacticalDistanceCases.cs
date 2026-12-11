using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;

internal static class TacticalDistanceCases
{
    internal static void Verify(Action<bool, string> check, BotComponent bot, Player human, Player ai)
    {
        var limits = SAINPlugin.LoadedPreset.GlobalSettings.General.AILimit;
        limits.LimitAIvsAIGlobal = true;
        var tracker = GameWorldComponent.Instance.PlayerTracker;
        bot.EnemyController.GoalEnemy = new Contact { EnemyPlayer = ai };
        void Sample(params float[] players)
        {
            tracker.HumanPositions = players;
            UnityEngine.Time.time += 6f;
            bot.AILimit.ManualUpdate();
        }
        check(!TacticalRoleScope.Supports(bot), "unknown distance does not grant AI combat tactics");
        Sample(650f, 149.99f);
        check(TacticalRoleScope.Supports(bot) && bot.AILimit.CurrentAILimit == AILimitSetting.None, "nearest of two humans within Far");
        int searches = tracker.Searches;
        for (int i = 0; i < 10; ++i)
        {
            bot.AILimit.ManualUpdate();
            TacticalRoleScope.Supports(bot, ai);
        }
        check(tracker.Searches == searches, "opponent checks and intervening ticks reuse the distance sample");
        Sample(150f);
        check(!TacticalRoleScope.Supports(bot) && bot.AILimit.CurrentAILimit == AILimitSetting.Far && bot.Leaves == 1,
            "exact default Far boundary releases current AI fight once");
        Sample(300f);
        check(!TacticalRoleScope.AllowsCustomRole(bot, ai) && bot.AILimit.CurrentAILimit == AILimitSetting.VeryFar && bot.Leaves == 1,
            "staying distant does not release twice");
        bot.EnemyController.ActiveHumanEnemy = true;
        Sample(450f);
        check(bot.AILimit.CurrentAILimit == AILimitSetting.None && !TacticalRoleScope.Supports(bot)
            && TacticalRoleScope.Supports(bot, human), "secondary known human does not unlock a distant AI opponent");
        bot.EnemyController.GoalEnemy.EnemyPlayer = human;
        check(TacticalRoleScope.Supports(bot) && !TacticalRoleScope.Supports(bot, ai), "human goal and AI secondary contact evaluated separately");
        limits.AILimitRanges[AILimitSetting.Far] = 200f;
        Sample(199.9f);
        check(TacticalRoleScope.Supports(bot, ai), "custom Far range re-enables AI contacts on approaching a player");
        PresetStrict(true);
        check(!TacticalRoleScope.Supports(bot, ai) && TacticalRoleScope.Supports(bot, human), "strict scope wins inside custom range");
        PresetStrict(false);
        Sample(200f);
        check(!TacticalRoleScope.Supports(bot, ai) && TacticalRoleScope.Supports(bot) && bot.Leaves == 1,
            "crossing the custom boundary during a human fight retains ownership");
        Sample();
        check(!TacticalRoleScope.Supports(bot, ai), "no tracked human leaves AI fights outside the range");
        limits.LimitAIvsAIGlobal = false;
        check(TacticalRoleScope.Supports(bot, ai), "turning global limit off restores all distances");
        bot.EnemyController.GoalEnemy = null;
        limits.AILimitRanges[AILimitSetting.Far] = 150f;
    }

    private static void PresetStrict(bool enabled) => SAIN.Preset.Server.ServerConfigClient.HumanOpponentsOnly = enabled;
}

namespace SAIN.Components
{
    public sealed class GameWorldComponent
    {
        public static GameWorldComponent Instance { get; } = new();
        public Tracker PlayerTracker { get; } = new();
    }
    public sealed class Tracker
    {
        public int Searches;
        public float[] HumanPositions = [];
        public object FindClosestHumanPlayer(out float squared, float origin, out object player)
        {
            Searches++;
            squared = HumanPositions.Select(x => (x - origin) * (x - origin)).DefaultIfEmpty(float.MaxValue).Min();
            return player = HumanPositions.Length == 0 ? null : this;
        }
    }
}

namespace SAIN.SAINComponent
{
    public enum ESAINTickState { OnlyBotActive }
    public abstract class BotComponentClassBase(BotComponent bot)
    {
        protected BotComponent Bot => bot;
        protected static Globals GlobalSettings => SAINPlugin.LoadedPreset.GlobalSettings;
        protected ESAINTickState TickRequirement { get; set; }
        public virtual void ManualUpdate() { }
    }
}

namespace UnityEngine
{
    public static class Mathf { public static float Sqrt(float n) => MathF.Sqrt(n); }
    public static class Time { public static float time; }
    public static class Random { public static float Range(float lower, float upper) => 1f; }
}
