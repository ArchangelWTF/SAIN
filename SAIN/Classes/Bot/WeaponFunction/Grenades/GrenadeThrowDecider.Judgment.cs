using EFT;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private Enemy _judgedContact;
    private Vector3 _knownAnchor;
    private Vector3 _indoorAnchor;
    private float _anchoredSince;
    private float _nextRoll;
    private float _previousRoll;
    private float _seenIndoorsAt = float.NegativeInfinity;

    private void ObserveGrenadeContact(Enemy enemy)
    {
        var known = enemy.KnownPlaces;
        var place = known.LastKnownPlace;
        if (place == null || !(ReferenceEquals(place, known.LastSeenPlace) || ReferenceEquals(place, known.LastHeardPlace)))
        {
            return;
        }
        float now = Time.time;
        bool newTarget = !ReferenceEquals(_judgedContact, enemy);
        if (newTarget || (place.Position - _knownAnchor).sqrMagnitude > 2.25f)
        {
            _anchoredSince = now;
            _knownAnchor = place.Position;
        }
        if (newTarget)
        {
            _judgedContact = enemy;
            _seenIndoorsAt = float.NegativeInfinity;
            _nextRoll = 0;
        }
        if (enemy.IsVisible && enemy.EnemyPlayer != null)
        {
            _seenIndoorsAt = enemy.EnemyPlayer.Environment == EnvironmentType.Indoor ? now : float.NegativeInfinity;
            _indoorAnchor = place.Position;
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
        if (now >= _nextRoll)
        {
            _previousRoll = Random.value * 100f;
            _nextRoll = now + Random.Range(difficulty.ThrowRetryMin, difficulty.ThrowRetryMax);
        }
        float chance = GlobalSettings.General.GrenadeJudgmentChance;
        if (now - _anchoredSince > 6f)
        {
            chance += difficulty.CampBonus;
        }
        if (now - _seenIndoorsAt <= 20 && (_indoorAnchor - place.Position).sqrMagnitude <= 2.25f)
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
                    roll = _previousRoll,
                    nextRoll = _nextRoll,
                    contactAge = enemy.TimeSinceLastKnownUpdated,
                    accepted = _previousRoll < threshold,
                },
                enemy.EnemyProfileId
            );
        }
        if (_previousRoll < threshold)
        {
            return true;
        }
        _nextPossibleAttempt = Mathf.Max(_nextPossibleAttempt, _nextRoll);
        return false;
    }
}
