using System;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public class SAINAILimit : BotComponentClassBase
{
    public event Action<AILimitSetting> OnAILimitChanged;

    public AILimitSetting CurrentAILimit { get; private set; }
    internal bool IsNearHuman { get; private set; }
    public float ClosestPlayerDistanceSqr { get; private set; }

    public SAINAILimit(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyBotActive;
    }

    public override void ManualUpdate()
    {
        CheckAILimit();
        base.ManualUpdate();
    }

    private void CheckAILimit()
    {
        var settings = GlobalSettings.General.AILimit;
        bool knowsHuman = Bot.EnemyController.ActiveHumanEnemy;
        var lastLimit = CurrentAILimit;
        if ((!knowsHuman || settings.LimitAIvsAIGlobal) && Time.time >= _checkDistanceTime)
        {
            _checkDistanceTime = Time.time + settings.AILimitUpdateFrequency * UnityEngine.Random.Range(0.9f, 1.1f);
            var tracker = GameWorldComponent.Instance?.PlayerTracker;
            float distanceSquared = float.MaxValue;
            bool foundHuman = tracker?.FindClosestHumanPlayer(out distanceSquared, Bot.Position, out _) != null;
            float distance = foundHuman ? Mathf.Sqrt(distanceSquared) : float.PositiveInfinity;
            var tier = CheckDistances(distance);

            // A known human can be a secondary contact while the bot is fighting another AI.
            bool leavingFight =
                IsNearHuman
                && tier != AILimitSetting.None
                && settings.LimitAIvsAIGlobal
                && Bot.EnemyController.GoalEnemy?.EnemyPlayer?.IsAI == true
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
            IsNearHuman = tier == AILimitSetting.None;
            if (leavingFight)
            {
                Bot.LeaveTacticalContact();
            }

            if (!knowsHuman && foundHuman)
            {
                CurrentAILimit = tier;
                ClosestPlayerDistanceSqr = distance;
            }
        }

        if (knowsHuman)
        {
            CurrentAILimit = AILimitSetting.None;
            ClosestPlayerDistanceSqr = -1f;
        }

        if (lastLimit != CurrentAILimit)
        {
            OnAILimitChanged?.Invoke(CurrentAILimit);
        }
    }

    private AILimitSetting CheckDistances(float closestPlayerDist)
    {
        var aiLimit = GlobalSettings.General.AILimit;
        if (closestPlayerDist < aiLimit.AILimitRanges[AILimitSetting.Far])
        {
            return AILimitSetting.None;
        }

        if (closestPlayerDist < aiLimit.AILimitRanges[AILimitSetting.VeryFar])
        {
            return AILimitSetting.Far;
        }

        if (closestPlayerDist < aiLimit.AILimitRanges[AILimitSetting.Narnia])
        {
            return AILimitSetting.VeryFar;
        }

        return AILimitSetting.Narnia;
    }

    private float _checkDistanceTime;
}
