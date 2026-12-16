using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private Enemy nativeFallbackEnemy;
    private Enemy refusedRouteEnemy;
    private float nativeFallbackAt = -100f;
    private float refusedRouteStamp;
    private float refusedRouteAt = -100f;

    internal bool RecentRouteRefusal(float now)
    {
        return now >= refusedRouteAt && now - refusedRouteAt <= 2f;
    }

    private Enemy tacticalEnemy;
    private ECombatDecision tacticalChoice;

    internal bool TacticalDecisionOwnsMovement
    {
        get
        {
            return tacticalEnemy != null
                && ReferenceEquals(tacticalEnemy, Bot.GoalEnemy)
                && Bot.Decision.CurrentCombatDecision == tacticalChoice;
        }
    }

    private void MarkNativeFallback(Enemy enemy)
    {
        nativeFallbackEnemy = enemy;
        nativeFallbackAt = Time.time;
        tacticalEnemy = null;
    }

    internal bool IsNativeFallbackFor(Enemy enemy, float now)
    {
        return ReferenceEquals(nativeFallbackEnemy, enemy) && now >= nativeFallbackAt && now - nativeFallbackAt <= 2f;
    }

    internal bool AllSearchRoutesRefused(Enemy enemy, float stamp)
    {
        return ReferenceEquals(refusedRouteEnemy, enemy) && refusedRouteStamp == stamp;
    }

    public void ResetTacticalState()
    {
        nativeFallbackEnemy = refusedRouteEnemy = tacticalEnemy = null;
        rankedHidden = rankedVisible = lastAccepted = coverIntentEnemy = null;
        hiddenRanking.Clear();
        choiceVariation?.EndContact();
        visibleRanking.Clear();
        holdSince = bannedHoldStamp = -1f;
        ClearTacticalObservation();
        escorts.Clear();
        hiddenMovement.Reset();
        hiddenFallback = false;
        holdThreatBan = noCoverBan = 0f;
        noCoverSince = -1f;
        sight.Clear();
        tacticalChoice = ECombatDecision.None;
        Bot.Search?.Decider?.ResetTacticalSearch();
    }
}
