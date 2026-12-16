using System;
using System.Collections.Generic;
using EFT;
using SAIN.BotController.Classes;
using SAIN.Components;
using SAIN.Layers.Combat.Solo;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

// Each squad owns its plan. A plan ends when its target changes, its observing member
// loses authority or fewer than two attackers remain able to carry it out.
internal sealed class ObservedSquadAssault
{
    private readonly struct Participant(BotComponent actor, object group, bool advances)
    {
        internal readonly BotComponent Actor = actor;
        internal readonly object Group = group;
        internal readonly bool Advances = advances;
    }

    private readonly Dictionary<string, Participant> _participants = new(StringComparer.Ordinal);
    private string _target;
    private string _observer;
    internal string Reason { get; private set; }
    private float _expires;
    private float _nextEvaluation;

    private bool CurrentMember(BotComponent bot, out Participant role)
    {
        role = default;
        return bot?.Squad.SquadInfo != null
            && bot.Squad.SquadInfo.Members.TryGetValue(bot.ProfileId, out var current)
            && ReferenceEquals(current, bot)
            && _participants.TryGetValue(bot.ProfileId, out role)
            && ReferenceEquals(role.Actor, bot)
            && ReferenceEquals(role.Group, bot.BotOwner.BotsGroup)
            && Available(bot, _target);
    }

    internal bool HasRole(BotComponent bot, Enemy enemy)
    {
        return Time.time <= _expires
            && _target != null
            && enemy?.EnemyProfileId == _target
            && CurrentMember(bot, out _)
            && Viable(bot.Squad.SquadInfo);
    }

    internal bool TryDecision(BotComponent bot, Enemy enemy, out ESquadDecision decision)
    {
        decision = ESquadDecision.None;
        if (
            enemy == null
            || !SAINPlugin.LoadedPreset.GlobalSettings.General.CoordinateSquadAssault
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return false;
        }
        var squad = bot.Squad.SquadInfo;
        float now = Time.time;
        if (_participants.Count > 0 && (now > _expires || !Viable(squad)))
        {
            _participants.Clear();
        }
        if (_participants.Count == 0 && now >= _nextEvaluation)
        {
            _nextEvaluation = now + .5f;
            if (FormPlan(squad, bot, enemy, now))
            {
                _nextEvaluation = now + SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalDifficulty.AssaultRetry;
            }
        }
        if (enemy.EnemyProfileId != _target || !CurrentMember(bot, out var role))
        {
            return false;
        }
        decision = role.Advances ? ESquadDecision.PushSuppressedEnemy : ESquadDecision.HoldPositions;
        return true;
    }

    private bool FormPlan(Squad squad, BotComponent actor, Enemy enemy, float now)
    {
        string id = enemy.EnemyProfileId;
        int eligible = 0;
        BotComponent witness = null;
        float score = 0;
        foreach (var m in squad.Members.Values)
        {
            if (!Available(m, id) || (m.Position - actor.Position).sqrMagnitude > 35f * 35f)
            {
                continue;
            }
            eligible++;
            var memory = m.GoalEnemy.Events;
            if (memory.PersonalOpportunity.IsInterrupted(now))
            {
                continue;
            }
            float value = SquadAssaultEvidence.Score(memory.GetObservedOpponent(), now, memory.PersonalOpportunity.IsOpen(now));
            if (value > score)
            {
                score = value;
                witness = m;
            }
        }
        if (eligible < 2 || score <= 0 || witness == null)
        {
            return false;
        }
        if (eligible >= 3)
        {
            score += .15f;
        }
        bool alone = true;
        foreach (var known in witness.EnemyController.KnownEnemies)
        {
            if (known != null && known.EnemyProfileId != id && known.TimeSinceLastKnownUpdated <= 12f)
            {
                alone = false;
                break;
            }
        }
        if (score + (alone ? .1f : 0f) < SAINPlugin.LoadedPreset.GlobalSettings.General.SquadAssaultWeakness)
        {
            return false;
        }
        int attackers = 0;
        foreach (var m in squad.Members.Values)
        {
            if (!Available(m, id) || (m.Position - actor.Position).sqrMagnitude > 35f * 35f)
            {
                continue;
            }
            var decisions = m.Decision.SquadDecisions;
            double chance = Willingness(m.Info.Personality);
            bool advances = decisions.ChooseSquadRole(id, now, chance, m.Decision.EnemyDecisions.AssaultCaution(m.GoalEnemy));
            _participants[m.ProfileId] = new(m, m.BotOwner.BotsGroup, advances);
            if (advances)
            {
                attackers++;
            }
        }
        if (attackers < 2)
        {
            _participants.Clear();
            return false;
        }
        _target = id;
        _observer = witness.ProfileId;
        var clues = witness.GoalEnemy.Events.GetObservedOpponent();
        var injury = clues.Injury;
        Reason =
            injury.Value == "possibly-injured" && injury.Confidence > 0 && now - injury.ObservedAt is >= 0 and <= 12 ? "hurt"
            : witness.GoalEnemy.Events.PersonalOpportunity.IsOpen(now) ? "opportunity"
            : alone ? "alone"
            : "vulnerable";
        actor.DiagnosticJournal?.Detail(
            actor,
            "S06",
            "formed",
            new
            {
                eligible,
                attackers,
                score,
                reason = Reason,
            },
            id
        );
        _expires = now + 10f;
        return true;
    }

