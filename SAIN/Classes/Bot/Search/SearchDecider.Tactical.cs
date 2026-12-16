using System;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Personalities.BasePersonality.Categories;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Classes.Bot.Search;

public partial class SearchDecider
{
    private readonly TacticalSearchRules _tacticalSearch = new();
    private static readonly Func<float> _drawChance = () => UnityEngine.Random.value;

    private readonly SearchEpisode _silence = new();
    private readonly SearchEpisode _approach = new();
    public event Action<string, string, float, float> TacticalSearchObserved;

    internal void ReportTacticalSearch(Enemy enemy, string phase, float speed, float pose)
    {
        if (enemy == null)
        {
            return;
        }

        var id = enemy.EnemyProfileId;
        if (phase == "silent-search" && !_silence.Enter(id, Time.timeAsDouble))
        {
            return;
        }

        if (phase == "quiet-search" && !_approach.Enter(id, Time.timeAsDouble))
        {
            return;
        }

        if (phase == "search-check-position-empty")
        {
            _silence.Finish(id);
            _approach.Finish(id);
        }

        TacticalSearchObserved?.Invoke(id, phase, speed, pose);
    }

    internal void ResetTacticalSearch()
    {
        _tacticalSearch.Reset();
    }

    public bool QuietHeardSearch(Enemy enemy)
    {
        if (
            enemy?.KnownPlaces.LastKnownPlace is not { } known
            || !ReferenceEquals(Bot.GoalEnemy, enemy)
            || !GlobalSettings.General.TacticalSearch.InvestigateSilentContact
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return false;
        }

        var settings = Bot.Info.PersonalitySettings.Search;
        return TacticalSearchRules.HeardWentQuiet(
            enemy.Heard && enemy.KnownPlaces.LastHeardPlace != null,
            enemy.Seen || enemy.IsVisible,
            known.HasArrivedPersonal || known.HasArrivedSquad,
            Time.time - known._timeLastUpdated,
            settings.WillSearchForEnemy,
            settings.WillSearchFromAudio,
            Bot.Info.TimeBeforeSearch,
            settings.QuietSearchPersonality switch
            {
                QuietSearchChoice.Enabled => true,
                QuietSearchChoice.Disabled => false,
                _ => Bot.Info.Personality != EPersonality.Coward,
            }
        );
    }

    internal bool TryQuietApproach(Enemy enemy, out float speed, out float pose)
    {
        speed = pose = 1f;
        if (
            enemy == null
            || enemy.IsVisible
            || Bot.DoorOpener.HasTacticalEntry
            || Bot.DoorTactic?.Active == true
            || !Bot.SAINLayersActive
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
            || Bot.Decision.CurrentSquadDecision == ESquadDecision.Help
            || (enemy.IsSniper && Bot.Info.PersonalitySettings.General.ENEMYSNIPER_ALWAYS_SPRINT_SEARCH)
        )
        {
            return false;
        }

        var settings = Bot.Info.PersonalitySettings.Search;
        var chance =
            settings.QuietApproachChance < 0f ? TacticalSearchRules.DefaultChance(Bot.Info.Personality) : settings.QuietApproachChance;
        return _tacticalSearch.TryQuiet(
            GlobalSettings.General.TacticalSearch,
            enemy,
            Time.time,
            enemy.Path.PathLength,
            enemy.Seen ? enemy.TimeSinceSeen : float.MaxValue,
            Time.time - BotOwner.Memory.UnderFireTime,
            chance,
            enemy.Status.VulnerableAction == EEnemyAction.Looting,
            _drawChance,
            out speed,
            out pose
        );
    }
}
