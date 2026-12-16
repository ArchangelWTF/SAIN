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
    private readonly ConditionalWeakTable<Enemy, ConflictEncounter> encounters = new();
    private readonly FightWithdrawal withdrawal = new();
    private readonly TacticalOutcomes outcomes = new();
    private readonly HashSet<string> retainedContacts = new();
    private readonly (string Action, ContactPoint? Destination)[] options = new (string, ContactPoint?)[7];
    private static readonly string[] outcomeNames = { "Hold", "Shoot", "Push", "Search", "Flank", "Cover", "FallBack" };
    private static readonly EquipmentSlot[] lootSlots = { EquipmentSlot.Backpack, EquipmentSlot.Pockets, EquipmentSlot.TacticalVest };
    private List<Item> cargo;
    private float cargoUntil;
    private float outcomeAt;
    private int cargoThreshold;
    private bool valuable;
    private Enemy avoiding;
    private Enemy acceptedEnemy;

    internal string ReplayAvoidanceTarget
    {
        get { return avoiding?.EnemyProfileId; }
    }

    internal string CurrentWithdrawalReason
    {
        get
        {
            return
                ExecutedAvoidance
                && avoiding != null
                && ReferenceEquals(avoiding, Bot.GoalEnemy)
                && Bot.Decision.CurrentCombatDecision == ECombatDecision.SeekCover
                ? (
                    withdrawal.Active(Time.time) ? withdrawal.Reason
                    : encounters.TryGetValue(avoiding, out var choice) ? choice.Reason
                    : null
                )
                : null;
        }
    }

    internal string TakeReplayAvoidanceReason()
    {
        if (avoiding == null)
        {
            return null;
        }
        if (withdrawal.Active(Time.time))
        {
            if (withdrawal.Announced)
            {
                return "withdrawal-resumed";
            }
            withdrawal.Announced = true;
            return withdrawal.Reason;
        }
        return encounters.TryGetValue(avoiding, out var choice) ? choice.Reason : null;
    }

    private readonly OutcomeFrame outcomeFrame = new();
    private Enemy exposureContact;
    private Vector3 exposureOrigin;
    private Vector3 exposureMark;
    private float measuredExposure;
    private float measuredAt = -10f;

    private float SampleCoverExposure(Enemy enemy, Vector3 remembered)
    {
        var origin = Bot.Position;
        if (
            ReferenceEquals(exposureContact, enemy)
            && Time.time - measuredAt <= .7f
            && (origin - exposureOrigin).sqrMagnitude <= .25f
            && (remembered - exposureMark).sqrMagnitude <= 4f
        )
        {
            return measuredExposure;
        }
        measuredAt = Time.time;
        exposureContact = enemy;
        exposureOrigin = origin;
        exposureMark = remembered;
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
        return measuredExposure = open / 3f;
    }

    private CombatTactic acceptedTactic;
    private ECombatDecision acceptedDecision;
    internal static readonly OutcomeConfig OutcomeDefaults = new();
    internal static readonly ConflictAvoidanceConfig AvoidanceDefaults = new();

    private static ContactPoint Point(Vector3 p)
    {
        return new(p.x, p.y, p.z);
    }

    private bool Loaded(int threshold, float now)
    {
        if (now < cargoUntil && threshold == cargoThreshold)
        {
            return valuable;
        }
        var book = Singleton<Handbook>.Instance;
        var equipment = Bot.Player.Inventory?.Equipment;
        if (book == null || equipment == null)
        {
            return false;
        }
        cargo ??= new List<Item>(48);
        double total = 0;
        try
        {
            foreach (var slot in lootSlots)
            {
                if (equipment.GetSlot(slot)?.ContainedItem is not CompoundItem bag)
                {
                    continue;
                }
                foreach (var grid in bag.Grids)
                {
                    foreach (var item in grid.Items)
                    {
                        item.GetAllItemsNonAlloc(cargo);
                    }
                }
            }
            foreach (var item in cargo)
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
            cargo.Clear();
        }
        cargoThreshold = threshold;
        cargoUntil = now + 5f;
        return valuable = total >= threshold;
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
            withdrawal.Death(Time.time, RuntimeHelpers.GetHashCode(Bot.Squad), mate.ProfileId, Math.Max(0, survivors - 1), killer);
        }
        if (
            !GlobalSettings.General.ReactToSquadLoss
            || to.sqrMagnitude > 1600f
            || !mate.IsAI
            || mate.HealthController?.IsAlive != false
            || !TacticalIntegration.CanRecordDeath(mate)
            || string.IsNullOrEmpty(mate.ProfileId)
            || !(witnessedCasualties ??= new()).Add(mate.ProfileId)
        )
        {
            return;
        }
        var known = Bot.GoalEnemy;
        if (known?.EnemyKnown != true || known.LastKnownPosition == null)
        {
            return;
        }
        lossContact = known.EnemyProfileId;
        lossAt = Time.time;
        bool identified = killer.Length != 0 && killer == lossContact;
        pressAfterLoss = identified && Bot.Info.PersonalitySettings.Rush.CanRushEnemyReloadHeal;
        lossStarted = -1f;
        lossArrived = -1f;
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "S05",
            "witnessed-loss",
            new
            {
                ally = mate.ProfileId,
                survivors,
                identified,
                pressAfterLoss,
                distance = to.magnitude,
            },
            lossContact
        );
        Bot.OnTacticalManeuver("S05", identified ? "witnessed identified attacker" : "witnessed loss, known sector only");
    }

    private HashSet<string> witnessedCasualties;
    private string lossContact;
    private float lossAt;
    private float lossStarted = -1f;
    private bool pressAfterLoss;
    private float lossArrived;
    private Vector3 lossDestination;
    private Vector3 lossSector;
    private Vector3? selectedLossDestination;
    internal Vector3? LossWatchPoint { get; private set; }

    private bool TryReactToLoss(Enemy enemy, out ECombatDecision result)
    {
        result = ECombatDecision.None;
        if (
            !GlobalSettings.General.ReactToSquadLoss
            || lossContact == null
            || enemy.EnemyProfileId != lossContact
            || (
                lossStarted < 0f ? Time.time - lossAt > 10f
                : pressAfterLoss ? Time.time - lossStarted >= 15f
                : lossArrived >= 0f && Time.time - lossArrived >= 20f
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
            lossStarted < 0f
                && (Vector3.ProjectOnPlane(point - Bot.Position, Vector3.up).sqrMagnitude > 6400f || enemy.TimeSinceLastKnownUpdated > 20f)
            || lossStarted >= 0f && !pressAfterLoss && enemy.TimeSinceLastKnownUpdated > 25f
        )
        {
            return false;
        }
        var reload = BotOwner.WeaponManager.Reload;
        if (reload.Reloading || BotOwner.Medecine.Using)
        {
            return false;
        }
        if (lossStarted < 0f)
        {
            lossSector = point;
            if (pressAfterLoss)
            {
                if (!Bot.Mover.CanGoToPoint(point, out var route, false) || route.corners.Length < 2)
                {
                    lossContact = null;
                    return false;
                }
                var corners = route.corners;
                lossDestination = corners[corners.Length - 1];
            }
            else if (!Bot.SquadCombat.FindLossWatchPosition(enemy, point, out lossDestination))
            {
                lossDestination = Bot.Position;
            }
            lossStarted = Time.time;
        }
        if (lossArrived < 0f && (lossDestination - Bot.Position).sqrMagnitude <= 1.5f * 1.5f)
        {
            lossArrived = Time.time;
        }
        if (lossArrived < 0f && Time.time - lossStarted > 12f)
        {
            lossContact = null;
            return false;
        }
        if (lossArrived < 0f)
        {
            selectedLossDestination = lossDestination;
        }
        else
        {
            LossWatchPoint = lossSector + Vector3.up * 1.3f;
        }
        result = lossArrived < 0f ? ECombatDecision.MoveToEngage : ECombatDecision.Freeze;
        return true;
    }

    private bool TryAvoidFight(Enemy e, out ECombatDecision decision)
    {
        decision = ECombatDecision.None;
        avoiding = null;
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
            withdrawal.Contact(now, group);
            if (now >= withdrawal.NextSample)
            {
                withdrawal.NextSample = now + 1;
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
                bool checkSupplies = cfg.WithdrawOnSupplies && now - withdrawal.Since >= cfg.SupplyFightTime;
                if (checkSupplies && now >= withdrawal.NextSupplies)
                {
                    withdrawal.NextSupplies = now + 3;
                    lowAmmo = LowUsableAmmunition(Bot, cfg.WithdrawalAmmo);
                    untreated = Bot.Memory.Health.HealthStatus is ETagStatus.BadlyInjured or ETagStatus.Dying && LacksTreatment(Bot);
                }
                var cause = withdrawal.NewCause(
                    now,
                    cfg.WithdrawOutnumbered && threats > friends,
                    checkSupplies && lowAmmo,
                    checkSupplies && untreated,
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
                        withdrawal.Attacker == e.EnemyProfileId
                            && e.IsVisible
                            && e.Status.VulnerableAction is EEnemyAction.Reloading or EEnemyAction.Healing or EEnemyAction.UsingSurgery
                    );
                    if (roll < chance)
                    {
                        withdrawal.Begin(now, FightWithdrawal.Label(cause), (float)cfg.WithdrawalTime);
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
                            lowAmmo,
                            untreated,
                            personality,
                        },
                        e.EnemyProfileId
                    );
                }
            }
        }
        if (withdrawal.Active(now) && !danger)
        {
            avoiding = e;
            decision = ECombatDecision.SeekCover;
            return true;
        }
        if (!encounters.TryGetValue(e, out var choice))
        {
            if (!e.IsVisible)
            {
                return false;
            }
            encounters.Add(e, choice = new());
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
        avoiding = e;
        decision = choice.Action == AvoidanceAction.LetPass ? ECombatDecision.Freeze : ECombatDecision.SeekCover;
        return true;
    }

    internal bool WithholdShot(Enemy e)
    {
        if (
            e == null
            || !ReferenceEquals(avoiding, e)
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
        if (withdrawal.Active(Time.time) && action == ECombatDecision.SeekCover)
        {
            return !(e.IsVisible && e.EnemyLookingAtMe);
        }
        if (
            !encounters.TryGetValue(e, out var choice)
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
            acceptedTactic is CombatTactic.Push or CombatTactic.Search ? mark
            : acceptedTactic is CombatTactic.Cover or CombatTactic.FallBack or CombatTactic.Flank ? cover?.Position
            : null;
        var result = outcomeFrame;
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
        result.Action = acceptedTactic.CachedName();
        result.Owned =
            ReferenceEquals(acceptedEnemy, e)
            && Bot.SAINLayersActive
            && Bot.Decision.CurrentCombatDecision == acceptedDecision
            && actualObserved
            && ReferenceEquals(observationEnemy, e)
            && observationFeature is "A01" or "A02" or "A03";
        result.ForcedRetreat = Bot.Decision.CurrentSelfDecision != ESelfActionType.None;
        result.HasDestination = goal.HasValue;
        result.Destination = goal.HasValue ? Point(goal.Value) : default;
        result.Protected = Bot.Cover.CoverInUse is { BotInThisCover: true, Spotted: false } point && !point.CoverData.IsBad;
        result.ExposureKnown = mark.HasValue && result.Owned && acceptedTactic is CombatTactic.Cover or CombatTactic.FallBack;
        result.Exposure = result.ExposureKnown ? SampleCoverExposure(e, mark.Value) : 0;
        return result;
    }

    private void ObserveOutcome(Enemy e, bool enabled, bool actionInterrupted)
    {
        if (!enabled || !GlobalSettings.General.TacticalEnvironment.LearnOutcomes)
        {
            if (outcomes.HasAttempt || outcomes.HistoryCount > 0)
            {
                outcomes.Clear();
            }
            acceptedEnemy = null;
            return;
        }
        float now = Time.time;
        if (now < outcomeAt)
        {
            return;
        }
        outcomeAt = now + .1f;
        retainedContacts.Clear();
        if (Bot.EnemyController.KnownEnemies.Count > 32)
        {
            outcomes.Clear();
            return;
        }
        float lifetime = GlobalSettings.Mind.TacticalContactLifetime;
        foreach (var contact in Bot.EnemyController.KnownEnemies)
        {
            if (contact?.EnemyKnown == true && contact.TimeSinceLastKnownUpdated >= 0 && contact.TimeSinceLastKnownUpdated < lifetime)
            {
                retainedContacts.Add(contact.EnemyProfileId);
            }
        }
        outcomes.Retain(retainedContacts);
        var sample = OutcomeState(e);
        sample.HasContact &= retainedContacts.Contains(sample.Target);
        sample.Owned &= !actionInterrupted;
        outcomes.Observe(sample, OutcomeDefaults);
        var diagnostics = Bot.DiagnosticJournal;
        if (diagnostics?.Sample(Bot.ProfileId, "E04") == true)
        {
            diagnostics.Detail(Bot, "E04", "evaluated", outcomes.Trace, e.EnemyProfileId);
        }
    }

    internal void RecordEncounterDamage(DamageInfo damage, float amount)
    {
        if (!outcomes.HasAttempt || !TacticalIntegration.Allows(Bot))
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
        outcomes.Hit(Time.time, contact?.EnemyProfileId ?? "", contact == null ? 0 : RuntimeHelpers.GetHashCode(contact), amount);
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
            || outcomes.HistoryCount == 0
            || urgent
            || context.Ammo < .25
            || context.Health < 1
            || Bot.Suppression.IsSuppressed
        )
        {
            return null;
        }
        var f = OutcomeState(e);
        for (int i = 0; i < options.Length; i++)
        {
            var action = outcomeNames[i];
            var cover = Bot.Cover.CoverPoint_MovingTo ?? Bot.Cover.CoverInUse;
            options[i] = (
                action,
                action is "Push" or "Search" ? f.Known
                : action is "Cover" or "FallBack" or "Flank" && cover != null ? Point(cover.Position)
                : null
            );
        }
        var review = outcomes.Review(f, options, OutcomeDefaults);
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
