using System;
using EFT;
using EFT.InventoryLogic;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private readonly CombatRanking _hiddenRanking = new();
    private readonly CombatRanking _visibleRanking = new();
    private CombatChoiceVariation _choiceVariation;
    private readonly CombatEscortMemory _escorts = new();
    private readonly HiddenCombatMovement _hiddenMovement = new();
    private float _holdThreatBan;
    private float _noCoverSince = -1f;
    private float _noCoverLast = -10f;
    private float _noCoverBan;
    private bool _hiddenFallback;
    private bool _choseVisible;

    internal bool ReplayVisibleChoice
    {
        get { return _choseVisible; }
    }

    private Enemy _rankedHidden;
    private Enemy _rankedVisible;
    private Enemy _lastAccepted;
    private Enemy _coverIntentEnemy;
    private float _rescoreHidden;
    private float _rescoreVisible;
    private float _lastHitScored = -1f;
    private float _holdSince = -1f;
    private float _bannedHoldStamp = -1f;
    private float _lastAcceptedAt;
    private float _coverIntentUntil;
    private float _lastStockUpdate = -100f;
    private int _carriedGrenades;
    private ECombatDecision _acceptedHidden;

    // The observer receives execution refusals in the same order the native capabilities were checked.
    // Snapshot when subscriptions change. Sampling a ranked choice must not allocate a
    // fresh invocation list for each rejected option in the same decision.
    private Action<string, CombatTactic, double, string> _utilityReaders;
    private Delegate[] _utilitySnapshot;

    public event Action<string, CombatTactic, double, string> UtilityEvaluated
    {
        add
        {
            _utilityReaders += value;
            _utilitySnapshot = _utilityReaders?.GetInvocationList();
        }
        remove
        {
            _utilityReaders -= value;
            _utilitySnapshot = _utilityReaders?.GetInvocationList();
        }
    }

    private void NotifyUtility(string target, CombatTactic choice, double score, string result)
    {
        var readers = _utilitySnapshot;
        if (readers == null)
        {
            return;
        }
        foreach (Action<string, CombatTactic, double, string> read in readers)
        {
            try
            {
                read(target, choice, score, result);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SAIN utility observer: " + ex.Message);
            }
        }
    }

    private int _choiceDrawSequence;

    private void Vary(CombatRanking ranking, Enemy enemy, bool visible, float now)
    {
        if (ranking.Count < 2)
        {
            return;
        }
        var first = ranking[0];
        var second = ranking[1];
        var third = ranking.Count > 2 ? ranking[2] : default;
        (_choiceVariation ??= new()).Apply(
            ranking,
            Bot.ProfileId,
            enemy.EnemyProfileId,
            Bot.Info.Personality,
            GlobalSettings.General,
            visible,
            now
        );
        var journal = SAIN.Components.GameWorldComponent.Instance?.TacticalJournal;
        if (journal?.Recording != true)
        {
            return;
        }
        if (_choiceVariation.VarietyDraw is { } weighted)
        {
            RecordDraw("A04", weighted);
        }
        if (_choiceVariation.MistakeDraw is { } mistake)
        {
            RecordDraw("A05", mistake);
        }

        void RecordDraw(string feature, CombatChoiceVariation.Draw draw)
        {
            // The roll precedes retention and execution. Record each fresh roll exactly once.
            var pick =
                draw.Pick == 0 ? first
                : draw.Pick == 1 ? second
                : third;
            var options = new[]
            {
                new { decision = first.ToString(), probability = draw.First },
                new { decision = second.ToString(), probability = draw.Second },
                new { decision = third.ToString(), probability = draw.Third },
            };
            if (draw.Third == 0)
            {
                Array.Resize(ref options, 2);
            }
            journal.Record(
                Bot,
                "draw",
                "rolled",
                pick.ToString(),
                target: enemy.EnemyProfileId,
                feature: feature,
                data: new
                {
                    opportunity = ++_choiceDrawSequence,
                    visible,
                    roll = draw.Roll,
                    selected = pick.ToString(),
                    original = first.ToString(),
                    promoted = draw.Pick > 0 && ranking[0] == pick,
                    options,
                }
            );
        }
    }

    private bool TryCombatUtility(Enemy enemy, EnemyList known, bool nativeHandsBusy, out ECombatDecision result)
    {
        result = ECombatDecision.None;
        var settings = GlobalSettings.General;
        bool visible = enemy.IsVisible;
        bool resumeHidden =
            visible
            && !enemy.CanShoot
            && settings.UseHiddenContactTactics
            && ReferenceEquals(_rankedHidden, enemy)
            && _hiddenRanking.Count > 0
            && Time.time < _rescoreHidden + 1f
            && (
                !settings.UseVisibleContactTactics
                || !ReferenceEquals(_rankedVisible, enemy)
                || Time.time >= _rescoreVisible
                || Bot.Medical.TimeSinceShot < 1.5f
            )
            && !(Bot.Decision.CurrentCombatDecision == ECombatDecision.ShootDistantEnemy && shallShootDistantEnemy(enemy, out _));
        if (resumeHidden)
        {
            visible = false;
        }
        _choseVisible = visible;
        if (
            !(visible ? settings.UseVisibleContactTactics : settings.UseHiddenContactTactics)
            || enemy.IsZombie
            || enemy.KnownPlaces.LastKnownPlace is not { } place
            || (!visible && enemy.TimeSinceLastKnownUpdated > 60)
            || BotOwner.DoorOpener.Interacting
        )
        {
            return false;
        }
        if (Bot.DoorTactic.Active || !nativeHandsBusy && Bot.DoorTactic.ShallStartSupportRole(enemy, out _))
        {
            if (!Bot.DoorTactic.ShallUse(enemy, out _))
            {
                return false;
            }
            result = ECombatDecision.DoorTactic;
            return true;
        }
        if (nativeHandsBusy)
        {
            return false;
        }

        float now = Time.time;
        bool hit = Bot.Medical.TimeSinceShot < 1.5f;
        bool shotAt = UnderEffectiveFire(known, 1.5f);
        if (!visible && Bot.SAINLayersActive)
        {
            var p = Bot.Position;
            if (
                _hiddenMovement.Observe(
                    now,
                    new System.Numerics.Vector3(p.x, p.y, p.z),
                    Bot.Decision.CurrentCombatDecision,
                    _hiddenFallback,
                    Bot.Cover.CoverInUse != null,
                    enemy.KnownPlaces.BotDistanceFromLastKnown
                )
            )
            {
                place.HasArrivedPersonal = true;
            }
        }
        var ranking = visible ? _visibleRanking : _hiddenRanking;
        bool same = ReferenceEquals(visible ? _rankedVisible : _rankedHidden, enemy) && ranking.Count > 0;
        bool freshHit = visible && hit && _lastHitScored != Bot.Medical.TimeLastShot;
        bool cached = same && now < (visible ? _rescoreVisible : _rescoreHidden);
        if (
            visible
            && (
                (enemy.CanShoot && enemy.RealDistance > Bot.Info.WeaponInfo.EffectiveWeaponDistance * 1.25f)
                || (!enemy.CanShoot && (!cached || hit))
            )
        )
        {
            return false;
        }
        if (!resumeHidden && (!cached || freshHit || (!visible && BotOwner.Memory.IsUnderFire)))
        {
            double aggression = Bot.Info.PersonalitySettings.General.GetContactTacticAggression(Bot.Info.Personality);
            var c = CaptureCombatContact(enemy, known, aggression);
            if (visible)
            {
                CombatUtilityScores.Visible(ranking, c, aggression);
                ranking.ApplySettings(settings, true);
                AdjustOutcomes(ranking, enemy, c, shotAt || hit);
                Vary(ranking, enemy, true, now);
                _rankedVisible = enemy;
                _rescoreVisible = now + UnityEngine.Random.Range(2f, 3f);
                _lastHitScored = Bot.Medical.TimeLastShot;
            }
            else
            {
                float stamp = place._timeLastUpdated;
                if (!same || Mathf.Abs(_bannedHoldStamp - stamp) >= .5f)
                {
                    _bannedHoldStamp = -1f;
                }
                float held =
                    _holdSince >= 0f && (same || Bot.Decision.CurrentCombatDecision == ECombatDecision.Freeze) ? now - _holdSince : 0f;
                if (held >= 40f)
                {
                    _bannedHoldStamp = stamp;
                }
                var prior = same ? ranking[0] : default;
                CombatUtilityScores.Hidden(ranking, c, aggression, held, _bannedHoldStamp >= 0f);
                ranking.ApplySettings(settings, false);
                AdjustOutcomes(ranking, enemy, c, shotAt || hit);
                if (
                    c.Health > .35
                    && !Bot.Suppression.IsSuppressed
                    && !Bot.Decision.SelfActionDecisions.LowOnAmmo(.3f)
                    && c.Fear < settings.TacticalFear.PanicThreshold
                )
                {
                    ranking.ApplyHoldBonus(Bot.EnemyController.GetEncounterHoldBonus(enemy));
                }
                if (ranking.Count > 0)
                {
                    double maximum = ranking.Score(ranking[0]);
                    Vary(ranking, enemy, false, now);
                    if (same)
                    {
                        ranking.Retain(prior, shotAt ? 15 : 8, maximum);
                    }
                }
                bool holding = ranking.Count > 0 && ranking[0] == CombatTactic.Hold;
                if (!holding && Bot.Decision.CurrentCombatDecision != ECombatDecision.Freeze)
                {
                    _holdSince = -1f;
                }
                else if (held <= 0f)
                {
                    _holdSince = now;
                }
                _rankedHidden = enemy;
                _rescoreHidden = now + (holding ? UnityEngine.Random.Range(4f, 7f) : UnityEngine.Random.Range(2.5f, 4f));
            }
            var diagnostics = Bot.DiagnosticJournal;
            if (diagnostics != null)
            {
                var candidates = new object[ranking.Count];
                for (int rank = 0; rank < ranking.Count; rank++)
                {
                    candidates[rank] = new { choice = ranking[rank].ToString(), score = ranking.Score(ranking[rank]) };
                }
                diagnostics.Detail(
                    Bot,
                    visible ? "A02" : "A01",
                    "ranked",
                    new
                    {
                        candidates,
                        aggression,
                        visible,
                        personality = Bot.Info.Personality.ToString(),
                        c.Health,
                        c.Ammo,
                        c.Grenades,
                        c.Fear,
                        c.Weakness,
                        c.KnownDistance,
                        c.ContactAge,
                        c.PathLength,
                        c.IdealRange,
                        c.EnemyDistance,
                        c.Indoor,
                        c.InCover,
                        c.Busy,
                        c.RecentHit,
                        c.CoverReachable,
                        c.MedicalRetreatBonus,
                        c.Numbers,
                        c.Looking,
                        c.VisibleMates,
                        c.HoldsAngle,
                        c.BrokeOffToCover,
                        c.Caution,
                        c.CurrentExposure,
                        c.FreezeDistance,
                        c.CoverDistance,
                        c.Cqb,
                        c.Long,
                        c.OpenGround,
                        c.QuietSearchBonus,
                        c.GrenadeReady,
                        c.GrenadeOut,
                        c.Coming,
                    },
                    enemy.EnemyProfileId
                );
            }
        }

        bool holdSkipped = false;
        bool searchRefused = false;
        bool flankRefused = false;
        for (int i = 0; i < ranking.Count; i++)
        {
            var option = ranking[i];
            double score = ranking.Score(option);
            if (!visible && score <= 5)
            {
                break;
            }
            if (
                !visible
                && i > 0
                && (option is CombatTactic.Hold or CombatTactic.FallBack)
                && score < ranking.Score(ranking[0]) - 12
                && !(holdSkipped && option == CombatTactic.FallBack)
            )
            {
                continue;
            }
            bool available = TryExecuteTactic(option, enemy, known, visible, shotAt, out result, out var reason);
            var journal = SAIN.Components.GameWorldComponent.Instance?.TacticalJournal;
            if (journal?.Recording == true)
            {
                string name = option.ToString();
                journal.Record(Bot, "decision", "considered", name, (float)score, enemy.EnemyProfileId, visible ? "A02" : "A01");
                journal.Record(
                    Bot,
                    "decision",
                    available ? "eligible" : "rejected",
                    name,
                    (float)score,
                    enemy.EnemyProfileId,
                    visible ? "A02" : "A01",
                    data: reason
                );
            }
            NotifyUtility(enemy.EnemyProfileId, option, score, available ? "accepted" : reason);
            if (!available)
            {
                holdSkipped |= option == CombatTactic.Hold;
                searchRefused |= option == CombatTactic.Search;
                flankRefused |= option == CombatTactic.Flank;
                continue;
            }
            if (journal?.Recording == true)
            {
                journal.Record(Bot, "decision", "selected", option.ToString(), (float)score, enemy.EnemyProfileId, visible ? "A02" : "A01");
            }
            _acceptedEnemy = enemy;
            _acceptedTactic = option;
            _acceptedDecision = result;
            if (visible && option == CombatTactic.Cover)
            {
                _coverIntentEnemy = enemy;
                _coverIntentUntil = now + settings.VisibleCoverMemory;
            }
            if (!visible)
            {
                _hiddenFallback = option == CombatTactic.FallBack;
                _lastAccepted = enemy;
                _acceptedHidden = result;
                _lastAcceptedAt = now;
            }
            return true;
        }
        if (searchRefused && flankRefused)
        {
            _refusedRouteEnemy = enemy;
            _refusedRouteAt = now;
            _refusedRouteStamp = enemy.KnownPlaces.TimeLastKnownUpdated;
        }
        if (
            !visible
            && !shotAt
            && (ReferenceEquals(_lastAccepted, enemy) || _lastAccepted != null && !enemy.IsVisible && enemy.RealDistance > 15f)
            && now - _lastAcceptedAt < 2f
            && _acceptedHidden != ECombatDecision.ThrowGrenade
            && Bot.Decision.CurrentCombatDecision == _acceptedHidden
        )
        {
            result = _acceptedHidden;
            return true;
        }
        return false;
    }

    private bool TryExecuteTactic(
        CombatTactic tactic,
        Enemy enemy,
        EnemyList known,
        bool visible,
        bool shotAt,
        out ECombatDecision result,
        out string reason
    )
    {
        result = ECombatDecision.None;
        reason = "accepted";
        switch (tactic)
        {
            case CombatTactic.Shoot:
                // A cached visible intent may continue through a briefly obstructed shot. The shooting action controls the trigger.
                if (Bot.Decision.CurrentCombatDecision != ECombatDecision.StandAndShoot)
                {
                    Bot.Info.CalcHoldGroundDelay();
                }
                result = ECombatDecision.StandAndShoot;
                return true;
            case CombatTactic.Cover:
                // SAIN's native cover finder can fill an empty cache after selection.
                result = ECombatDecision.SeekCover;
                return true;
            case CombatTactic.FallBack:
                if (Time.time < _hiddenMovement.FallBackBanUntil || Bot.Cover.CoverPoints.Count == 0)
                {
                    break;
                }
                result = ECombatDecision.SeekCover;
                return true;
            case CombatTactic.Push:
                if (Bot.Decision.SelfActionDecisions.WantsFirstAid)
                {
                    reason = "needsFirstAid";
                    return false;
                }
                if (visible)
                {
                    if (
                        enemy.RealDistance >= GlobalSettings.General.VisiblePushDistance
                        || enemy.Path.PathToEnemyStatus != NavMeshPathStatus.PathComplete
                    )
                    {
                        break;
                    }
                }
                else
                {
                    if (
                        Time.time < _hiddenMovement.MoveBanUntil
                        || enemy.KnownPlaces.BotDistanceFromLastKnown < 2.5f && enemy.TimeSinceLastKnownUpdated > 3
                    )
                    {
                        break;
                    }
                    if (
                        !shallRushEnemy(enemy, out var cause)
                        && (
                            Bot.Info.Personality == EPersonality.Coward
                            || enemy.Path.PathToEnemyStatus != NavMeshPathStatus.PathComplete
                            || enemy.Path.PathLength > 40
                            || SAINBotSuppressClass.CalcAmmoRatio(BotOwner, out _) < .35f
                        )
                    )
                    {
                        break;
                    }
                    if (
                        Bot.Info.Personality != EPersonality.Wreckless
                        && Bot.DoorTactic.EnemyBehindDoor(enemy)
                        && EnemyWeakness.Score(Bot, enemy) < .5f
                    )
                    {
                        if (!Bot.DoorTactic.ShallHoldDoor(enemy, out reason, true))
                        {
                            break;
                        }
                        result = ECombatDecision.DoorTactic;
                        return true;
                    }
                    SetPushContext(enemy, cause);
                }
                result = ECombatDecision.RushEnemy;
                return true;
            case CombatTactic.Hold:
                if (shotAt)
                {
                    reason = "under-fire";
                    return false;
                }
                if (Time.time < _holdThreatBan || OtherContactCanSeeUs(enemy, known))
                {
                    if (Time.time >= _holdThreatBan)
                    {
                        _holdThreatBan = Time.time + 4f;
                    }
                    reason = "another-threat";
                    return false;
                }
                result = Bot.DoorTactic.ShallHoldDoor(enemy, out _) ? ECombatDecision.DoorTactic : ECombatDecision.Freeze;
                return true;
            case CombatTactic.Grenade:
                if (!shallThrowGrenade(enemy, out reason))
                {
                    return false;
                }
                result = ECombatDecision.ThrowGrenade;
                return true;
            case CombatTactic.Flank:
                if (!shallShiftCover(enemy, out reason))
                {
                    return false;
                }
                result = ECombatDecision.ShiftCover;
                return true;
            case CombatTactic.Search:
                if (Time.time < _hiddenMovement.MoveBanUntil)
                {
                    reason = "search-stalled";
                    return false;
                }
                if (!shallSearch(enemy, out reason))
                {
                    return false;
                }
                if (Bot.DoorTactic.ShallClearOnSearch(enemy, out _))
                {
                    result = ECombatDecision.DoorTactic;
                    return true;
                }
                var place = enemy.KnownPlaces.LastKnownPlace;
                if (
                    place == null
                    || place.HasArrivedPersonal
                    || place.HasArrivedSquad
                    || (
                        !ReferenceEquals(Bot.Search.PathFinder.TargetPlace, place)
                        && !Bot.Search.PathFinder.CheckEnemyPath(enemy, out reason)
                    )
                )
                {
                    break;
                }
                result = ECombatDecision.Search;
                return true;
        }
        reason = "unavailable";
        return false;
    }

    private bool UnderEffectiveFire(EnemyList known, float seconds)
    {
        if (BotOwner.Memory.IsUnderFire || Bot.Medical.TimeSinceShot < seconds)
        {
            return true;
        }
        foreach (var contact in known)
        {
            if (contact?.Status != null && (contact.Status.ShotAtMeRecently || contact.Status.ShotMeRecently))
            {
                return true;
            }
        }
        return false;
    }

    private bool OtherContactCanSeeUs(Enemy goal, EnemyList known)
    {
        foreach (var other in known)
        {
            if (other == null || ReferenceEquals(other, goal))
            {
                continue;
            }
            if (other.IsVisible || other.InLineOfSight)
            {
                return true;
            }
            bool recent =
                other.Seen && other.TimeSinceSeen < 15f && other.RealDistance < 80f
                || other.Heard && other.TimeSinceHeard < 6f && other.RealDistance < 25f;
            if (
                recent
                && other.LastKnownPosition is Vector3 from
                && !Physics.Linecast(from + Vector3.up * 1.5f, Bot.Transform.EyePosition, LayersMaskController.HighPolyWithTerrainMask)
            )
            {
                return true;
            }
        }
        return false;
    }

    private bool HoldWithoutCover(Enemy enemy, EnemyList known)
    {
        float now = Time.time;
        if (
            now < _noCoverBan
            || enemy.IsVisible
            || Bot.Cover.CoverInUse != null
            || Bot.Cover.CoverPoints.Count > 0
            || enemy.Path.PathToEnemyStatus != NavMeshPathStatus.PathInvalid
            || UnderEffectiveFire(known, 5f)
        )
        {
            return false;
        }
        if (_noCoverSince < 0f || now - _noCoverLast > 1f)
        {
            _noCoverSince = now;
        }
        _noCoverLast = now;
        if (now - _noCoverSince < 30f)
        {
            return true;
        }
        _noCoverSince = -1f;
        _noCoverBan = now + 20f;
        return false;
    }

    internal double AssaultCaution(Enemy enemy)
    {
        if (!Bot.Info.Profile.IsPMC || enemy?.KnownPlaces.LastKnownPlace == null)
        {
            return 0;
        }
        Vector3 mark = enemy.KnownPlaces.LastKnownPlace.Position;
        KnownNumbers(enemy, Bot.EnemyController.KnownEnemies, Bot.Position, mark, out int mates, out _, out _, out int groupContacts);
        return _escorts.Caution(
            Bot,
            enemy,
            mark,
            Time.time,
            groupContacts,
            mates,
            Bot.Info.PersonalitySettings.General.GetContactTacticAggression(Bot.Info.Personality)
        );
    }

    private void KnownNumbers(
        Enemy enemy,
        EnemyList known,
        Vector3 position,
        Vector3 mark,
        out int mates,
        out int sightedMates,
        out int others,
        out int groupContacts
    )
    {
        mates = sightedMates = others = groupContacts = 0;
        if (Bot.Squad?.Members != null)
        {
            foreach (var mate in Bot.Squad.Members.Values)
            {
                if (mate == null || mate == Bot || mate.IsDead || mate.GoalEnemy?.EnemyProfileId != enemy.EnemyProfileId)
                {
                    continue;
                }
                if ((mate.Position - position).sqrMagnitude <= 900)
                {
                    mates++;
                }
                if (mate.GoalEnemy.IsVisible)
                {
                    sightedMates++;
                }
            }
        }
        foreach (var other in known)
        {
            if (other == null || other == enemy || other.TimeSinceLastKnownUpdated >= 20f)
            {
                continue;
            }
            if ((other.EnemyPosition - enemy.EnemyPosition).sqrMagnitude < 400f)
            {
                others++;
            }
            if (other.LastKnownPosition is Vector3 p && (p - mark).sqrMagnitude <= 35f * 35f)
            {
                groupContacts++;
            }
        }
    }

    private bool HasMedicalRetreatStock(bool visible, bool inCover, double health)
    {
        if (visible || inCover || health > .35)
        {
            return false;
        }
        var medical = BotOwner.Medecine;
        if (!(medical?.FirstAid?.Damaged == true && medical.FirstAid.HaveSmth2Use) && medical?.SurgicalKit?.HaveWork != true)
        {
            return false;
        }
        var equipment = Bot.Player?.Inventory?.GetPlayerItems(EPlayerItems.Equipment);
        if (equipment == null)
        {
            return false;
        }
        foreach (var item in equipment)
        {
            if (item is MedKit || item?.GetItemComponent<MedKitComponent>() != null)
            {
                return true;
            }
        }
        return false;
    }

    private CombatContact CaptureCombatContact(Enemy enemy, EnemyList known, double aggression)
    {
        Vector3 position = Bot.Position;
        Vector3 mark = enemy.KnownPlaces.LastKnownPlace.Position;
        var health = Bot.Memory.Health.HealthStatus;
        var c = new CombatContact
        {
            Health = health switch
            {
                ETagStatus.Healthy => 1,
                ETagStatus.Injured => .7,
                ETagStatus.BadlyInjured => .35,
                _ => .1,
            },
            Ammo = SAINBotSuppressClass.CalcAmmoRatio(BotOwner, out _),
            Weakness = EnemyWeakness.Score(Bot, enemy),
            Looking = enemy.EnemyLookingAtMe,
            ContactAge = enemy.TimeSinceLastKnownUpdated,
            PathLength = enemy.Path.PathLength,
            KnownDistance = enemy.KnownPlaces.BotDistanceFromLastKnown,
            EnemyDistance = enemy.RealDistance,
            FreezeDistance = GlobalSettings.General.TacticalSearch.AmbushRadius,
            RecentHit = Bot.Medical.TimeSinceShot < 1.5f,
            Busy = enemy.Status.VulnerableAction != EEnemyAction.None,
            GrenadeOut = enemy.Status.VulnerableAction == EEnemyAction.HasGrenade,
            HoldsAngle = enemy.Status.TimeLastShotAtMe > 0 && Time.time - enemy.Status.TimeLastShotAtMe < 5f,
            Indoor = enemy.EnemyPlayer?.Environment == EnvironmentType.Indoor,
            InCover = Bot.Cover.CoverInUse?.BotInThisCover == true,
            BrokeOffToCover = ReferenceEquals(enemy, _coverIntentEnemy) && Time.time < _coverIntentUntil,
            QuietSearchBonus = !enemy.IsVisible && Bot.Search.Decider.QuietHeardSearch(enemy) ? 15 : 0,
            CurrentExposure = Mathf.Clamp01((Time.time - enemy.Vision.VisibleStartTime) / Mathf.Max(.5f, Bot.Info.HoldGroundDelay)),
            CoverDistance = 99,
        };
        var heard = enemy.KnownPlaces.LastHeardPlace;
        c.Coming =
            heard != null
            && heard.TimeSincePositionUpdated < 3
            && heard.SoundType is SAINSoundType.FootStep or SAINSoundType.Sprint
            && Vector3.Distance(heard.Position, position) < c.KnownDistance + 1;
        c.GrenadeReady =
            BotOwner.WeaponManager.Grenades.HaveGrenade
            && c.PathLength >= 10
            && c.KnownDistance > 8
            && c.KnownDistance < 45
            && c.ContactAge <= 20
            && c.Health > .35;
        if (!enemy.IsVisible && c.GrenadeReady && Time.time - _lastStockUpdate > 5f)
        {
            _lastStockUpdate = Time.time;
            _carriedGrenades = 0;
            foreach (var item in Bot.Player.Inventory.GetPlayerItems(EPlayerItems.Equipment))
            {
                if (item is ThrowWeap)
                {
                    _carriedGrenades++;
                }
            }
        }
        c.Grenades = _carriedGrenades;
        c.MedicalRetreatBonus = HasMedicalRetreatStock(enemy.IsVisible, c.InCover, c.Health);
        KnownNumbers(enemy, known, position, mark, out int mates, out int sightedMates, out int others, out int groupContacts);
        c.Fear = ReadFear(enemy, c.Health, others > mates);
        c.Caution = _escorts.Caution(Bot, enemy, mark, Time.time, groupContacts, mates, aggression);
        c.Numbers = Mathf.Clamp(mates - others, -2, 2) / 2d;
        c.VisibleMates = Mathf.Min(sightedMates, 2) / 2d;
        CaptureWeapon(ref c);
        if (enemy.IsVisible)
        {
            var eye = enemy.EnemyPosition + Vector3.up * 1.5f;
            foreach (var cover in Bot.Cover.CoverPoints)
            {
                if (cover == null)
                {
                    continue;
                }
                float d = Vector3.Distance(position, cover.Position);
                if (d < c.CoverDistance && Physics.Linecast(eye, cover.Position + Vector3.up, LayersMaskController.HighPolyWithTerrainMask))
                {
                    c.CoverDistance = d;
                    c.CoverReachable = true;
                }
            }
        }
        else if (!c.InCover)
        {
            int walls = 0;
            for (int i = 0; i < 8 && walls < 3; i++)
            {
                float a = i * Mathf.PI / 4f;
                if (
                    Physics.Raycast(
                        position + Vector3.up * 1.1f,
                        new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)),
                        2.5f,
                        LayersMaskController.HighPolyWithTerrainMask
                    )
                )
                {
                    walls++;
                }
            }
            c.OpenGround =
                walls < 3
                && !Physics.Linecast(mark + Vector3.up * 1.4f, position + Vector3.up, LayersMaskController.HighPolyWithTerrainMask);
        }
        return c;
    }

    private void CaptureWeapon(ref CombatContact c)
    {
        if (Bot.Info.WeaponInfo.CurrentWeapon is not Weapon weapon)
        {
            c.Cqb = .5;
            c.IdealRange = 30;
            return;
        }
        var info = Bot.PlayerComponent?.Equipment?.CurrentWeaponInfo;
        (c.Cqb, c.Long, c.IdealRange) = CombatLoadout.Read(
            GlobalSettings.General.TacticalLoadout,
            Bot.Info.WeaponInfo.EWeaponClass,
            weapon.BoltAction,
            Bot.Info.WeaponInfo.HasFireMode(Weapon.EFireMode.fullauto),
            weapon.FireRate,
            info?.HasOptic == true,
            info?.HasRedDot == true
        );
    }
}
