using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class WeaponDeviceController
{
    private sealed class Entry(LightComponent light)
    {
        internal readonly LightComponent Light = light;
        internal readonly DeviceCommandClock Clock = new();
    }

    private readonly List<Entry> _current = new(4);
    private readonly List<Entry> _refreshed = new(4);
    private readonly List<LightsState> _commands = new(4);
    private readonly LightDiscipline _discipline = new();
    private const float ScanInterval = 5f;
    private static int _scanOrdinal;
    private readonly double _scanPhase = (uint)System.Threading.Interlocked.Increment(ref _scanOrdinal) % 17 * (ScanInterval / 17d);
    private readonly DeviceTransition _transition = new();
    private Weapon _weapon;
    private string _commandOwner;
    private float _lastTick;
    private float _nextScan;
    private float _nextPoll;
    private float _nextAmbushRequest;
    private bool _wanted;
    private bool _unsupported;
    private bool _faulted;

    internal void Release()
    {
        _weapon = null;
        _nextPoll = _nextScan = 0;
        _current.Clear();
        _refreshed.Clear();
        _commands.Clear();
        _unsupported = false;
        _nextAmbushRequest = 0;
        _discipline.Release();
    }

    internal void InventoryChanged()
    {
        _nextScan = _nextPoll = 0;
    }

    internal void BeforeHolster(BotComponent bot, Player.FirearmController hand, TacticalDeviceSettings settings)
    {
        if (
            _faulted
            || settings?.Enabled != true
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
            || !ReferenceEquals(bot.Player.HandsController, hand)
            || hand.Item is not Weapon held
            || !HandsReady(bot, hand)
        )
        {
            return;
        }
        InventoryChanged();
        TurnOffActive(bot, hand, held, Time.time, settings, true);
        _transition.Reset();
        Release();
    }

    private static bool HandsReady(BotComponent bot, Player.FirearmController hand)
    {
        var owner = bot.BotOwner;
        return owner.WeaponManager.Selector?.IsWeaponReady == true
            && !hand.IsInRemoveOperation()
            && !hand.IsInReloadOperation()
            && !hand.IsInSpawnOperation()
            && !hand.IsInventoryOpen()
            && !hand.IsInInteractionStrictCheck()
            && !hand.IsHandsProcessing()
            && !owner.Medecine.Using
            && !owner.WeaponManager.Reload.Reloading
            && !owner.DoorOpener.Interacting
            && !bot.DoorOpener.Interacting;
    }

    private void SuspendCommands()
    {
        foreach (var entry in _current)
        {
            entry.Clock.Suspend();
        }
    }

    internal bool Update(BotComponent bot, bool desired, TacticalDeviceSettings settings)
    {
        if (
            _faulted
            || settings == null
            || !(settings.Enabled || settings.StayDark || settings.RestLights)
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            if (_weapon != null)
            {
                Release();
            }
            return false;
        }
        var owner = bot.BotOwner;
        if (
            bot.Player.HandsController is not Player.FirearmController hand
            || hand.Item is not Weapon held
            || !ReferenceEquals(held, owner.WeaponManager?.CurrentWeapon)
        )
        {
            if (_weapon != null)
            {
                Release();
            }
            return settings.Enabled && (bot.SAINLayersActive || bot.HasEnemy);
        }
        float now = Time.time;
        if (!ReferenceEquals(_weapon, held) || now < _lastTick)
        {
            Release();
            _weapon = held;
            if (_commandOwner != held.Id.ToString())
            {
                _transition.Reset();
                _commandOwner = held.Id.ToString();
            }
        }
        _lastTick = now;
        var enemy = bot.GoalEnemy;
        bool resting = !bot.SAINLayersActive && enemy?.IsVisible != true;
        float speed = bot.Player.Velocity.magnitude;
        bool restDue = _discipline.RestDue(settings, now, resting, speed);
        bool ambush = _discipline.HoldDark(
            settings,
            now,
            bot.SAINLayersActive && enemy != null && (enemy.Seen || enemy.Heard),
            enemy?.IsVisible == true,
            bot.Decision.CurrentCombatDecision == ECombatDecision.Search,
            enemy?.TimeSinceLastKnownUpdated ?? -1f,
            enemy?.RealDistance ?? -1f,
            speed
        );
        var journal = bot.DiagnosticJournal;
        if (journal?.Sample(bot.ProfileId, resting ? "L03" : "L01") == true)
        {
            journal.Detail(
                bot,
                resting ? "L03" : "L01",
                "evaluated",
                new
                {
                    resting,
                    restDue,
                    ambush,
                    speed,
                    desired,
                },
                enemy?.EnemyProfileId
            );
        }
        if (ambush || restDue)
        {
            if (restDue || now >= _nextAmbushRequest)
            {
                if (ambush)
                {
                    _nextAmbushRequest = now + .5f;
                }
                TurnOffActive(bot, hand, held, now, settings, rest: restDue);
            }
            return true;
        }
        if (!settings.Enabled || !bot.SAINLayersActive && !bot.HasEnemy)
        {
            SuspendCommands();
            return false;
        }
        if (now < _nextPoll && _wanted == desired)
        {
            return true;
        }
        _wanted = desired;
        _nextPoll = now + .05f;
        var flash = SAINPlugin.LoadedPreset.GlobalSettings.General.Flashlight;
        var native = owner.BotLight;
        bool dark = native._isInDarkPlace && flash.AllowLightOnForDarkBuildings;
        bool offWithoutEnemy = bot.Info.Profile.IsPlayerScav ? flash.TurnLightOffNoEnemySCAV : flash.TurnLightOffNoEnemyPMC;
        bool blockedByNative = desired ? !native.CanUseBySettings || !dark && owner.Memory.GoalEnemy == null && offWithoutEnemy : dark;
        bool readyToApply = !blockedByNative && HandsReady(bot, hand);
        if (journal?.Sample(bot.ProfileId, "L02") == true)
        {
            journal.Detail(
                bot,
                "L02",
                "evaluated",
                new
                {
                    desired,
                    dark,
                    blockedByNative,
                    readyToApply,
                    weapon = held.Id.ToString(),
                    devices = _current.Count,
                },
                enemy?.EnemyProfileId
            );
        }
        if (!readyToApply)
        {
            SuspendCommands();
            return true;
        }
        try
        {
            if (now >= _nextScan)
            {
                Scan(held, now);
            }
            if (_unsupported || !_transition.Allow(desired, now))
            {
                return true;
            }
            _commands.Clear();
            foreach (var e in _current)
            {
                var light = e.Light;
                bool yielding = e.Clock.Yielding;
                if (!e.Clock.ShouldSend(desired, light.IsActive, now, settings))
                {
                    if (!yielding && e.Clock.Yielding)
                    {
                        journal?.Detail(
                            bot,
                            "L02",
                            "device-overridden",
                            new
                            {
                                weapon = held.Id.ToString(),
                                device = light.Item.Id.ToString(),
                                desired,
                                observed = light.IsActive,
                            }
                        );
                    }
                    continue;
                }
                _commands.Add(
                    new LightsState
                    {
                        Id = light.Item.Id,
                        IsActive = desired,
                        LightMode = light.SelectedMode,
                    }
                );
                e.Clock.Sent(now, settings);
            }
            ApplyCommands(bot, hand, desired, "combat");
            return true;
        }
        catch (Exception ex)
        {
            _faulted = true;
            Release();
            Logger.LogWarning($"Weapon device control yielded on {bot.ProfileId}: {ex.GetBaseException().Message}");
            return false;
        }
    }

    private void TurnOffActive(
        BotComponent bot,
        Player.FirearmController hand,
        Weapon held,
        float now,
        TacticalDeviceSettings settings,
        bool holster = false,
        bool rest = false
    )
    {
        if (!holster && (!HandsReady(bot, hand) || !_transition.Allow(false, now)))
        {
            return;
        }
        try
        {
            if (now >= _nextScan)
            {
                Scan(held, now);
            }
            if (_unsupported)
            {
                return;
            }
            _commands.Clear();
            foreach (var e in _current)
            {
                if (holster ? !e.Light.IsActive : !e.Clock.ShouldSend(false, e.Light.IsActive, now, settings))
                {
                    continue;
                }
                _commands.Add(
                    new LightsState
                    {
                        Id = e.Light.Item.Id,
                        IsActive = false,
                        LightMode = e.Light.SelectedMode,
                    }
                );
                e.Clock.Sent(now, settings);
            }
            ApplyCommands(
                bot,
                hand,
                false,
                holster ? "holster"
                    : rest ? "rest"
                    : "ambush"
            );
        }
        catch (Exception ex)
        {
            _faulted = true;
            Release();
            Logger.LogWarning($"Weapon device switch-off yielded: {ex.GetBaseException().Message}");
        }
    }

    private void ApplyCommands(BotComponent bot, Player.FirearmController hand, bool active, string source)
    {
        if (_commands.Count == 0)
        {
            return;
        }
        _transition.Sent(active, Time.time);
        hand.SetLightsState(_commands.ToArray());
        bool confirmed = true;
        foreach (var device in _current)
        {
            if (device.Light.IsActive != active)
            {
                confirmed = false;
                continue;
            }
            foreach (var command in _commands)
            {
                if (command.Id == device.Light.Item.Id)
                {
                    device.Clock.Confirmed(Time.time);
                    break;
                }
            }
        }
        if (!confirmed)
        {
            return;
        }
        bot.DiagnosticJournal?.Detail(
            bot,
            "L02",
            "confirmed",
            new
            {
                active,
                devices = _commands.Count,
                source,
                weapon = ((Weapon)hand.Item).Id.ToString(),
                changed = _commands.ConvertAll(x => x.Id.ToString()),
            }
        );
        bot.ReplayExecution("W08", active ? "devices on" : "devices dark");
    }

    private void Scan(Weapon held, float now)
    {
        // Refresh each bot on its own phase. Inventory changes still force an immediate scan.
        _nextScan = (float)((Math.Floor((now - _scanPhase) / ScanInterval) + 1) * ScanInterval + _scanPhase);
        _unsupported = false;
        _refreshed.Clear();
        foreach (var mod in held.Mods)
        {
            if (mod.GetItemComponent<LightComponent>() is not { } light)
            {
                continue;
            }
            if (_refreshed.Count >= 16)
            {
                _unsupported = true;
                break;
            }
            Entry existing = null;
            foreach (var e in _refreshed)
            {
                if (e.Light.Item.Id == light.Item.Id)
                {
                    _unsupported = true;
                    break;
                }
            }
            if (_unsupported)
            {
                break;
            }
            foreach (var e in _current)
            {
                if (ReferenceEquals(e.Light, light))
                {
                    existing = e;
                    break;
                }
            }
            _refreshed.Add(existing ?? new Entry(light));
        }
        _current.Clear();
        if (!_unsupported)
        {
            _current.AddRange(_refreshed);
        }
        _refreshed.Clear();
    }
}
