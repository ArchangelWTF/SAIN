using System;
using System.Reflection;
using EFT;
using HarmonyLib;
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
    private static readonly FieldInfo sampledAngle = typeof(SAINEnemyController).GetField("_sampledAngle", Instance);
    private static readonly PropertyInfo count = sampledAngle?.FieldType.GetProperty("Count", Instance);
    private static readonly FieldInfo opening = typeof(SAINEnemyController).GetField("_lastOpening", Instance);
    private static readonly FieldInfo surface = opening?.FieldType.GetField("Surface", Instance);
    private static readonly FieldInfo side = opening?.FieldType.GetField("Side", Instance);
    private int episode = -1, ring, phase = -1;
    private Vector3 visible, hidden;
    private float next, phaseStarted, confirmedAt = -1;
    private bool ready;
    private bool siteAttempted;
    private GameObject panel;
    private readonly Harmony sightPatch=new("local.dev.portbaseline.quiet-opening");
    private static ShootData observerFire,targetFire;
    private static BotComponent watchingBot;
    private static Vector3 watchedOpening;
    private bool quiet;

    private static bool KeepOpeningQuiet(ShootData __instance,ref bool __result)
    {
        if (!ReferenceEquals(__instance,observerFire) && !ReferenceEquals(__instance,targetFire)) return true;
        __result=false;
        return false;
    }

    private static void WatchOpening(BotComponent bot,ref Vector3 targetDirection)
    {
        if (watchingBot==null || !ReferenceEquals(watchingBot,bot)) return;
        var direction=watchedOpening-bot.Transform.EyePosition;
        if (direction.sqrMagnitude>.01f) targetDirection=direction.normalized;
    }

    internal void Release()
    {
        if (quiet)
        {
            sightPatch.UnpatchSelf();
            observerFire=targetFire=null;
            watchingBot=null;
            quiet=false;
        }
        if (panel != null)
        {
            panel.SetActive(false);
            UnityEngine.Object.Destroy(panel);
            panel=null;
            Physics.SyncTransforms();
        }
        ready=false;
    }

    internal void Tick(int index, GameWorld world, DevActors actors, Action<Player> protect, Action<string,string,object> record,
        bool controlledPanel = true, bool releaseAfterSight = false)
    {
        float now = Time.time;
        if (episode != index)
        {
            Release();
            episode = index;
            ring = 0;
            phase = -1;
            next = 0;
            ready = false;
            siteAttempted = false;
        }
        if (now < next) return;
        next = now + .15f;
        var subject = actors.Usec;
        var target = actors.Bear;
        protect(subject);
        protect(target);
        if (!FactoryDoorTrial.HoldLotPair(world, subject, target, releaseAfterSight && phase>=1) ||
            !SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        if (!ready)
        {
            if (!siteAttempted)
            {
                siteAttempted=true;
                DevContactSite.Arrange(subject,target,record);
            }
            if (ring >= 10) return;
            float radius = 6 + ring++ * 1.2f;
            ready = releaseAfterSight && FindPair(subject,radius)
                || controlledPanel && FindTestOpening(world,subject,radius,releaseAfterSight)
                || !releaseAfterSight && FindPair(subject,radius);
            if (!ready) return;
            record("lot2-opening-setup",subject.ProfileId,new {target=target.ProfileId,controlledPanel=panel!=null,radius});
            confirmedAt = -1;
        }
        var controller = bot.EnemyController;
        var enemy = controller.CheckAddEnemy(target);
        if (enemy == null) return;
        if (controlledPanel && !releaseAfterSight && !quiet && SAINEnableClass.GetSAIN(target.ProfileId,out var other))
        {
            observerFire=bot.BotOwner.ShootData; targetFire=other.BotOwner.ShootData;
            watchingBot=bot;
            watchedOpening=visible+Vector3.up*1.35f;
            quiet=true;
            sightPatch.Patch(AccessTools.Method(typeof(ShootData),nameof(ShootData.Shoot)),
                prefix:new HarmonyMethod(typeof(DevOpeningTrial),nameof(KeepOpeningQuiet)));
            sightPatch.Patch(AccessTools.Method(bot.PlayerComponent.CharacterController.GetType(),"SetTargetLookDirection"),
                prefix:new HarmonyMethod(typeof(DevOpeningTrial),nameof(WatchOpening)));
            observerFire.EndShoot(); targetFire.EndShoot();
            record("lot2-controlled-input",subject.ProfileId,new {input="quiet-visual-contact",target=target.ProfileId,orientation="toward-opening"});
        }
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.EncounterAngles;
        bool confirmed = phase >= 0 && bot.GoalEnemy == enemy && enemy.IsVisible == (phase % 2 == 0)
            && (phase % 2 != 0 || enemy.KnownPlaces.LatestIsPersonalSight);
        if (!confirmed) confirmedAt = -1;
        else if (confirmedAt < 0) confirmedAt = now;
        float dwell = phase % 2 == 0 ? settings.SightConfirmation : releaseAfterSight ? 6.2f : settings.SightLoss;
        if (phase >= 0 && now-phaseStarted > (quiet ? 10f : 6f) && !confirmed)
        {
            record("lot2-opening-setup-retry",subject.ProfileId,new {target=target.ProfileId,phase,ring});
            Release();
            phase=-1;
            return;
        }
        if (phase < 0 || confirmedAt >= 0 && now - confirmedAt >= dwell + .6f)
        {
            phase++;
            phaseStarted = now;
            confirmedAt = -1;
            target.Teleport((phase % 2 == 0 ? visible : hidden) + Vector3.up * .03f);
            record("lot2-place",subject.ProfileId,new {target=target.ProfileId,phase,visibleSite=phase%2==0});
        }
        bool show = phase % 2 == 0;
        if (!releaseAfterSight || phase==0) bot.Steering.LookToPoint(visible + Vector3.up);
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

    private bool FindTestOpening(GameWorld world, Player subject, float radius, bool chase)
    {
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        int layer = DevBarrierLayer.Select(mask,new[]{LayerMask.NameToLayer("HighPolyCollider"),
            LayerMask.NameToLayer("LowPolyCollider"),LayerMask.NameToLayer("Default")});
        if (layer<0) return false;
        var eye=subject.PlayerBones.Head.position;
        for (int i=0;i<16;++i)
        {
            var forward=Quaternion.Euler(0,i*22.5f,0)*Vector3.forward;
            var side=Vector3.Cross(Vector3.up,forward);
            if (!NavMesh.SamplePosition(subject.Position+forward*radius,out var front,.6f,NavMesh.AllAreas)
                || !NavMesh.SamplePosition(front.position+side*1.55f,out var back,.45f,NavMesh.AllAreas)
                || Mathf.Abs(front.position.y-subject.Position.y)>.65f || Mathf.Abs(front.position.y-back.position.y)>.3f
                || Physics.Linecast(eye,front.position+Vector3.up,mask,QueryTriggerInteraction.Ignore)
                || Physics.Linecast(eye,back.position+Vector3.up,mask,QueryTriggerInteraction.Ignore)) continue;
            panel=new GameObject("DEV repeated-opening screen"){layer=layer};
            panel.transform.SetParent(world.transform,true);
            panel.transform.SetPositionAndRotation(front.position-forward*.9f+side*1.24f+Vector3.up*1.1f,
                Quaternion.LookRotation(forward,Vector3.up));
            panel.AddComponent<BoxCollider>().size=new Vector3(1.7f,2.4f,.12f);
            Physics.SyncTransforms();
            if (FullyHidden(eye,back.position,side,mask)
                && !Physics.Linecast(eye,front.position+Vector3.up,mask,QueryTriggerInteraction.Ignore)
                && Physics.Linecast(eye,front.position+Vector3.up+side,out var edge,mask,QueryTriggerInteraction.Ignore)
                && edge.collider.gameObject==panel)
            {
                if (chase)
                {
                    var barrier=panel.AddComponent<NavMeshObstacle>();
                    barrier.shape=NavMeshObstacleShape.Box;
                    barrier.size=panel.GetComponent<BoxCollider>().size;
                    barrier.carving=true;
                    barrier.carveOnlyStationary=false;
                }
                visible=front.position; hidden=back.position; return true;
            }
            Release();
        }
        return false;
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
                    !FullyHidden(eye,back.position,side,mask)) continue;
                visible = front.position;
                hidden = back.position;
                return true;
            }
        }
        return false;
    }

    private static bool FullyHidden(Vector3 eye, Vector3 feet, Vector3 side, int mask)
    {
        var chest = feet + Vector3.up * 1.25f;
        return Physics.Linecast(eye, feet + Vector3.up * 1.72f, mask, QueryTriggerInteraction.Ignore)
            && Physics.Linecast(eye, chest - side * .32f, mask, QueryTriggerInteraction.Ignore)
            && Physics.Linecast(eye, chest + side * .32f, mask, QueryTriggerInteraction.Ignore)
            && Physics.Linecast(eye, feet + Vector3.up * .55f, mask, QueryTriggerInteraction.Ignore);
    }
}
