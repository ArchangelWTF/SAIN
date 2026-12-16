using SAIN.Layers.Combat.Solo.Cover;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private CoverPoint _shiftOrigin;
    private object _shiftAction;
    private object _shiftEnemy;
    private int _shiftFrame;

    private bool CanHandOffShift
    {
        get
        {
            return Bot.BotActive
                && !Bot.IsDead
                && !Bot.GameEnding
                && TacticalRoleScope.AllowsCustomRole(Bot)
                && TacticalIntegration.Allows(Bot);
        }
    }

    internal bool WaitForShiftCandidate()
    {
        if (
            Bot.CurrentAction is not SeekCoverAction
            || !CanHandOffShift
            || Bot.Decision.CurrentCombatDecision == ECombatDecision.ShiftCover
            || CoverInUse == null
        )
        {
            return false;
        }
        foreach (var point in CoverPoints)
        {
            if (point != null && point.CoverHeight > CoverInUse.CoverHeight && (point.Position - CoverInUse.Position).sqrMagnitude > 5f)
            {
                return false;
            }
        }
        return true;
    }

    internal void RememberShift(object seek)
    {
        ClearShift();
        if (CoverInUse == null || Bot.Decision.CurrentCombatDecision != ECombatDecision.ShiftCover || !CanHandOffShift)
        {
            return;
        }
        _shiftOrigin = CoverInUse;
        _shiftAction = seek;
        _shiftEnemy = Bot.GoalEnemy;
        _shiftFrame = Time.frameCount;
    }

    internal void BindShift(object action)
    {
        if (
            Time.frameCount - _shiftFrame is < 0 or > 1
            || !ReferenceEquals(Bot.CurrentAction, _shiftAction)
            || !ReferenceEquals(_shiftEnemy, Bot.GoalEnemy)
        )
        {
            ClearShift();
        }
        else if (_shiftOrigin != null)
        {
            _shiftAction = action;
        }
    }

    internal CoverPoint TakeShiftOrigin(object action)
    {
        var result = CoverInUse;
        if (
            result == null
            && _shiftOrigin != null
            && ReferenceEquals(action, _shiftAction)
            && ReferenceEquals(action, Bot.CurrentAction)
            && ReferenceEquals(_shiftEnemy, Bot.GoalEnemy)
            && Bot.Decision.CurrentCombatDecision == ECombatDecision.ShiftCover
            && CanHandOffShift
        )
        {
            result = _shiftOrigin;
            if (Logger.DebugEnabled)
            {
                Logger.LogDebug($"{Bot.ProfileId} ShiftCover used previous SeekCover origin {result.Position}");
            }
            Bot.DiagnosticJournal?.Detail(
                Bot,
                "cover-shift",
                "previous-seek-origin",
                new
                {
                    result.Position.x,
                    result.Position.y,
                    result.Position.z,
                }
            );
        }
        ClearShift();
        return result;
    }

    internal void ClearShift()
    {
        _shiftOrigin = null;
        _shiftEnemy = _shiftAction = null;
    }
}
