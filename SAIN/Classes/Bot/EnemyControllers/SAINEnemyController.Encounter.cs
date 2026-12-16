using System.Collections.Generic;
using System.Diagnostics;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using V3 = System.Numerics.Vector3;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public partial class SAINEnemyController
{
    private sealed class AngleTrack(Enemy enemy)
    {
        internal readonly Enemy Enemy = enemy;
        internal readonly EncounterAngle Angle = new();
        internal readonly float Created = Time.time;
    }

    private List<AngleTrack> angleTracks;
    private static readonly DoorTransitBudget angleProbes = new();
    private float nextAngleSample;
    private float lastProbe = -100;
    private float lastAngle = -100;
    private Enemy sampledEnemy;
    private Enemy probedEnemy;
    private EncounterAngle sampledAngle;
    private Vector3 probeEye;
    private Vector3 probeSeen;
    private OpeningEvidence lastOpening;
    private float holdBonus;

    private void SampleEncounterAngle(float now)
    {
        if (now < nextAngleSample)
        {
            return;
        }
        nextAngleSample = now + .09f;
        sampledEnemy = null;
        sampledAngle = null;
        holdBonus = 0;
        var enemy = Bot.GoalEnemy;
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.EncounterAngles;
        float life = SAINPlugin.LoadedPreset.GlobalSettings.Mind.TacticalContactLifetime;
        if (
            settings?.Enabled != true
            || enemy == null
            || KnownEnemies.Count > 32
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            angleTracks?.Clear();
            return;
        }

        AngleTrack track = null;
        if (angleTracks != null)
        {
            for (int i = angleTracks.Count - 1; i >= 0; --i)
            {
                var existing = angleTracks[i];
                if (
                    !KnownEnemies.Contains(existing.Enemy)
                    || existing.Enemy.TimeSinceLastKnownUpdated >= life
                    || now - Mathf.Max(existing.Created, existing.Angle.LastSeen) >= settings.Retention
                )
                {
                    angleTracks.RemoveAt(i);
                }
                else if (ReferenceEquals(enemy, existing.Enemy))
                {
                    track = existing;
                }
            }
        }
        var seen = enemy.KnownPlaces.LastSeenPlace;
        if (
            enemy.IsZombie
            || !enemy.EnemyKnown
            || !KnownEnemies.Contains(enemy)
            || seen == null
            || !(enemy.TimeSinceLastKnownUpdated >= 0 && enemy.TimeSinceLastKnownUpdated < life)
        )
        {
            if (track != null)
            {
                angleTracks.Remove(track);
            }
            return;
        }
        if (track == null)
        {
            if (!enemy.IsVisible || angleTracks?.Count >= 8)
            {
                return;
            }
            track = new AngleTrack(enemy);
            (angleTracks ??= new(8)).Add(track);
        }
        Vector3 eye = Bot.Player.PlayerBones.Head.position;
        var observer = Coordinates(Bot.Position);
        var contact = Coordinates(seen.Position);
        var probe = track.Angle.OpeningProbePoint(enemy.IsVisible, observer, contact, settings);
        var probePoint = new Vector3(probe.X, probe.Y, probe.Z);
        bool watching =
            Vector3.Angle(Bot.PlayerComponent.CharacterController.CurrentControlLookDirection, probePoint + Vector3.up - eye) <= 60;
        var opening = watching ? ProbeOpening(enemy, eye, probePoint, now) : default;
        track.Angle.Sample(now, enemy.IsVisible, enemy.KnownPlaces.LatestIsPersonalSight, watching, observer, contact, opening, settings);
        sampledEnemy = enemy;
        sampledAngle = track.Angle;
        lastAngle = now;
        holdBonus = track.Angle.Bonus;
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "E03") == true)
        {
            journal.Detail(
                Bot,
                "E03",
                "encounter-angle",
                new
                {
                    watching,
                    visible = enemy.IsVisible,
                    personallySeen = enemy.KnownPlaces.LatestIsPersonalSight,
                    appearances = track.Angle.Count,
                    lastSeen = track.Angle.LastSeen,
                    holdBonus,
                    opening.Surface,
                    opening.Side,
                },
                enemy.EnemyProfileId
            );
        }
    }

    internal float GetEncounterHoldBonus(Enemy enemy)
    {
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.EncounterAngles;
        if (
            holdBonus <= 0
            || !ReferenceEquals(sampledEnemy, enemy)
            || enemy.IsVisible
            || Time.time - lastAngle > .2f
            || settings?.Enabled != true
        )
        {
            return 0;
        }
        var seen = enemy.KnownPlaces.LastSeenPlace;
        if (
            !enemy.KnownPlaces.LatestIsPersonalSight
            || !sampledAngle.MatchesContact(Coordinates(Bot.Position), Coordinates(seen.Position), settings)
        )
        {
            return 0;
        }
        return holdBonus;
    }

    private OpeningEvidence ProbeOpening(Enemy enemy, Vector3 eye, Vector3 seen, float now)
    {
        bool changed =
            !ReferenceEquals(probedEnemy, enemy) || (eye - probeEye).sqrMagnitude > .0625f || (seen - probeSeen).sqrMagnitude > .0625f;
        if (changed)
        {
            lastOpening = default;
        }
        if ((changed || now - lastProbe >= .25f) && angleProbes.TryBegin(Time.timeAsDouble, Bot.GetInstanceID()))
        {
            long start = Stopwatch.GetTimestamp();
            try
            {
                probedEnemy = enemy;
                probeEye = eye;
                probeSeen = seen;
                lastProbe = now;
                lastOpening = FindOpening(eye, seen + Vector3.up);
            }
            finally
            {
                angleProbes.Charge(Stopwatch.GetTimestamp() - start);
            }
        }
        return now - lastProbe <= .3f ? lastOpening : default;
    }

    private static OpeningEvidence FindOpening(Vector3 eye, Vector3 center)
    {
        Vector3 forward = center - eye;
        forward.y = 0;
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        if (forward.sqrMagnitude < 1 || Physics.Linecast(eye, center, mask, QueryTriggerInteraction.Ignore))
        {
            return default;
        }
        Vector3 sideOffset = Vector3.Cross(Vector3.up, forward.normalized);
        for (int side = -1; side <= 1; side += 2)
        {
            if (
                Physics.Linecast(eye, center + sideOffset * side, out var hit, mask, QueryTriggerInteraction.Ignore)
                && hit.collider != null
                && (hit.point - center).sqrMagnitude <= 6.25f
                && Mathf.Abs(hit.normal.y) <= .5f
            )
            {
                return new OpeningEvidence(hit.collider.GetInstanceID(), side, Coordinates(hit.point), Coordinates(hit.normal));
            }
        }
        return default;
    }

    private static V3 Coordinates(Vector3 point)
    {
        return new(point.x, point.y, point.z);
    }
}
