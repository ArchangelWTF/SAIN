using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace PortBaseline;

internal sealed class DevAllyLossTrial
{
    private int episode = -1;
    private float next, nextPlace;
    private string victim;
    private readonly Harmony patch=new("local.dev.portbaseline.witnessed-loss");
    private static DevAllyLossTrial active;
    private object subjectDecisions;
    private bool usedRoll;
    private static readonly FieldInfo Withdrawal = AccessTools.Field(
        typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.Decision.EnemyDecisionClass",true),"withdrawal");
    private static readonly PropertyInfo Reason = AccessTools.Property(Withdrawal.FieldType,"Reason");
    private static readonly FieldInfo Rolled = AccessTools.Field(Withdrawal.FieldType,"_rolled");

    internal void Tick(int index,GameWorld world,DevActors actors,Action<Player> protect,Action<string,string,object> record,
        bool identified=false)
    {
        if (episode != index) { episode=index; victim=null; next=nextPlace=0; }
        float now=Time.time;
        if (now<next) return;
        next=now+.25f;
        var subject=actors.Usec;
        var target=actors.Bear;
        if (subject == null || target == null || !SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        protect(subject); protect(target);
        if (!FactoryDoorTrial.HoldOnlyLotOpponent(world,subject,target)) return;
        var enemy=bot.EnemyController.CheckAddEnemy(target);
        if (enemy==null) return;
        if (enemy.LastKnownPosition==null) Lot35DoorScenarios.Cue(bot,target,SAINSoundType.FootStep);
        var state=Withdrawal.GetValue(bot.Decision.EnemyDecisions);
        if (victim!=null)
        {
            record("lot2-ally-loss",subject.ProfileId,new {victim,target=target.ProfileId,reason=Reason.GetValue(state),
                dead=actors.DoorAlly?.ProfileId==victim && actors.DoorAlly.HealthController?.IsAlive==false,
                rolled=Rolled.GetValue(state)?.ToString(),directedDraw=usedRoll,action=bot.CurrentAction?.GetType().Name,
                goal=bot.GoalEnemy?.EnemyProfileId,position=new[]{bot.Position.x,bot.Position.y,bot.Position.z}});
            return;
        }
        if (!actors.PollDoorActor(world,true,out _) || bot.GoalEnemy!=enemy || !enemy.EnemyKnown) return;
        var ally=actors.DoorAlly;
        if (ally==null || !ally.IsAI || ally==world.MainPlayer || ally==subject || ally==target ||
            ally.HealthController?.IsAlive!=true || ally.ActiveHealthController==null ||
            !ReferenceEquals(world.GetAlivePlayerByProfileID(ally.ProfileId),ally) ||
            bot.Squad?.Members?.ContainsKey(ally.ProfileId)!=true) return;
        var eye=bot.Transform.EyePosition;
        var chest=ally.Position+Vector3.up*.9f;
        bool seen=(chest-eye).sqrMagnitude<225f && Vector3.Dot(subject.LookDirection,(chest-eye).normalized)>.65f &&
            !Physics.Linecast(eye,chest,LayersMaskController.HighPolyWithTerrainMask);
        if (identified && !enemy.IsVisible)
        {
            if (now >= nextPlace)
            {
                nextPlace=now+3;
                DevPerceptionAndDecisionTrial.Place(target,subject,false,8f,record);
            }
            bot.Steering.LookToPoint(target.Position+Vector3.up);
            return;
        }
        if (!seen)
        {
            if (now>=nextPlace)
            {
                nextPlace=now+3;
                DevPerceptionAndDecisionTrial.Place(ally,subject,false,5,record);
            }
            bot.Steering.LookToPoint(ally.Position+Vector3.up);
            return;
        }
        if (identified && (target.HandsController is not Player.FirearmController ||
            !SAINEnableClass.GetSAIN(ally.ProfileId,out var victimBot) ||
            !A15Trial.DispatchDamage(world,ally,target,victimBot).StartsWith("ok "))) return;
        victim=ally.ProfileId;
        subjectDecisions=bot.Decision.EnemyDecisions;
        patch.Patch(AccessTools.Method(subjectDecisions.GetType(),"TryAvoidFight"),
            transpiler:new HarmonyMethod(typeof(DevAllyLossTrial),nameof(SelectLossDraw)));
        active=this;
        usedRoll=false;
        record("lot2-controlled-input",subject.ProfileId,new {input="witnessed-dev-squadmate-loss",target=target.ProfileId,victim,identified});
        ally.ActiveHealthController.Kill(EDamageType.Undefined);
    }

    // Select the probability draw only. The native witness, chance, danger and cover gates still apply.
    private static IEnumerable<CodeInstruction> SelectLossDraw(IEnumerable<CodeInstruction> source)
    {
        var codes=source.ToList();
        var chance=AccessTools.Method(Withdrawal.FieldType,"Chance");
        var value=AccessTools.PropertyGetter(typeof(UnityEngine.Random),"value");
        int decision=codes.FindIndex(i=>i.Calls(chance));
        int draw=decision<0 ? -1 : codes.FindLastIndex(decision,i=>i.Calls(value));
        if (draw<0) throw new InvalidOperationException("Native withdrawal draw missing");
        for (int i=0;i<codes.Count;i++)
        {
            if (i!=draw) { yield return codes[i]; continue; }
            yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(codes[i]).MoveBlocksFrom(codes[i]);
            yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(DevAllyLossTrial),nameof(DrawForSubject)));
        }
    }

    private static float DrawForSubject(object decisions)
    {
        var trial=active;
        float natural=UnityEngine.Random.value;
        if (trial==null || trial.usedRoll || !ReferenceEquals(decisions,trial.subjectDecisions)) return natural;
        var state=Withdrawal.GetValue(decisions);
        if (!(Rolled.GetValue(state)?.ToString()??"").Contains("LastAlly")) return natural;
        trial.usedRoll=true;
        return 0f;
    }

    internal void Release()
    {
        if (active!=this) return;
        active=null;
        patch.UnpatchSelf();
        subjectDecisions=null;
    }
}
