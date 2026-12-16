using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;

namespace PortBaseline;

internal sealed class DevCloseManeuverChoices
{
    private static readonly Type Motor = typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.Tactics.ContactManeuvers",true);
    private static readonly BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly PropertyInfo Motion = typeof(BotComponent).GetProperty("ContactMotion",Instance);
    private static readonly FieldInfo StepState = Motor.GetField("_step",Instance);
    private static readonly FieldInfo PeekState = AccessTools.Field(Motor,"_peek");
    private Action restore;
    private GameObject screen;
    private static DevCloseManeuverChoices armed;
    private BotComponent subject;
    private readonly Harmony probe = new("local.dev.portbaseline.peek-origin");

    internal void SetUpPeek(BotComponent bot, Vector3 target, Action<string,string,object> record)
    {
        if (screen != null) return;
        var axis = Vector3.ProjectOnPlane(target-bot.Position,Vector3.up).normalized;
        if (axis.sqrMagnitude < .9f) return;
        int layer = LayerMask.NameToLayer("HighPolyCollider");
        int mask = LayersMaskController.HighPolyWithTerrainMask;
        if (layer < 0 || (mask & (1 << layer)) == 0) return;
        var side = Vector3.Cross(Vector3.up,axis);
        screen = new GameObject("DEV M03 sight screen") {layer=layer};
        screen.transform.SetPositionAndRotation(bot.Position+axis*2f+side*1.1f+Vector3.up*1.15f,
            Quaternion.LookRotation(axis));
        screen.AddComponent<BoxCollider>().size=new Vector3(1.35f,2.4f,.12f);
        subject=bot;
        armed=this;
        probe.Patch(AccessTools.Method(typeof(CornerPeek),nameof(CornerPeek.SettleOrigin)),
            postfix:new HarmonyMethod(typeof(DevCloseManeuverChoices),nameof(PlaceAtSettledOrigin)));
        Physics.SyncTransforms();
        record("lot2-peek-screen",bot.ProfileId,new {screen=screen.GetInstanceID()});
    }

    // The setup pair can move before the native maneuver starts. Anchor the screen once
    // when SAIN settles its own origin; every ray and every move afterwards remains native.
    private static void PlaceAtSettledOrigin(CornerPeek __instance,bool __result)
    {
        var trial=armed;
        if (!__result || trial?.screen==null || trial.subject==null) return;
        var motion = Motion.GetValue(trial.subject);
        if (motion == null || !ReferenceEquals(__instance, PeekState.GetValue(motion))) return;
        var p=__instance.Exposed;
        var k=__instance.Known;
        var axis=new Vector3((float)(k.X-p.X),0,(float)(k.Z-p.Z)).normalized;
        if (axis.sqrMagnitude<.9f) return;
        var position=new Vector3((float)p.X,(float)p.Y,(float)p.Z);
        trial.screen.transform.SetPositionAndRotation(position+axis*2f+Vector3.Cross(Vector3.up,axis)*1.1f+Vector3.up*1.15f,
            Quaternion.LookRotation(axis));
        Physics.SyncTransforms();
    }

    internal static int? StepEpisode(BotComponent bot)
    {
        var motor = Motion?.GetValue(bot);
        return motor == null ? null : (StepState?.GetValue(motor) as CombatStep)?.Trace?.Episode;
    }

    internal void Begin(string variant)
    {
        if (variant is not ("fire-pause-pair" or "peek-step-pair")) return;
        var steps = (CombatStepConfig)Motor.GetField("_stepConfig",Static).GetValue(null);
        var pauses = (FirePauseConfig)Motor.GetField("_pauseConfig",Static).GetValue(null);
        var peeks = (CornerPeekConfig)Motor.GetField("_peekConfig",Static).GetValue(null);
        var original=steps.Chances;
        var saved=(pauses.Chance,peeks.Chance);
        restore=()=>{steps.Chances=original;(pauses.Chance,peeks.Chance)=saved;};
        var directed=new Dictionary<string,double>(original.Comparer);
        foreach (var key in original.Keys) directed[key]=100;
        steps.Chances=directed;
        pauses.Chance=variant=="fire-pause-pair" ? 100 : 0;
        peeks.Chance=variant=="peek-step-pair" ? 100 : 0;
    }

    internal void Release()
    {
        if (ReferenceEquals(armed,this)) { armed=null; probe.UnpatchSelf(); }
        subject=null;
        if (screen != null) { screen.SetActive(false); UnityEngine.Object.Destroy(screen); screen=null; }
        restore?.Invoke();
        restore=null;
    }
}
