using System;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.Classes.Bot.Search;

// COMET P02/P08 and R_F's zzap remix d8655293, FootstepDiscipline and SearchDecider.
internal sealed class TacticalSearchRules
{
    private object _quietTarget;
    private double _started;
    private double _lastApplied;
    private bool _quietRoll;

    public void Reset()
    {
        _quietTarget = null;
    }

    internal static float DefaultChance(EPersonality p)
    {
        return p switch
        {
            EPersonality.Rat or EPersonality.SnappingTurtle or EPersonality.Coward => .9f,
            EPersonality.Timmy => .8f,
            EPersonality.Normal => .7f,
            EPersonality.Chad => .5f,
            EPersonality.GigaChad => .3f,
            EPersonality.Wreckless => .15f,
            _ => .6f,
        };
    }

    internal bool TryQuiet(
        TacticalSearchSettings config,
        object target,
        double now,
        float pathLength,
        float sinceSeen,
        float sinceFire,
        float chance,
        bool enemyLooting,
        Func<float> roll,
        out float speed,
        out float pose
    )
    {
        speed = pose = 1f;
        if (
            !config.QuietApproach
            || target == null
            || sinceSeen < config.SinceSeen
            || sinceFire < config.SinceFire
            || !float.IsFinite(pathLength)
            || pathLength <= 0f
            || pathLength > config.WalkDistance
        )
        {
            return false;
        }

        if (!ReferenceEquals(target, _quietTarget) || now < _lastApplied || now - _lastApplied > 30d)
        {
            _quietTarget = target;
            _started = now;
            _quietRoll = roll() < (enemyLooting ? 1f : chance);
        }

        _lastApplied = now;
        if (!_quietRoll || now - _started > config.QuietBudget)
        {
            return false;
        }

        bool crouch = pathLength <= config.CrouchDistance;
        pose = crouch ? config.CrouchPose : 1f;
        speed = crouch ? config.CrouchSpeed : config.WalkSpeed;
        return true;
    }

    internal static bool HeardWentQuiet(
        bool personallyHeard,
        bool seen,
        bool visited,
        float seconds,
        bool searches,
        bool searchesAudio,
        float normalDelay,
        bool enabledForPersonality
    )
    {
        return personallyHeard
            && !seen
            && !visited
            && float.IsFinite(seconds)
            && seconds >= 15f
            && searches
            && enabledForPersonality
            && (!searchesAudio || normalDelay > 15f);
    }
}

// Short movement pauses and a new path to the same contact are one search.
internal sealed class SearchEpisode
{
    private string _target;
    private double _last;

    internal bool Enter(string id, double now)
    {
        bool started = _target != id || now < _last || now - _last >= 12;
        _target = id;
        _last = now;
        return started;
    }

    internal void Finish(string id)
    {
        if (id == _target)
        {
            _target = null;
        }
    }
}
