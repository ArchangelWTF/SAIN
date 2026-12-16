using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HandBook;
using EFT.InventoryLogic;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Memory;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;
using ContactPoint = SAIN.SAINComponent.Classes.Tactics.Contact.ContactPoint;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private readonly ConditionalWeakTable<Enemy, ConflictEncounter> _encounters = new();
    private readonly FightWithdrawal _withdrawal = new();
    private readonly TacticalOutcomes _outcomes = new();
    private readonly HashSet<string> _retainedContacts = new();
    private readonly (string Action, ContactPoint? Destination)[] _options = new (string, ContactPoint?)[7];
    private static readonly string[] _outcomeNames = { "Hold", "Shoot", "Push", "Search", "Flank", "Cover", "FallBack" };
    private static readonly EquipmentSlot[] _lootSlots = { EquipmentSlot.Backpack, EquipmentSlot.Pockets, EquipmentSlot.TacticalVest };
    private List<Item> _cargo;
    private float _cargoUntil;
    private float _outcomeAt;
    private int _cargoThreshold;
    private bool _valuable;
    private Enemy _avoiding;
    private Enemy _acceptedEnemy;

    internal string ReplayAvoidanceTarget
    {
        get { return _avoiding?.EnemyProfileId; }
    }

    internal string CurrentWithdrawalReason
    {
        get
        {
            return
                ExecutedAvoidance
                && _avoiding != null
                && ReferenceEquals(_avoiding, Bot.GoalEnemy)
                && Bot.Decision.CurrentCombatDecision == ECombatDecision.SeekCover
                ? (
                    _withdrawal.Active(Time.time) ? _withdrawal.Reason
                    : _encounters.TryGetValue(_avoiding, out var choice) ? choice.Reason
                    : null
                )
                : null;
        }
    }

    internal string TakeReplayAvoidanceReason()
    {
        if (_avoiding == null)
        {
            return null;
        }
        if (_withdrawal.Active(Time.time))
        {
            if (_withdrawal.Announced)
            {
                return "withdrawal-resumed";
            }
            _withdrawal.Announced = true;
            return _withdrawal.Reason;
        }
        return _encounters.TryGetValue(_avoiding, out var choice) ? choice.Reason : null;
    }

    private readonly OutcomeFrame _outcomeFrame = new();
    private Enemy _exposureContact;
    private Vector3 _exposureOrigin;
    private Vector3 _exposureMark;
    private float _measuredExposure;
    private float _measuredAt = -10f;

    private float SampleCoverExposure(Enemy enemy, Vector3 remembered)
    {
        var origin = Bot.Position;
        if (
            ReferenceEquals(_exposureContact, enemy)
            && Time.time - _measuredAt <= .7f
            && (origin - _exposureOrigin).sqrMagnitude <= .25f
            && (remembered - _exposureMark).sqrMagnitude <= 4f
        )
        {
            return _measuredExposure;
        }
        _measuredAt = Time.time;
        _exposureContact = enemy;
        _exposureOrigin = origin;
        _exposureMark = remembered;
        var from = remembered + Vector3.up * 1.4f;
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        int open = Physics.Linecast(from, Bot.Transform.EyePosition, mask) ? 0 : 1;
        if (!Physics.Linecast(from, origin + Vector3.up, mask))
        {
            open++;
        }
        if (!Physics.Linecast(from, origin + Vector3.up * .45f, mask))
        {
            open++;
        }
        return _measuredExposure = open / 3f;
    }

    private CombatTactic _acceptedTactic;
    private ECombatDecision _acceptedDecision;
    internal static readonly OutcomeConfig OutcomeDefaults = new();
    internal static readonly ConflictAvoidanceConfig AvoidanceDefaults = new();

    private static ContactPoint Point(Vector3 p)
    {
        return new(p.x, p.y, p.z);
    }

    private bool Loaded(int threshold, float now)
    {
        if (now < _cargoUntil && threshold == _cargoThreshold)
        {
            return _valuable;
        }
        var book = Singleton<Handbook>.Instance;
        var equipment = Bot.Player.Inventory?.Equipment;
        if (book == null || equipment == null)
        {
            return false;
        }
        _cargo ??= new List<Item>(48);
        double total = 0;
        try
        {
            foreach (var slot in _lootSlots)
            {
                if (equipment.GetSlot(slot)?.ContainedItem is not CompoundItem bag)
                {
                    continue;
                }
                foreach (var grid in bag.Grids)
                {
                    foreach (var item in grid.Items)
                    {
                        item.GetAllItemsNonAlloc(_cargo);
                    }
                }
            }
            foreach (var item in _cargo)
            {
                if (book.StructuredItems[item.TemplateId]?.Data is not { } entry)
                {
                    continue;
                }
                total += (double)entry.Price * Math.Max(0, item.StackObjectsCount);
                if (total >= threshold)
                {
                    break;
                }
            }
        }
        finally
        {
            _cargo.Clear();
        }
        _cargoThreshold = threshold;
        _cargoUntil = now + 5f;
        return _valuable = total >= threshold;
    }

    private bool ImmediateDanger(Enemy e)
    {
        return BotOwner.Memory.IsUnderFire
            || Bot.Suppression.IsSuppressed
            || Bot.EnemyController.VisibleEnemies.Count > 1
            || Bot.Medical.TimeLastShot > 0 && Bot.Medical.TimeSinceShot < 3
            || e.Status.ShotAtMeRecently
            || e.Status.ShotMeRecently
            || e.IsVisible && e.RealDistance < 12
            || Bot.Decision.DogFightDecision.DogFightActive
            || Bot.Grenade.GrenadeDangerPoint != null;
    }

    private bool LeavingRaid
    {
        get
        {
            return Bot.Info.ForceExtract
                || Bot.Memory.Extract.ExfilPosition.HasValue && Bot.Memory.Extract.ExtractReason != EExtractReason.None
                || TacticalIntegration.OrbitWantsExtraction(Bot.ProfileId);
        }
    }

    internal void WitnessLoss(Player mate, IPlayer attacker, int survivors)
    {
        if (
            mate == null
            || mate == Bot.Player
            || (!GlobalSettings.General.TacticalEnvironment.AvoidConflicts && !GlobalSettings.General.ReactToSquadLoss)
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return;
        }
        var eye = Bot.Transform.EyePosition;
        var to = mate.Position + Vector3.up * .9f - eye;
        if (
            to.sqrMagnitude > 6400
            || Vector3.Dot(Bot.Player.LookDirection, to.normalized) < .45f
            || Physics.Linecast(eye, eye + to, LayersMaskController.HighPolyWithTerrainMask)
        )
        {
            return;
        }
        string killer = attacker?.ProfileId;
        if (killer == null || !Bot.EnemyController.Enemies.TryGetValue(killer, out Enemy seen) || !seen.IsVisible)
        {
            killer = "";
        }
        if (GlobalSettings.General.TacticalEnvironment.AvoidConflicts)
        {
            _withdrawal.Death(Time.time, RuntimeHelpers.GetHashCode(Bot.Squad), mate.ProfileId, Math.Max(0, survivors - 1), killer);
        }
        if (
            !GlobalSettings.General.ReactToSquadLoss
            || to.sqrMagnitude > 1600f
            || !mate.IsAI
            || mate.HealthController?.IsAlive != false
            || !TacticalIntegration.CanRecordDeath(mate)
            || string.IsNullOrEmpty(mate.ProfileId)
            || !(_witnessedCasualties ??= new()).Add(mate.ProfileId)
        )
        {
            return;
        }
        var known = Bot.GoalEnemy;
        if (known?.EnemyKnown != true || known.LastKnownPosition == null)
        {
            return;
        }
        _lossContact = known.EnemyProfileId;
        _lossAt = Time.time;
        bool identified = killer.Length != 0 && killer == _lossContact;
        _pressAfterLoss = identified && Bot.Info.PersonalitySettings.Rush.CanRushEnemyReloadHeal;
        _lossStarted = -1f;
        _lossArrived = -1f;
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "S05",
            "witnessed-loss",
            new
            {
                ally = mate.ProfileId,
                survivors,
                identified,
                pressAfterLoss = _pressAfterLoss,
                distance = to.magnitude,
            },
            _lossContact
        );
        Bot.OnTacticalManeuver("S05", identified ? "witnessed identified attacker" : "witnessed loss, known sector only");
    }

    private HashSet<string> _witnessedCasualties;
    private string _lossContact;
    private float _lossAt;
    private float _lossStarted = -1f;
    private bool _pressAfterLoss;
    private float _lossArrived;
    private Vector3 _lossDestination;
    private Vector3 _lossSector;
    private Vector3? _selectedLossDestination;
    internal Vector3? LossWatchPoint { get; private set; }

    private bool TryReactToLoss(Enemy enemy, out ECombatDecision result)
    {
        result = ECombatDecision.None;
        if (
            !GlobalSettings.General.ReactToSquadLoss
            || _lossContact == null
            || enemy.EnemyProfileId != _lossContact
            || (
                _lossStarted < 0f ? Time.time - _lossAt > 10f
                : _pressAfterLoss ? Time.time - _lossStarted >= 15f
                : _lossArrived >= 0f && Time.time - _lossArrived >= 20f
            )
            || enemy.IsVisible
            || !enemy.EnemyKnown
            || ImmediateDanger(enemy)
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || !enemy.LastKnownPosition.HasValue
        )
        {
            return false;
        }
        var point = enemy.LastKnownPosition.Value;
        if (
            _lossStarted < 0f
                && (Vector3.ProjectOnPlane(point - Bot.Position, Vector3.up).sqrMagnitude > 6400f || enemy.TimeSinceLastKnownUpdated > 20f)
            || _lossStarted >= 0f && !_pressAfterLoss && enemy.TimeSinceLastKnownUpdated > 25f
        )
        {
            return false;
        }
        var reload = BotOwner.WeaponManager.Reload;
        if (reload.Reloading || BotOwner.Medecine.Using)
        {
            return false;
        }
        if (_lossStarted < 0f)
        {
            _lossSector = point;
            if (_pressAfterLoss)
            {
                if (!Bot.Mover.CanGoToPoint(point, out var route, false) || route.corners.Length < 2)
                {
                    _lossContact = null;
                    return false;
                }
                var corners = route.corners;
                _lossDestination = corners[corners.Length - 1];
            }
            else if (!Bot.SquadCombat.FindLossWatchPosition(enemy, point, out _lossDestination))
            {
                _lossDestination = Bot.Position;
            }
            _lossStarted = Time.time;
        }
        if (_lossArrived < 0f && (_lossDestination - Bot.Position).sqrMagnitude <= 1.5f * 1.5f)
        {
            _lossArrived = Time.time;
        }
        if (_lossArrived < 0f && Time.time - _lossStarted > 12f)
        {
            _lossContact = null;
            return false;
        }
        if (_lossArrived < 0f)
        {
            _selectedLossDestination = _lossDestination;
        }
        else
        {
            LossWatchPoint = _lossSector + Vector3.up * 1.3f;
        }
        result = _lossArrived < 0f ? ECombatDecision.MoveToEngage : ECombatDecision.Freeze;
        return true;
    }

    private bool TryAvoidFight(Enemy e, out ECombatDecision decision)
    {
        decision = ECombatDecision.None;
        _avoiding = null;
        if (
            !GlobalSettings.General.TacticalEnvironment.AvoidConflicts
            || e.IsZombie
            || !ReferenceEquals(e, Bot.GoalEnemy)
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
        )
        {
            return false;
        }
        float now = Time.time;
        bool hurt = Bot.Memory.Health.HealthStatus != ETagStatus.Healthy;
        bool danger = ImmediateDanger(e);
        string personality = Bot.Info.Personality.CachedName();
        var cfg = AvoidanceDefaults;
        int group = Bot.Squad == null ? 0 : RuntimeHelpers.GetHashCode(Bot.Squad);
        if (e.IsVisible || e.EnemyKnown && e.TimeSinceLastKnownUpdated <= 20)
        {
            _withdrawal.Contact(now, group);
            if (now >= _withdrawal.NextSample)
            {
                _withdrawal.NextSample = now + 1;
                int threats = 0;
                int friends = 1;
                foreach (var contact in Bot.EnemyController.KnownEnemies)
                {
                    if (
                        contact.EnemyKnown
                        && contact.EnemyPlayer?.HealthController?.IsAlive == true
                        && (contact.IsVisible || contact.TimeSinceLastKnownUpdated <= 12)
                        && contact.LastKnownPosition is Vector3 pos
                        && (pos - Bot.Position).sqrMagnitude <= 14400
                    )
                    {
                        threats++;
                    }
                }
                if (Bot.Squad?.Members != null)
                {
                    foreach (var mate in Bot.Squad.Members.Values)
                    {
                        if (
                            mate != Bot
                            && mate != null
                            && !mate.IsDead
                            && mate.BotActive
                            && (mate.Position - Bot.Position).sqrMagnitude <= 1225
                        )
                        {
                            friends++;
                        }
                    }
                }
                bool checkSupplies = cfg.WithdrawOnSupplies && now - _withdrawal.Since >= cfg.SupplyFightTime;
                if (checkSupplies && now >= _withdrawal.NextSupplies)
                {
                    _withdrawal.NextSupplies = now + 3;
                    _lowAmmo = LowUsableAmmunition(Bot, cfg.WithdrawalAmmo);
                    _untreated = Bot.Memory.Health.HealthStatus is ETagStatus.BadlyInjured or ETagStatus.Dying && LacksTreatment(Bot);
                }
                var cause = _withdrawal.NewCause(
                    now,
                    cfg.WithdrawOutnumbered && threats > friends,
                    checkSupplies && _lowAmmo,
                    checkSupplies && _untreated,
                    cfg.WithdrawOnLoss
                );
                if (cause != WithdrawalCause.None)
                {
                    float roll = UnityEngine.Random.value;
                    double chance = FightWithdrawal.Chance(
                        cfg,
                        personality,
                        cause,
                        Loaded(cfg.CargoThreshold(personality), now),
                        LeavingRaid,
                        _withdrawal.Attacker == e.EnemyProfileId
                            && e.IsVisible
                            && e.Status.VulnerableAction is EEnemyAction.Reloading or EEnemyAction.Healing or EEnemyAction.UsingSurgery
                    );
                    if (roll < chance)
                    {
                        _withdrawal.Begin(now, FightWithdrawal.Label(cause), (float)cfg.WithdrawalTime);
                    }
                    if (Logger.DebugEnabled)
                    {
                        Logger.LogDebug($"A14 {Bot.ProfileId} withdrawal={cause} chance={chance:F2} roll={roll:F2}");
                    }
                    Bot.DiagnosticJournal?.Detail(
                        Bot,
                        "A14",
                        "withdrawal",
                        new
                        {
                            cause = cause.ToString(),
                            chance,
                            roll,
                            accepted = roll < chance,
                            threats,
                            friends,
                            lowAmmo = _lowAmmo,
                            untreated = _untreated,
                            personality,
                        },
                        e.EnemyProfileId
                    );
                }
            }
        }
        if (_withdrawal.Active(now) && !danger)
        {
            _avoiding = e;
            decision = ECombatDecision.SeekCover;
            return true;
        }
        if (!_encounters.TryGetValue(e, out var choice))
        {
            if (!e.IsVisible)
            {
                return false;
            }
            _encounters.Add(e, choice = new());
        }
        bool looking = e.IsVisible && e.EnemyLookingAtMe;
        if (
            choice.FirstDecision(now)
            && e.IsVisible
            && !danger
            && !BotOwner.ShootData.Shooting
            && (e.EnemyInfo.PersonalLastShootTime < 0 || now - e.EnemyInfo.PersonalLastShootTime > 60)
        )
        {
            bool leaving = LeavingRaid;
            bool hasCargo = Loaded(cfg.CargoThreshold(personality), now);
            var chance = ConflictEncounter.Chance(
                personality,
                hasCargo,
                leaving,
                hurt,
                !looking && e.EnemyPlayer.Profile?.Info?.Settings?.Role == WildSpawnType.assault,
                cfg.ChanceScale
            );
            if (chance > 0)
            {
                var roll = UnityEngine.Random.value;
                choice.Reason =
                    leaving ? "extracting"
                    : hasCargo ? "valuable-cargo"
                    : hurt ? "wounded"
                    : "unaware-scav";
                choice.Start(now, chance, roll, looking, leaving || hurt, e.LastKnownPosition.HasValue);
                if (Logger.DebugEnabled)
                {
                    Logger.LogDebug(
                        $"A14 {Bot.ProfileId} vs {e.EnemyProfileId} personality={personality} valuable={hasCargo} chance={chance:F2} roll={roll:F2} action={choice.Action}"
                    );
                }
                Bot.DiagnosticJournal?.Detail(
                    Bot,
                    "A14",
                    "avoidance",
                    new
                    {
                        personality,
                        cargoThreshold = cfg.CargoThreshold(personality),
                        hasCargo,
                        hurt,
                        leaving,
                        looking,
                        chance,
                        roll,
                        choice.Reason,
                        action = choice.Action.ToString(),
                    },
                    e.EnemyProfileId
                );
                var journal = SAIN.Components.GameWorldComponent.Instance?.TacticalJournal;
                if (journal?.Recording == true)
                {
                    journal.Record(
                        Bot,
                        "decision",
                        roll < chance ? "roll passed" : "roll declined",
                        "avoid conflict",
                        roll,
                        e.EnemyProfileId
                    );
                }
            }
        }
        if (!choice.Continue(now, danger || BotOwner.ShootData.Shooting, looking, e.LastKnownPosition.HasValue))
        {
            return false;
        }
        _avoiding = e;
        decision = choice.Action == AvoidanceAction.LetPass ? ECombatDecision.Freeze : ECombatDecision.SeekCover;
        return true;
    }

    internal bool WithholdShot(Enemy e)
    {
        if (
            e == null
            || !ReferenceEquals(_avoiding, e)
            || !ReferenceEquals(Bot.GoalEnemy, e)
            || !GlobalSettings.General.TacticalEnvironment.AvoidConflicts
            || !TacticalIntegration.Allows(Bot)
            || !TacticalRoleScope.Supports(Bot)
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || ImmediateDanger(e)
        )
        {
            return false;
        }
        var action = Bot.Decision.CurrentCombatDecision;
        if (_withdrawal.Active(Time.time) && action == ECombatDecision.SeekCover)
        {
            return !(e.IsVisible && e.EnemyLookingAtMe);
        }
        if (
            !_encounters.TryGetValue(e, out var choice)
            || !choice.Continue(Time.time, false, e.IsVisible && e.EnemyLookingAtMe, e.LastKnownPosition.HasValue)
        )
        {
            return false;
        }
        return action == (choice.Action == AvoidanceAction.LetPass ? ECombatDecision.Freeze : ECombatDecision.SeekCover);
    }

    private OutcomeFrame OutcomeState(Enemy e)
    {
        var mark = e.LastKnownPosition;
        var cover = Bot.Cover.CoverPoint_MovingTo ?? Bot.Cover.CoverInUse;
        Vector3? goal =
            _acceptedTactic is CombatTactic.Push or CombatTactic.Search ? mark
            : _acceptedTactic is CombatTactic.Cover or CombatTactic.FallBack or CombatTactic.Flank ? cover?.Position
            : null;
        var result = _outcomeFrame;
        result.Now = Time.time;
        result.Target = e.EnemyProfileId;
        result.Instance = RuntimeHelpers.GetHashCode(e);
        result.HasContact = e.EnemyKnown && mark.HasValue;
        result.ContactAge = e.TimeSinceLastKnownUpdated;
        result.ContactLifetime = GlobalSettings.Mind.TacticalContactLifetime;
        result.Origin = Point(Bot.Position);
        result.Known = mark.HasValue ? Point(mark.Value) : default;
        result.Visible = e.IsVisible;
        result.Health = Bot.Player.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Normalized;
        result.Hurt = Bot.Memory.Health.HealthStatus != ETagStatus.Healthy;
        result.Action = _acceptedTactic.CachedName();
        result.Owned =
            ReferenceEquals(_acceptedEnemy, e)
            && Bot.SAINLayersActive
            && Bot.Decision.CurrentCombatDecision == _acceptedDecision
            && _actualObserved
            && ReferenceEquals(_observationEnemy, e)
            && _observationFeature is "A01" or "A02" or "A03";
        result.ForcedRetreat = Bot.Decision.CurrentSelfDecision != ESelfActionType.None;
        result.HasDestination = goal.HasValue;
        result.Destination = goal.HasValue ? Point(goal.Value) : default;
        result.Protected = Bot.Cover.CoverInUse is { BotInThisCover: true, Spotted: false } point && !point.CoverData.IsBad;
        result.ExposureKnown = mark.HasValue && result.Owned && _acceptedTactic is CombatTactic.Cover or CombatTactic.FallBack;
        result.Exposure = result.ExposureKnown ? SampleCoverExposure(e, mark.Value) : 0;
        return result;
    }

    private void ObserveOutcome(Enemy e, bool enabled, bool actionInterrupted)
    {
        if (!enabled || !GlobalSettings.General.TacticalEnvironment.LearnOutcomes)
        {
            if (_outcomes.HasAttempt || _outcomes.HistoryCount > 0)
            {
                _outcomes.Clear();
            }
            _acceptedEnemy = null;
            return;
        }
        float now = Time.time;
        if (now < _outcomeAt)
        {
            return;
        }
        _outcomeAt = now + .1f;
        _retainedContacts.Clear();
        if (Bot.EnemyController.KnownEnemies.Count > 32)
        {
            _outcomes.Clear();
            return;
        }
        float lifetime = GlobalSettings.Mind.TacticalContactLifetime;
        foreach (var contact in Bot.EnemyController.KnownEnemies)
        {
            if (contact?.EnemyKnown == true && contact.TimeSinceLastKnownUpdated >= 0 && contact.TimeSinceLastKnownUpdated < lifetime)
            {
                _retainedContacts.Add(contact.EnemyProfileId);
            }
        }
        _outcomes.Retain(_retainedContacts);
        var sample = OutcomeState(e);
        sample.HasContact &= _retainedContacts.Contains(sample.Target);
        sample.Owned &= !actionInterrupted;
        _outcomes.Observe(sample, OutcomeDefaults);
        var diagnostics = Bot.DiagnosticJournal;
        if (diagnostics?.Sample(Bot.ProfileId, "E04") == true)
        {
            diagnostics.Detail(Bot, "E04", "evaluated", _outcomes.Trace, e.EnemyProfileId);
        }
    }

    internal void RecordEncounterDamage(DamageInfo damage, float amount)
    {
        if (!_outcomes.HasAttempt || !TacticalIntegration.Allows(Bot))
        {
            return;
        }
        var attacker = damage.Player?.iPlayer;
        var contact =
            damage.DamageType == EDamageType.Bullet && !damage.DelayedDamage && attacker != null && attacker.ProfileId != Bot.ProfileId
                ? Bot.EnemyController.GetEnemy(attacker.ProfileId, true)
                : null;
        if (contact?.EnemyKnown == true)
        {
            var heard = contact.KnownPlaces.LastHeardPlace;
            bool recognized = TacticalOutcomes.RecognizedAttacker(
                contact.TimeSinceLastKnownUpdated,
                GlobalSettings.Mind.TacticalContactLifetime,
                contact.IsVisible,
                contact.KnownPlaces.LastSeenPlace?.TimeSincePositionUpdated ?? -1f,
                heard?.SoundType?.IsGunShot() == true,
                heard?.TimeSincePositionUpdated ?? -1f
            );
            if (!recognized)
            {
                contact = null;
            }
        }
        else
        {
            contact = null;
        }
        _outcomes.Hit(Time.time, contact?.EnemyProfileId ?? "", contact == null ? 0 : RuntimeHelpers.GetHashCode(contact), amount);
    }

    private void AdjustOutcomes(CombatRanking ranking, Enemy e, CombatContact context, bool urgent)
    {
        var changed = ScoreOutcomes(ranking, e, context, urgent);
        if (changed != null)
        {
            Bot.OnTacticalManeuver("E04", "adjusted " + changed);
        }
    }

    private string ScoreOutcomes(CombatRanking ranking, Enemy e, CombatContact context, bool urgent)
    {
        if (
            !GlobalSettings.General.TacticalEnvironment.LearnOutcomes
            || _outcomes.HistoryCount == 0
            || urgent
            || context.Ammo < .25
            || context.Health < 1
            || Bot.Suppression.IsSuppressed
        )
        {
            return null;
        }
        var f = OutcomeState(e);
        for (int i = 0; i < _options.Length; i++)
        {
            var action = _outcomeNames[i];
            var cover = Bot.Cover.CoverPoint_MovingTo ?? Bot.Cover.CoverInUse;
            _options[i] = (
                action,
                action is "Push" or "Search" ? f.Known
                : action is "Cover" or "FallBack" or "Flank" && cover != null ? Point(cover.Position)
                : null
            );
        }
        var review = _outcomes.Review(f, _options, OutcomeDefaults);
        if (review.Remaining <= 0)
        {
            return null;
        }
        foreach (var effect in review.Effects)
        {
            if (
                effect.Results >= OutcomeDefaults.MinimumResults
                && double.IsFinite(effect.Delta)
                && Enum.TryParse<CombatTactic>(effect.Action, out var action)
            )
            {
                var previous = ranking.Score(action);
                ranking.ApplyOutcome(action, Math.Clamp(effect.Delta, -OutcomeDefaults.PenaltyCap, OutcomeDefaults.BonusCap));
                effect.Applied = ranking.Score(action) - previous;
            }
        }
        ranking.Sort();
        foreach (var effect in review.Effects)
        {
            if (effect.Applied != 0)
            {
                return effect.Action;
            }
        }
        return null;
    }
}
