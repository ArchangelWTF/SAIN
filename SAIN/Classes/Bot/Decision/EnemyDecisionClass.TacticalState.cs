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

    private Enemy _proposedEnemy;
    private ECombatDecision _proposedAction;
    private string _proposedFeature;
    private int _proposalFrame = -1;
    private Enemy _ownerBeforeProposal;

    // The utility scores pick between plans and may wait their turn. Every other tactic follows something that is happening right now.
    internal bool ProposesManeuver
    {
        get { return _proposalFrame == Time.frameCount && _proposedEnemy != null && _proposedFeature is not ("A01" or "A02"); }
    }

    private void BeginProposal()
    {
        _proposedEnemy = null;
        _proposalFrame = Time.frameCount;
        _ownerBeforeProposal = _tacticalEnemy;
    }

    private void ProposeTactic(Enemy enemy, ECombatDecision action, string feature)
    {
        _proposedEnemy = enemy;
        _proposedAction = action;
        _proposedFeature = feature;
    }

    // The bot keeps its current decision, so the tactic behind that decision keeps the movement too
    internal void DropProposedTactic()
    {
        if (_proposalFrame != Time.frameCount)
        {
            return;
        }

        _proposedEnemy = null;
        _tacticalEnemy = _ownerBeforeProposal;
    }

    private void ApplyProposedTactic()
    {
        if (_proposalFrame != Time.frameCount || _proposedEnemy == null)
        {
            return;
        }

        RequestTactic(_proposedEnemy, _proposedAction, _proposedFeature);
        _proposedEnemy = null;
    }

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
        _nativeFallbackEnemy = _refusedRouteEnemy = _tacticalEnemy = _proposedEnemy = _ownerBeforeProposal = null;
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
