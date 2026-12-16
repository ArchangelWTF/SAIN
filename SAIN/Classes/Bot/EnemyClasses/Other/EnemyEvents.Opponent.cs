using EFT;
using EFT.InventoryLogic;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public partial class EnemyEvents
{
    private readonly OpponentObservationMemory _observed = new();
    private static int _sampledFrame = -1;

    public OpponentObservation GetObservedOpponent()
    {
        return _observed.Read(Time.time, SAINPlugin.LoadedPreset.GlobalSettings.General.OpponentObservations);
    }

    private bool CanRecordOpponent()
    {
        return SAINPlugin.LoadedPreset.GlobalSettings.General.OpponentObservations.Enabled
            && TacticalRoleScope.Supports(Enemy.Bot, Enemy.EnemyPlayer)
            && TacticalIntegration.Allows(Enemy.Bot);
    }

    internal void ObserveVisibleOpponent(float distance, ref float nextSample)
    {
        float now = Time.time;
        if (Time.frameCount == _sampledFrame || now < nextSample || !Enemy.IsVisible || Enemy.Bot.Flashed.IsFlashed || !CanRecordOpponent())
        {
            return;
        }

        var config = SAINPlugin.LoadedPreset.GlobalSettings.General.OpponentObservations;
        bool personal = Enemy.KnownPlaces.LatestIsPersonalSight;
        float visibleFor = Enemy.Vision.VisibleStartTime > 0 ? now - Enemy.Vision.VisibleStartTime : -1;
        if (!OpponentObservationMemory.CanSee(config, Enemy.IsVisible, personal, Enemy.TimeSinceLastKnownUpdated, visibleFor, distance))
        {
            return;
        }

        _sampledFrame = Time.frameCount;
        nextSample = now + .5f;
        if (VisiblePart(EBodyPart.LeftArm, now) && VisiblePart(EBodyPart.RightArm, now))
        {
            _observed.RecordWeapon((Enemy.EnemyPlayer.HandsController?.Item as Weapon)?.WeapClass, now);
        }

        if (distance > config.ProtectionRange)
        {
            return;
        }

        if (VisiblePart(EBodyPart.Chest, now) && Enemy.EnemyPlayer.Inventory?.Equipment is { } torso)
        {
            var outer = torso.GetSlot(EquipmentSlot.TacticalVest)?.ContainedItem ?? torso.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
            _observed.Body = Protection(outer, "seen-torso", now);
        }

        if (VisiblePart(EBodyPart.Head, now) && Enemy.EnemyPlayer.Inventory?.Equipment is { } head)
        {
            _observed.Head = Protection(head.GetSlot(EquipmentSlot.Headwear)?.ContainedItem, "seen-head", now);
        }
    }

    private static OpponentClue Protection(Item item, string source, float now)
    {
        return item == null ? new("none-visible", source, now, .6f)
            : item.GetItemComponent<ArmorComponent>() != null ? new("visible-protection", source, now, .6f)
            : default;
    }

    private bool VisiblePart(EBodyPart part, float now)
    {
        return Enemy.Vision.EnemyParts.Parts.TryGetValue(part, out var data)
            && data.CanBeSeen
            && data.LineOfSight
            && data.TimeSeen > 0
            && now - data.TimeSeen >= SAINPlugin.LoadedPreset.GlobalSettings.General.OpponentObservations.Observation;
    }

    private void RecordHeardInjury(SAINSoundType type, EnemyPlace place)
    {
        if (
            type is not (SAINSoundType.Heal or SAINSoundType.Surgery)
            || place == null
            || !ReferenceEquals(place, Enemy.KnownPlaces.LastHeardPlace)
            || !CanRecordOpponent()
        )
        {
            return;
        }

        _observed.Injury = new("possibly-injured", type == SAINSoundType.Heal ? "heard-heal" : "heard-surgery", Time.time, .35f);
    }

    private void RecordSeenImpact(EBodyPart part)
    {
        float age = Enemy.TimeSinceLastKnownUpdated;
        if (
            Enemy.IsVisible
            && age >= 0
            && age <= .5f
            && !Enemy.Bot.Flashed.IsFlashed
            && CanRecordOpponent()
            && VisiblePart(part, Time.time)
        )
        {
            _observed.Injury = new("possibly-injured", "seen-impact", Time.time, .45f);
        }
    }
}
