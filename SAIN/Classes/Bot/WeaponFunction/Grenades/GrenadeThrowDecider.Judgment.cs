using EFT;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private Enemy judgedContact;
    private Vector3 knownAnchor;
    private Vector3 indoorAnchor;
    private float anchoredSince;
    private float nextRoll;
    private float previousRoll;
    private float seenIndoorsAt = float.NegativeInfinity;

    private void ObserveGrenadeContact(Enemy enemy)
    {
        var known = enemy.KnownPlaces;
        var place = known.LastKnownPlace;
        if (place == null || !(ReferenceEquals(place, known.LastSeenPlace) || ReferenceEquals(place, known.LastHeardPlace)))
        {
            return;
        }
        float now = Time.time;
        bool newTarget = !ReferenceEquals(judgedContact, enemy);
        if (newTarget || (place.Position - knownAnchor).sqrMagnitude > 2.25f)
        {
            anchoredSince = now;
            knownAnchor = place.Position;
        }
        if (newTarget)
        {
            judgedContact = enemy;
            seenIndoorsAt = float.NegativeInfinity;
            nextRoll = 0;
        }
        if (enemy.IsVisible && enemy.EnemyPlayer != null)
        {
            seenIndoorsAt = enemy.EnemyPlayer.Environment == EnvironmentType.Indoor ? now : float.NegativeInfinity;
            indoorAnchor = place.Position;
        }
    }

    private bool WorthThrowing()
    {
        var enemy = Bot.GoalEnemy;
        var known = enemy?.KnownPlaces;
        var place = known?.LastKnownPlace;
        float now = Time.time;
        if (
            place == null
            || !(ReferenceEquals(place, known.LastSeenPlace) || ReferenceEquals(place, known.LastHeardPlace))
            || enemy.TimeSinceLastKnownUpdated is < 0 or > 20
            || !float.IsFinite(enemy.TimeSinceLastKnownUpdated)
        )
        {
            return false;
        }
        ObserveGrenadeContact(enemy);
        var difficulty = GlobalSettings.General.TacticalDifficulty;
        if (now >= nextRoll)
        {
            previousRoll = Random.value * 100f;
            nextRoll = now + Random.Range(difficulty.ThrowRetryMin, difficulty.ThrowRetryMax);
        }
        float chance = GlobalSettings.General.GrenadeJudgmentChance;
        if (now - anchoredSince > 6f)
        {
            chance += difficulty.CampBonus;
        }
        if (now - seenIndoorsAt <= 20 && (indoorAnchor - place.Position).sqrMagnitude <= 2.25f)
        {
            chance += difficulty.RoomBonus;
        }
        if (enemy.Status.VulnerableAction != default)
        {
            chance += difficulty.VulnerableBonus;
        }
        if (enemy.TimeSinceLastKnownUpdated > 10)
        {
            chance -= 20;
        }
        float threshold = Mathf.Clamp(chance, 10f, 95f);
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "G01") == true)
        {
            journal.Detail(
                Bot,
                "G01",
                "evaluated",
                new
                {
                    chance = threshold,
                    roll = previousRoll,
                    nextRoll,
                    contactAge = enemy.TimeSinceLastKnownUpdated,
                    accepted = previousRoll < threshold,
                },
                enemy.EnemyProfileId
            );
        }
        if (previousRoll < threshold)
        {
            return true;
        }
        _nextPossibleAttempt = Mathf.Max(_nextPossibleAttempt, nextRoll);
        return false;
    }
}
