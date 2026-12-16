using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// DEV only. Select the parent action for one identified pair. SAIN still owns vision,
// path planning, style selection, aiming, movement and every firing request.
internal sealed class DevCornerActionInput
{
    private const string Id = "local.dev.portbaseline.corner-parent";
    private static readonly MethodInfo Select = AccessTools.Method(typeof(BotDecisionManager), "SetDecisions");
    private static DevCornerActionInput active;
    private readonly Harmony patch = new(Id);
    private BotDecisionManager manager;
    private string target;
    private ECombatDecision parent;
    private Action restore;
    private BotComponent directedSubject;
    private bool measureCorner;
    private static readonly Type Motor = typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.Tactics.ContactManeuvers",true);
    private static readonly PropertyInfo Motion = AccessTools.Property(typeof(BotComponent),"ContactMotion");
    private float nextSample;
    internal bool HoldRequested { get; private set; }
    internal static bool Supports(string variant) => variant is "chase-corner" or "hold-corner" or "prefire-corner";

    // Let late native actions trigger the clip, then keep the scene alive while the recorder drains.
    internal static float? ActionClipSeconds(string variant, bool holding, bool lowered) => variant switch
    {
        "hold-corner" => holding ? 8f : 0f,
        "travel-pair" => lowered ? 24f : 0f,
        _ => null
    };

    internal void Arm(BotComponent bot, string opponent, string variant, Action<string,string,object> record)
    {
        if (manager != null) { if (measureCorner) Measure(bot,record); return; }
        measureCorner=variant!="feint-on-foot";
        manager = bot.Decision.DecisionManager;
        target = opponent;
        parent = variant switch {
            "hold-corner" or "feint-on-foot" => ECombatDecision.Freeze,
            "peek-step-pair" or "fire-pause-pair" => ECombatDecision.DogFight,
            "weave-course" => ECombatDecision.SeekCover,
            _ => ECombatDecision.RushEnemy
        };
        try
        {
            patch.Patch(Select,prefix:new HarmonyMethod(typeof(DevCornerActionInput), nameof(ChooseParent)));
            if (variant == "weave-course")
            {
                // In an open field a failed cover search starts DogFightMove and cancels
                // the course every frame. Reserve only the marked actor's destination.
                directedSubject = bot;
                patch.Patch(AccessTools.Method(bot.Cover.GetType(), "UpdateNativeCover"),
                    prefix:new HarmonyMethod(typeof(DevCornerActionInput), nameof(KeepCourseDestination)));
                record("lot2-controlled-input",bot.ProfileId,new {input="straight-retreat-destination",target});
            }
            if (variant == "prefire-corner")
            {
                directedSubject = bot;
                patch.Patch(AccessTools.Method(typeof(CornerChase),nameof(CornerChase.Begin)),
                    prefix:new HarmonyMethod(typeof(DevCornerActionInput),nameof(SelectFirstWeightedStyle)));
                record("lot2-controlled-input",bot.ProfileId,new {input="first-weighted-style",target});
            }
            bool directedChase=variant is "chase-corner" or "prefire-corner";
            if (directedChase)
            {
                var config = (CornerChaseConfig)AccessTools.Field(Motor,"_chaseConfig").GetValue(null);
                var saved = config.Chances;
                var directed = new Dictionary<string,double>(saved.Comparer);
                foreach (var key in saved.Keys) directed[key]=100;
                restore = () => config.Chances=saved;
                config.Chances=directed;
            }
            active=this;
            record("lot2-controlled-input",bot.ProfileId,new {input="parent-action",target,action=parent.ToString(),chaseChance=directedChase?(int?)100:null});
        }
        catch { Release(); throw; }
    }

