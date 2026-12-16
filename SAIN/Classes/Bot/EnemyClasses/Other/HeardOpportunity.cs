using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

// Each Enemy belongs to one observer and one opponent. Disposing either ends the episode.
internal sealed class HeardOpportunity
{
    private SAINSoundType _cue;
    private float _heardAt = -1;
    private float _lastSound = -1;
    private float _window;
    private bool _interrupted;

    internal bool HasEpisode
    {
        get { return _heardAt >= 0; }
    }

    internal bool IsOpen(float now)
    {
        return _heardAt >= 0 && !_interrupted && now >= _lastSound && now < _heardAt + _window;
    }

    internal bool IsInterrupted(float now)
    {
        return _interrupted && now >= _lastSound && now < _heardAt + _window;
    }

    internal void Hear(SAINSoundType sound, float now, TacticalOpportunitySettings settings)
    {
        if (!settings.Enabled || !float.IsFinite(now) || now < 0 || now < _lastSound)
        {
            return;
        }

        if (
            sound
            is SAINSoundType.Shot
                or SAINSoundType.SuppressedShot
                or SAINSoundType.Sprint
                or SAINSoundType.GrenadeDraw
                or SAINSoundType.GrenadePin
        )
        {
            if (_heardAt >= 0)
            {
                _interrupted = true;
                _lastSound = now;
            }

            return;
        }

        float duration = settings.Window(sound);
        if (duration <= 0)
        {
            return;
        }

        bool repeated = _heardAt >= 0 && !_interrupted && sound == _cue && now - _lastSound < settings.RearmSilence;
        _lastSound = now;
        if (repeated)
        {
            return;
        }

        _heardAt = now;
        _cue = sound;
        _window = duration;
        _interrupted = false;
    }

    internal bool Reachable(
        float now,
        float pathLength,
        EPersonality personality,
        bool underFire,
        bool otherVisible,
        TacticalOpportunitySettings settings
    )
    {
        if (
            !settings.Enabled
            || _interrupted
            || _heardAt < 0
            || !float.IsFinite(now)
            || now < _lastSound
            || now - _heardAt >= _window
            || !float.IsFinite(pathLength)
            || pathLength < 0
        )
        {
            return false;
        }

        if (pathLength < (_cue == SAINSoundType.Surgery ? 20 : 10))
        {
            return true;
        }

        float nerve = personality switch
        {
            EPersonality.Wreckless => 1.4f,
            EPersonality.GigaChad => 1.3f,
            EPersonality.Chad => 1.15f,
            EPersonality.Normal => 1f,
            _ => .85f,
        };
        return !underFire && !otherVisible && pathLength <= settings.MaxPath && pathLength / 5 <= _window * nerve - (now - _heardAt);
    }
}
