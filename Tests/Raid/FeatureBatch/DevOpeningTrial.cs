using System;
using System.Reflection;
using EFT;
using SAIN;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevOpeningTrial
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly MethodInfo readBonus = typeof(SAINEnemyController).GetMethod("GetEncounterHoldBonus", Instance);
    private static readonly FieldInfo sampledAngle = typeof(SAINEnemyController).GetField("sampledAngle", Instance);
    private static readonly PropertyInfo count = sampledAngle?.FieldType.GetProperty("Count", Instance);
    private static readonly FieldInfo opening = typeof(SAINEnemyController).GetField("lastOpening", Instance);
    private static readonly FieldInfo surface = opening?.FieldType.GetField("Surface", Instance);
    private static readonly FieldInfo side = opening?.FieldType.GetField("Side", Instance);
    private int episode = -1, ring, phase = -1;
    private Vector3 visible, hidden;
    private float next, started;
    private bool ready;

    internal void Tick(int index, GameWorld world, DevActors actors, Action<Player> protect, Action<string,string,object> record)
    {
        float now = Time.time;
        if (episode != index)
        {
            episode = index;
            ring = 0;
            phase = -1;
            next = 0;
            ready = false;
        }
        if (now < next) return;
        next = now + .15f;
        var subject = actors.Usec;
        var target = actors.Bear;
        protect(subject);
        protect(target);
        if (!FactoryDoorTrial.HoldLotPair(world, subject, target, false) ||
            !SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        if (!ready)
        {
            if (ring >= 10) return;
            ready = FindPair(subject, 3 + ring++ * 1.5f);
            if (!ready) return;
            started = now;
        }
        var controller = bot.EnemyController;
        var enemy = controller.CheckAddEnemy(target);
        if (enemy == null) return;
        int nextPhase = (int)((now - started) / 1.65f);
        bool show = nextPhase % 2 == 0;
        if (phase != nextPhase)
        {
            phase = nextPhase;
            target.Teleport((show ? visible : hidden) + Vector3.up * .03f);
        }
        bot.Steering.LookToPoint(visible + Vector3.up);
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.EncounterAngles;
        var track = sampledAngle?.GetValue(controller);
        var edge = opening?.GetValue(controller);
        var seen = enemy.KnownPlaces.LastSeenPlace;
        var eye = subject.PlayerBones.Head.position;
        record("lot2-opening", subject.ProfileId, new { target=target.ProfileId,phase,show,visible=enemy.IsVisible,
            goal=bot.GoalEnemy?.EnemyProfileId,personal=enemy.KnownPlaces.LatestIsPersonalSight,
            bonus=(float)readBonus.Invoke(controller,new object[]{enemy}),cap=settings.ScoreCap,
            required=settings.Appearances,near=(target.Position-(show ? visible : hidden)).sqrMagnitude < 1,
            registered=track == null ? null : count?.GetValue(track),
            surface=edge == null ? null : surface?.GetValue(edge), side=edge == null ? null : side?.GetValue(edge),
            seenOffset=seen == null ? (float?)null : Vector3.Distance(seen.Position,visible),
            gaze=seen == null ? (float?)null : Vector3.Angle(bot.PlayerComponent.CharacterController.CurrentControlLookDirection,
                seen.Position + Vector3.up - eye) });
    }

    private bool FindPair(Player subject, float distance)
    {
        Vector3 eye = subject.PlayerBones.Head.position;
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        for (int i = 0; i < 32; ++i)
        {
            Vector3 direction = Quaternion.Euler(0, i * 11.25f, 0) * Vector3.forward;
            Vector3 guess = subject.Position + direction * distance;
            if (!NavMesh.SamplePosition(guess,out var front,.75f,NavMesh.AllAreas) ||
                Mathf.Abs(front.position.y-subject.Position.y) > 1) continue;
            Vector3 centre = front.position + Vector3.up;
            if (Physics.Linecast(eye,centre,mask,QueryTriggerInteraction.Ignore)) continue;
            Vector3 side = Vector3.Cross(Vector3.up,direction);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if (!Physics.Linecast(eye,centre+sign*side,out var edge,mask,QueryTriggerInteraction.Ignore) ||
                    (edge.point-centre).sqrMagnitude > 6.25f || Mathf.Abs(edge.normal.y) > .5f) continue;
                if (!NavMesh.SamplePosition(front.position+sign*side*1.6f,out var back,.65f,NavMesh.AllAreas) ||
                    (back.position-front.position).sqrMagnitude < .5f ||
                    !Physics.Linecast(eye,back.position+Vector3.up*1.45f,mask,QueryTriggerInteraction.Ignore)) continue;
                visible = front.position;
                hidden = back.position;
                return true;
            }
        }
        return false;
    }
}
