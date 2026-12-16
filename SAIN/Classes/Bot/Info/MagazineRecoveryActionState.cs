using System;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Info;

internal sealed class MagazineRecoveryRuntime
{
    internal readonly MagazineRecovery<LootItem> Pending = new();
    internal IBotPathData? Path;
    internal Vector3 RouteGoal;
    internal Task<IResult>? Transaction;
    internal bool Active;
    internal bool Arrived;
    internal bool Picking;
    internal bool Ready;
    internal object? PickupRequestedFrom;
    internal Action? PickupCallback;
    internal int Token;
    internal float NextMove;
    internal float ProgressAt;
    internal float BestDistance;
    internal float PickupAt;
    internal float TransactionAt;
}

internal sealed class MagazineRecoveryActionState(BotComponent bot)
{
    private readonly MagazineRecoveryRuntime _state = new();
    private readonly System.Collections.Generic.List<Magazine> _spares = new();
    private Magazine _dropping;
    private float _requestedAt;

    internal bool BeginEmergency(Weapon gun, Magazine replacement)
    {
        var old = gun?.GetCurrentMagazine();
        if (
            old == null
            || replacement == null
            || ReferenceEquals(old, replacement)
            || gun.ReloadMode is not (Weapon.EReloadMode.ExternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport)
            || gun.MalfState.State != Weapon.EMalfunctionState.None
            || !ReferenceEquals(bot.BotOwner.WeaponManager.CurrentWeapon, gun)
            || bot.BotOwner.Medecine.Using
            || SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.EmergencyReload != true
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
            || !bot.SAINLayersActive
        )
        {
            return false;
        }
        var enemy = bot.GoalEnemy;
        bool pressure = EmergencyReloadChoice.HasPressure(
            bot.BotOwner.Memory.IsUnderFire,
            enemy?.IsVisible == true,
            enemy?.Seen == true,
            enemy?.RealDistance ?? -1f,
            enemy?.TimeSinceSeen ?? float.PositiveInfinity
        );
        int loaded = ReloadMagazineGain.Feedable(gun, old);
        foreach (var chamber in gun.Chambers)
        {
            if (chamber.ContainedItem is Ammo { IsUsed: false } round && chamber.CanAccept(round))
            {
                loaded++;
            }
        }
        if (
            !EmergencyReloadChoice.NeedsReplacement(
                pressure,
                loaded,
                old.MaxCount + gun.Chambers.Length,
                ReloadMagazineGain.Feedable(gun, replacement)
            ) || gun.GetMagazineSlot() is not { } slot
        )
        {
            return false;
        }
        int available = 0;
        try
        {
            if (!ReloadMagazineGain.ReadMagazines(bot.Player.InventoryController, _spares))
            {
                return false;
            }
            foreach (var spare in _spares)
            {
                if (!ReferenceEquals(spare, old) && ReloadMagazineGain.Feedable(gun, spare) > 0 && slot.CanAccept(spare))
                {
                    available++;
                }
            }
        }
        finally
        {
            _spares.Clear();
        }
        if (available < 2)
        {
            return false;
        }
        _dropping = old;
        _requestedAt = Time.time;
        bot.OnTacticalManeuver("W04", "requested " + old.Id);
        return true;
    }

    internal void ObserveDrop(Item item, LootItem result)
    {
        if (_dropping == null || Time.time - _requestedAt > 10 || !ReferenceEquals(item, _dropping) || !ReferenceEquals(result?.Item, item))
        {
            return;
        }
        _dropping = null;
        if (!TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            return;
        }
        PublishMagazine(item.Id.ToString(), "queued", result);
        bot.OnTacticalManeuver("W04", "dropped " + item.Id);
        if (
            SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.RecoverMagazine
            && _state.Pending.Remember(item.Id.ToString(), result)
        )
        {
            Record("queued", "original magazine dropped");
        }
    }