    private bool Viable(Squad squad)
    {
        if (
            !squad.Members.TryGetValue(_observer, out var witness)
            || !CurrentMember(witness, out _)
            || witness.GoalEnemy.Events.PersonalOpportunity.IsInterrupted(Time.time)
        )
        {
            return false;
        }
        int count = 0;
        foreach (var p in _participants)
        {
            if (p.Value.Advances && squad.Members.TryGetValue(p.Key, out var m) && CurrentMember(m, out _) && ++count >= 2)
            {
                return true;
            }
        }
        return false;
    }

    private static bool Available(BotComponent bot, string id)
    {
        return bot != null
            && bot.BotActive
            && !bot.IsDead
            && TacticalRoleScope.Supports(bot)
            && TacticalIntegration.Allows(bot)
            && bot.GoalEnemy?.EnemyProfileId == id
            && bot.GoalEnemy.TimeSinceLastKnownUpdated <= 12f
            && bot.GoalEnemy.Path.PathToEnemyStatus == UnityEngine.AI.NavMeshPathStatus.PathComplete
            && bot.GoalEnemy.Path.PathLength is > 0f and <= 40f
            && !bot.BotOwner.Memory.IsUnderFire
            && bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && !bot.Decision.SelfActionDecisions.WantsFirstAid
            && !bot.Decision.SelfActionDecisions.LowOnAmmo(.4f)
            && bot.Grenade.GrenadeDangerPoint == null
            && !bot.BotOwner.WeaponManager.Reload.Reloading;
    }

    private static double Willingness(EPersonality p)
    {
        return SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalDifficulty.AssaultChance.TryGetValue(p, out var percent)
            ? percent / 100d
            : .5;
    }

    internal string Display(BotComponent bot)
    {
        if (
            Time.time > _expires
            || bot.GoalEnemy?.EnemyProfileId != _target
            || !CurrentMember(bot, out var role)
            || !Viable(bot.Squad.SquadInfo)
        )
        {
            return null;
        }
        bool advances = role.Advances;
        if (
            advances
            && bot.Decision.CurrentSquadDecision == ESquadDecision.PushSuppressedEnemy
            && bot.BotActivation.CurrentAction is RushEnemyAction
        )
        {
            return "SAIN:Action:Squad assault:Advancing";
        }
        if (
            !advances
            && bot.Decision.CurrentSquadDecision == ESquadDecision.HoldPositions
            && bot.BotActivation.CurrentAction is FreezeAction
        )
        {
            foreach (var p in _participants)
            {
                if (
                    p.Value.Advances
                    && bot.Squad.Members.TryGetValue(p.Key, out var other)
                    && CurrentMember(other, out _)
                    && other.BotActivation.CurrentAction is RushEnemyAction
                )
                {
                    return "SAIN:Action:Squad rearguard:Holding position";
                }
            }
        }
        return null;
    }
}
