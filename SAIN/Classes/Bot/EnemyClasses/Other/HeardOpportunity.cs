using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

// Each Enemy belongs to one observer and one opponent. Disposing either ends the episode.
internal sealed class HeardOpportunity
{
    private SAINSoundType cue;
    private float heardAt = -1;
    private float lastSound = -1;
    private float window;
    private bool interrupted;

    internal bool HasEpisode
    {
        get { return heardAt >= 0; }
    }

    internal bool IsOpen(float now)
    {
        return heardAt >= 0 && !interrupted && now >= lastSound && now < heardAt + window;
    }

    internal bool IsInterrupted(float now)
    {
        return interrupted && now >= lastSound && now < heardAt + window;
    }

    internal void Hear(SAINSoundType sound, float now, TacticalOpportunitySettings settings)
    {
        if (!settings.Enabled || !float.IsFinite(now) || now < 0 || now < lastSound)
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
            if (heardAt >= 0)
            {
                interrupted = true;
                lastSound = now;
            }
            return;
        }
        float duration = settings.Window(sound);
        if (duration <= 0)
        {
            return;
        }
        bool repeated = heardAt >= 0 && !interrupted && sound == cue && now - lastSound < settings.RearmSilence;
        lastSound = now;
        if (repeated)
        {
            return;
        }
        heardAt = now;
        cue = sound;
        window = duration;
        interrupted = false;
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
            || interrupted
            || heardAt < 0
            || !float.IsFinite(now)
            || now < lastSound
            || now - heardAt >= window
            || !float.IsFinite(pathLength)
            || pathLength < 0
        )
        {
            return false;
        }
        if (pathLength < (cue == SAINSoundType.Surgery ? 20 : 10))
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
        return !underFire && !otherVisible && pathLength <= settings.MaxPath && pathLength / 5 <= window * nerve - (now - heardAt);
    }
}