    internal bool CanRecover()
    {
        var r = _state;
        if (r.Pending.Count == 0)
        {
            return false;
        }
        var cfg = SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout;
        var enemy = bot.GoalEnemy;
        if (!TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            Abandon();
            return false;
        }
        bool discard = !cfg.EmergencyReload || !cfg.RecoverMagazine || bot.IsDead || bot.GameEnding;
        if (
            discard
            || bot.BotOwner.Memory.IsUnderFire
            || enemy?.IsVisible == true
            || enemy?.Seen == true && enemy.TimeSinceSeen < 12f
            || bot.Decision.CurrentCombatDecision != ECombatDecision.None
            || bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || bot.BotOwner.DoorOpener.Interacting
            || bot.BotOwner.Medecine.Using
            || bot.BotOwner.WeaponManager.Reload.Reloading
            || bot.BotOwner.WeaponManager.Grenades.ThrowindNow
        )
        {
            if (r.Active || discard)
            {
                PauseMagazineRecovery("combat or native action resumed", discard);
            }
            return false;
        }
        if (r.Transaction?.IsCompleted == true)
        {
            FinishMagazineTransaction();
            return false;
        }
        if (r.Transaction != null)
        {
            if (Time.time - r.TransactionAt <= 8)
            {
                return true;
            }
            if (r.Active)
            {
                PauseMagazineRecovery("inventory response delayed", false);
            }
            return false;
        }
        var item = r.Pending.Item;
        if (item == null || item.Item == null || !item.gameObject.activeInHierarchy)
        {
            FinishMagazineRecovery("unavailable", "original magazine no longer in world");
            return false;
        }
        if (Vector3.Distance(bot.Position, item.transform.position) > cfg.MagazineRecoveryDistance)
        {
            FinishMagazineRecovery("failed", "magazine beyond recovery distance");
            return false;
        }
        return true;
    }

    internal void Stop()
    {
        if (_state.Active)
        {
            PauseMagazineRecovery("layer yielded", false);
        }
    }

    // Ownership has already left the bot. Detach our state without touching its new mover or hands.
    internal void Abandon()
    {
        _dropping = null;
        var r = _state;
        r.Token++;
        r.Active = r.Arrived = r.Ready = r.Picking = false;
        r.Path = null;
        r.PickupRequestedFrom = r.PickupCallback = null;
        ForgetTransaction();
        r.Pending.Clear();
    }

    private void ForgetTransaction()
    {
        if (_state.Transaction != null)
        {
            _state.Transaction.ContinueWith(
                t =>
                {
                    _ = t.Exception;
                },
                TaskContinuationOptions.OnlyOnFaulted
            );
        }
        _state.Transaction = null;
    }

    internal void Dispose()
    {
        _dropping = null;
        if (_state.Active || _state.Pending.Count != 0)
        {
            PauseMagazineRecovery("bot removed", true);
        }
    }

    internal bool Steer()
    {
        var r = _state;
        if (
            !r.Active
            || r.Pending.Item == null
            || r.Path != null && bot.Mover.ActivePath != null && !ReferenceEquals(r.Path, bot.Mover.ActivePath)
        )
        {
            return false;
        }
        if (!r.Arrived)
        {
            if (r.Path == null || !ReferenceEquals(r.Path, bot.Mover.ActivePath))
            {
                return false;
            }
            bot.Steering.LookToMovingDirection();
            return true;
        }
        bot.Steering.LookToPoint(r.Pending.Item.transform.position + Vector3.up * .2f);
        return true;
    }

    private static float Length(Vector3[] corners)
    {
        float meters = 0;
        for (int i = 1; i < corners.Length; i++)
        {
            meters += Vector3.Distance(corners[i - 1], corners[i]);
        }
        return meters;
    }

