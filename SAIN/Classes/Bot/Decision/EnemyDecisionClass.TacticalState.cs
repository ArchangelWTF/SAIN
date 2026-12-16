using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private Enemy _nativeFallbackEnemy;
    private Enemy _refusedRouteEnemy;
    private float _nativeFallbackAt = -100f;
    private float _refusedRouteStamp;
    private float _refusedRouteAt = -100f;

    internal bool RecentRouteRefusal(float now)
    {
        return now >= _refusedRouteAt && now - _refusedRouteAt <= 2f;
    }

    private Enemy _tacticalEnemy;
    private ECombatDecision _tacticalChoice;

    internal bool TacticalDecisionOwnsMovement
    {
        get
        {
            return _tacticalEnemy != null
                && ReferenceEquals(_tacticalEnemy, Bot.GoalEnemy)
                && Bot.Decision.CurrentCombatDecision == _tacticalChoice;
        }
    }

    private void MarkNativeFallback(Enemy enemy)
    {
        _nativeFallbackEnemy = enemy;
        _nativeFallbackAt = Time.time;
        _tacticalEnemy = null;
    }

    internal bool IsNativeFallbackFor(Enemy enemy, float now)
    {
        return ReferenceEquals(_nativeFallbackEnemy, enemy) && now >= _nativeFallbackAt && now - _nativeFallbackAt <= 2f;
    }

    internal bool AllSearchRoutesRefused(Enemy enemy, float stamp)
    {
        return ReferenceEquals(_refusedRouteEnemy, enemy) && _refusedRouteStamp == stamp;
    }

    public void ResetTacticalState()
    {
        _nativeFallbackEnemy = _refusedRouteEnemy = _tacticalEnemy = null;
        _rankedHidden = _rankedVisible = _lastAccepted = _coverIntentEnemy = null;
        _hiddenRanking.Clear();
        _choiceVariation?.EndContact();
        _visibleRanking.Clear();
        _holdSince = _bannedHoldStamp = -1f;
        ClearTacticalObservation();
        _escorts.Clear();
        _hiddenMovement.Reset();
        _hiddenFallback = false;
        _holdThreatBan = _noCoverBan = 0f;
        _noCoverSince = -1f;
        _sight.Clear();
        _tacticalChoice = ECombatDecision.None;
        Bot.Search?.Decider?.ResetTacticalSearch();
    }
}
