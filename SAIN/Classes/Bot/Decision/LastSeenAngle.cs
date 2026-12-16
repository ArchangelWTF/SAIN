using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.Decision;

// Only a personally visible observation can update the stored point.
internal sealed class LastSeenAngle<TPoint>
{
    private object subject;
    private float lastVisible;
    private TPoint observedPoint;
    internal float Until { get; private set; }

    internal void Observe(object target, float now, TPoint position, ECombatDecision action)
    {
        if (!ReferenceEquals(subject, target))
        {
            Clear();
        }
        Until = -1f;
        if (action is ECombatDecision.StandAndShoot or ECombatDecision.RushEnemy or ECombatDecision.DogFight)
        {
            subject = target;
            lastVisible = now;
            observedPoint = position;
        }
    }

    internal bool TryKeep(
        object target,
        ECombatDecision action,
        float now,
        float seenAge,
        float distance,
        bool otherThreat,
        bool jiggling,
        float closeDistance,
        float maxDistance,
        float closeDuration,
        float mediumDuration
    )
    {
        bool close = distance <= closeDistance;
        float window =
            jiggling ? 1.2f
            : close ? closeDuration
            : mediumDuration;
        bool eligible =
            subject != null
            && ReferenceEquals(subject, target)
            && !otherThreat
            && seenAge >= 0f
            && seenAge <= window
            && now >= lastVisible
            && now - lastVisible <= window + .4f
            && (jiggling || distance <= maxDistance)
            && (
                action == ECombatDecision.StandAndShoot
                || (action == ECombatDecision.RushEnemy && (close || jiggling))
                || (jiggling && action == ECombatDecision.DogFight)
            );
        if (!eligible)
        {
            Clear();
            return false;
        }
        Until = now - seenAge + window;
        return true;
    }

    internal bool TryAim(object target, float now, out TPoint point)
    {
        point = observedPoint;
        return subject != null && ReferenceEquals(subject, target) && Until >= now;
    }

    internal void Clear()
    {
        subject = null;
        observedPoint = default;
        lastVisible = Until = -1f;
    }
}