    internal void Execute()
    {
        var r = _state;
        if (!CanRecover() || r.Transaction != null)
        {
            return;
        }
        var b = bot;
        var loot = r.Pending.Item!;
        var goal = loot.transform.position;
        float distance = Vector3.Distance(b.Position, goal);
        if (r.Active && distance < r.BestDistance - .2f)
        {
            r.BestDistance = distance;
            r.ProgressAt = Time.time;
        }
        if (r.Active && Time.time - r.ProgressAt > 20 && !r.Picking)
        {
            FinishMagazineRecovery("failed", "no movement progress toward magazine");
            return;
        }
        if (distance > 1.5f)
        {
            if (r.Active && Time.time < r.NextMove)
            {
                return;
            }
            r.NextMove = Time.time + 1;
            if (
                r.Path != null
                && ReferenceEquals(b.Mover.ActivePath, r.Path)
                && Vector3.Distance(goal, r.RouteGoal) < .2f
                && Time.time - r.ProgressAt < 2
            )
            {
                return;
            }
            if (!b.Mover.CanGoToPoint(goal, out var route, true))
            {
                FinishMagazineRecovery("failed", "no complete route to magazine");
                return;
            }
            var corners = route.corners;
            if (corners.Length < 2)
            {
                FinishMagazineRecovery("failed", "no route to magazine");
                return;
            }
            double distanceToWalk =
                Vector3.Distance(b.Position, corners[0]) + Length(corners) + Vector3.Distance(corners[corners.Length - 1], goal);
            if (distanceToWalk > SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout.MagazineRecoveryDistance)
            {
                FinishMagazineRecovery("failed", "route exceeds magazine recovery distance");
                return;
            }
            if (!b.Mover.WalkToPointByWay(route, true))
            {
                FinishMagazineRecovery("failed", "native movement declined");
                return;
            }
            r.Path = b.Mover.ActivePath;
            r.RouteGoal = goal;
            b.Mover.SetTargetMoveSpeed(.8f);
            b.Mover.SetTargetPose(1f);
        }
        if (!r.Active)
        {
            r.Active = true;
            r.ProgressAt = Time.time;
            r.BestDistance = distance;
            b.BotOwner.PatrollingData.Pause();
            Record("started", "returning for discarded magazine");
        }
        if (distance > 1.5f)
        {
            return;
        }
        StopMagazineRoute(b, r);
        if (b.Mover.ActivePath == null)
        {
            b.Player.Move(Vector2.zero);
        }
        // Proximity alone must not collect a magazine through a wall or on another floor.
        var head = b.Position + Vector3.up * 1.4f;
        if (
            Physics.Linecast(
                head,
                goal + Vector3.up * .05f,
                out var hit,
                LayerMask.GetMask("HighPolyCollider", "Terrain", "Door"),
                QueryTriggerInteraction.Ignore
            )
            && hit.collider.GetComponentInParent<LootItem>() != loot
        )
        {
            FinishMagazineRecovery("failed", "pickup obstructed: " + hit.collider.name);
            return;
        }
        if (!r.Arrived)
        {
            r.Arrived = true;
            r.Ready = false;
            r.PickupAt = Time.time;
            Record("arrived", "within pickup range");
        }
        if (r.Picking && !r.Ready && !ReferenceEquals(b.Player.MovementContext.OverridenState, b.Player.MovementContext.PickUpState))
        {
            r.Picking = false;
            r.PickupRequestedFrom = null;
            r.Token++;
            Record("pickup-wait", "native pickup state interrupted");
        }
        if (!r.Picking)
        {
            // MovePlayerState inherits the empty Pickup implementation. Stopping the
            // route does not synchronously enter Idle, so retry after the native state
            // changes instead of treating the first call as a started animation.
            var movement = b.Player.MovementContext;
            var current = b.Player.CurrentManagedState;
            if (movement.OverridenState == null && !ReferenceEquals(r.PickupRequestedFrom, current))
            {
                r.PickupRequestedFrom = current;
                int token = ++r.Token;
                r.PickupCallback = () =>
                {
                    if (r.Token == token)
                    {
                        r.Ready = true;
                    }
                };
                current.Pickup(true, r.PickupCallback);
                r.Picking = ReferenceEquals(movement.OverridenState, movement.PickUpState);
                Record(
                    r.Picking ? "pickup-started" : "pickup-wait",
                    r.Picking ? "native pickup state entered" : "waiting for native idle state"
                );
            }
            if (!r.Picking && Time.time - r.PickupAt > 8)
            {
                FinishMagazineRecovery("failed", "native pickup state not entered");
            }
            return;
        }
        if (!r.Ready)
        {
            if (Time.time - r.PickupAt > 8)
            {
                FinishMagazineRecovery("failed", "pickup animation did not finish");
            }
            return;
        }
        var inventory = b.Player.InventoryController;
        var place = ItemManipulator.QuickFindAppropriatePlace(
            loot.Item,
            inventory,
            new[] { inventory.Inventory.Equipment },
            ItemManipulator.EMoveItemOrder.PickUp,
            true
        );
        if (!place.Succeeded)
        {
            FinishMagazineRecovery("failed", "no compatible inventory space");
            return;
        }
        // Native transaction consumes the existing LootItem. No spawned or duplicated magazine.
        r.TransactionAt = Time.time;
        Record("pickup-ready", "native animation callback received");
        r.Transaction = inventory.TryRunNetworkTransaction(place, null);
    }