    private void Measure(BotComponent bot, Action<string,string,object> record)
    {
        if (Time.time<nextSample) return;
        nextSample=Time.time+.2f;
        var enemy=bot.GoalEnemy;
        var motion=Motion.GetValue(bot);
        if (enemy?.EnemyProfileId!=target || motion==null) return;
        if (parent==ECombatDecision.DogFight)
        {
            var step=((CombatStep)AccessTools.Field(Motor,"_step").GetValue(motion)).Trace;
            var peek=((CornerPeek)AccessTools.Field(Motor,"_peek").GetValue(motion)).Trace;
            var pause=((FirePause)AccessTools.Field(Motor,"_pause").GetValue(motion)).Trace;
            record("lot2-close-motion",bot.ProfileId,new {target,action=bot.CurrentAction?.GetType().Name,
                seen=enemy.Seen,visible=enemy.IsVisible,step=step?.Episode,stepReason=step?.Reason,
                steps=step?.CompletedSteps,peek=peek?.State,peekReason=peek?.Reason,peekStep=peek?.Episode,
                pause=pause?.State,pauseReason=pause?.Reason,shots=pause?.StationaryShots});
            return;
        }
        var chase=((CornerChase)AccessTools.Field(Motor,"_chase").GetValue(motion)).Trace;
        var hold=((HoldAngle)AccessTools.Field(Motor,"_hold").GetValue(motion)).Trace;
        var prefire=((CornerPrefire)AccessTools.Field(Motor,"_prefire").GetValue(motion)).Trace;
        if (parent==ECombatDecision.Freeze && hold?.Target==target && (hold.MoveRequested || hold.PoseRequested))
            HoldRequested=true;
        var route=(NavMeshPath)AccessTools.Field(Motor,"_chaseRoute").GetValue(motion);
        var path=bot.Mover.ActivePath;
        static float[] Point(Vector3 v) => new[]{v.x,v.y,v.z};
        record("lot2-corner-action",bot.ProfileId,new {target,action=bot.CurrentAction?.GetType().Name,
            visible=enemy.IsVisible,los=enemy.InLineOfSight,seen=enemy.Seen,sightAge=enemy.TimeSinceSeen,
            visibleCorner=enemy.VisiblePathPoint.HasValue,position=Point(bot.Position),
            chaseTarget=chase?.Target,chaseEpisode=chase?.Episode,chaseState=chase?.State,
            chaseReason=chase?.Reason,chaseStyle=chase?.Style,requests=chase?.Requests,
            prefireState=prefire?.State,prefireReason=prefire?.Reason,prefireShots=prefire?.ActualShots,
            prefireParent=prefire?.ParentEpisode,prefireDistance=prefire?.CornerDistance,
            owned=route!=null && path!=null && ReferenceEquals(path.NavMeshPath,route) && path.Moving,
            holdTarget=hold?.Target,holdEpisode=hold?.Episode,step=hold?.MoveRequested,
            poseRequested=hold?.PoseRequested,pose=bot.Player.PoseLevel,
            holdGoal=hold==null?null:new[]{hold.X,hold.Y,hold.Z},destination=path==null?null:Point(path.Destination)});
    }

    private static void ChooseParent(BotDecisionManager __instance, ref ECombatDecision solo, ESquadDecision squad, ESelfActionType self, Enemy enemy)
    {
        var trial=active;
        if (trial!=null && ReferenceEquals(__instance,trial.manager) && enemy?.EnemyProfileId==trial.target
            && self==ESelfActionType.None && squad==ESquadDecision.None) solo=trial.parent;
    }

    private static bool KeepCourseDestination(object __instance, Enemy enemy)
    {
        var trial = active;
        return trial?.directedSubject == null || !ReferenceEquals(__instance, trial.directedSubject.Cover)
            || enemy?.EnemyProfileId != trial.target;
    }

    private static void SelectFirstWeightedStyle(CornerChase __instance, CornerChaseFrame f, ref double styleRoll)
    {
        var trial = active;
        if (trial?.directedSubject != null && f.Combat.Target == trial.target &&
            Motion.GetValue(trial.directedSubject) is {} motion &&
            ReferenceEquals(AccessTools.Field(Motor,"_chase").GetValue(motion), __instance))
            styleRoll=0;
    }

    internal void Release()
    {
        if (manager==null) return;
        active=null;
        directedSubject=null;
        HoldRequested=false;
        try { restore?.Invoke(); }
        finally { manager=null; restore=null; patch.UnpatchSelf(); }
    }
}