    private bool HasItem(string id)
    {
        foreach (var item in bot.Player.Inventory.Equipment.GetAllItems())
        {
            if (item.Id.ToString() == id)
            {
                return true;
            }
        }
        return false;
    }

    private void FinishMagazineTransaction()
    {
        var r = _state;
        var task = r.Transaction!;
        r.Transaction = null;
        bool confirmed = task.Status == TaskStatus.RanToCompletion && task.Result.Succeed && HasItem(r.Pending.Id);
        if (task.IsFaulted)
        {
            _ = task.Exception;
        }
        FinishMagazineRecovery(
            confirmed ? "completed" : "failed",
            confirmed ? "original magazine confirmed in inventory" : "native pickup transaction not confirmed"
        );
    }

    private void FinishMagazineRecovery(string stage, string reason)
    {
        var r = _state;
        PublishMagazine(r.Pending.Id, stage, r.Pending.Item);
        Record(stage, reason);
        PauseMagazineRecovery(reason, false, false);
        r.Pending.Finish();
    }

    private void PauseMagazineRecovery(string reason, bool clear, bool emit = true)
    {
        var r = _state;
        if (r.Active && emit)
        {
            Record("interrupted", reason);
        }
        r.Active = false;
        StopMagazineRoute(bot, r);
        var movement = bot.Player.MovementContext;
        if (
            r.Picking
            && ReferenceEquals(movement.OverridenState, movement.PickUpState)
            && r.PickupCallback != null
            && ReferenceEquals(movement.PickupAction, r.PickupCallback)
        )
        {
            try
            {
                bot.Player.CurrentManagedState.Pickup(false, null);
                bot.Player.UpdateInteractionCast();
            }
            catch { }
        }
        if (ReferenceEquals(movement.PickupAction, r.PickupCallback))
        {
            movement.PickupAction = null;
        }
        r.Picking = false;
        r.Ready = false;
        r.Arrived = false;
        r.Token++;
        r.PickupRequestedFrom = null;
        r.PickupCallback = null;
        if (clear)
        {
            ForgetTransaction();
            r.Pending.Clear();
        }
    }

    private static void StopMagazineRoute(BotComponent b, MagazineRecoveryRuntime r)
    {
        if (r.Path is BotPathDataManual path && ReferenceEquals(b.Mover.ActivePath, path) && b.Player.MovementContext.IsGrounded)
        {
            b.Mover.CancelTacticalRoute(path.NavMeshPath);
        }
        r.Path = null;
    }

    private void PublishMagazine(string item, string stage, LootItem loot)
    {
        bool valid = loot != null && loot.gameObject.activeInHierarchy;
        var at = valid ? loot.transform.position : default;
        bot.DiagnosticJournal?.Detail(
            bot,
            "W04/W11",
            stage,
            new
            {
                item,
                hasPosition = valid,
                at.x,
                at.y,
                at.z,
            }
        );
        SAIN.Interop.SAINExternal.RecordTacticalMagazine(
            bot.ProfileId,
            bot.Player?.Profile?.Nickname,
            item,
            stage,
            valid,
            at.x,
            at.y,
            at.z,
            Time.realtimeSinceStartup
        );
    }

    private void Record(string stage, string reason)
    {
        bot.OnTacticalManeuver("W11", stage + " " + _state.Pending.Id + " " + reason);
    }
}
