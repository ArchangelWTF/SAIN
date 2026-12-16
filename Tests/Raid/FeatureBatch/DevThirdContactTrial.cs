using System;
using System.Linq;
using System.Reflection;
using EFT;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Keep the subject occupied by one known contact while another approaches from the opposite side.
internal sealed class DevThirdContactTrial
{
    private const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly FieldInfo chosen = typeof(SAINEnemyController).GetField("_chosenThreat", Methods);
    private int episode = -1;
    private bool farControl, closeEffect, choiceDone;
    private float next, nextPlace, nextChoice;

    internal void Tick(int index, GameWorld world, DevActors actors, Action<Player> protect,
        Action<string,string,object> record)
    {
        float now = Time.realtimeSinceStartup;
        if (episode != index)
        {
            episode = index;
            farControl = closeEffect = choiceDone = false;
            next = nextPlace = nextChoice = 0;
        }
        if (now < next) return;
        next = now + .25f;
        var subject = actors.Usec;
        var hostile = actors.Bear;
        protect(subject);
        protect(hostile);
        if (!SAINEnableClass.GetSAIN(subject.ProfileId,out var bot) ||
            !FactoryDoorTrial.HoldLotPair(world, subject, hostile, false)) return;
        var primary = bot.EnemyController.CheckAddEnemy(hostile);
        if (primary == null) return;
        var currentThreat = chosen?.GetValue(bot.EnemyController) as Enemy;
        var thirdActor = actors.DoorThird;
        if (thirdActor != null && bot.EnemyController.KnownEnemies.Count >= 2 && currentThreat != null)
            record("lot2-threat",subject.ProfileId,new { third=thirdActor.ProfileId,paired=hostile.ProfileId,
                selected=currentThreat.EnemyProfileId,goal=bot.GoalEnemy?.EnemyProfileId,
                enemies=bot.EnemyController.KnownEnemies.Select(e=>e.EnemyProfileId).ToArray(),
                active=Enemy.IsEnemyActive(currentThreat), known=currentThreat.EnemyKnown,
                source=currentThreat.KnownPlaces.LastKnownPlace?.PlaceType.ToString() });
        if (primary.LastKnownPosition == null) Lot35DoorScenarios.Cue(bot, hostile, SAINSoundType.FootStep);
        if (!choiceDone && primary.LastKnownPosition != null && !primary.IsVisible && now >= nextChoice)
        {
            nextChoice = now + 5;
            choiceDone = SampleRanking(bot, primary, record);
        }
        if (closeEffect || !actors.PollDoorActor(world,false,out _)) return;
        var third = actors.DoorThird;
        protect(third);
        var active = bot.GoalEnemy;
        if (active == null || active.LastKnownPosition == null) return;
        // Either hostile may become the focus. Probe the other real enemy.
        var secondary = active.EnemyProfileId == hostile.ProfileId ? third : hostile;
        if (secondary == null || secondary.ProfileId == active.EnemyProfileId ||
            (active.EnemyProfileId != hostile.ProfileId && active.EnemyProfileId != third.ProfileId)) return;
        var enemy = bot.EnemyController.CheckAddEnemy(secondary);
        if (enemy == null || enemy.IsCurrentEnemy) return;
        float desired = farControl ? 2f : 8f;
        Vector3 away = subject.Position - active.LastKnownPosition.Value;
        away.y = 0;
        if (away.sqrMagnitude < .04f) return;
        away.Normalize();
        float physical = Vector3.Distance(subject.Position, secondary.Position);
        float angle = Vector3.Angle(secondary.Position - subject.Position, -away);
        if (Mathf.Abs(physical - desired) > .65f || angle < 75)
        {
            if (now < nextPlace) return;
            nextPlace = now + .75f;
            foreach (float rotation in new[] {0f,30f,-30f,60f,-60f,90f,-90f})
            {
                var guess = subject.Position + Quaternion.Euler(0,rotation,0)*away*desired;
                if (!NavMesh.SamplePosition(guess,out var hit,1,NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y-subject.Position.y) > .65f ||
                    Mathf.Abs(Vector3.Distance(subject.Position,hit.position)-desired) > .5f) continue;
                secondary.Teleport(hit.position+Vector3.up*.03f);
                break;
            }
            return;
        }
        if (Mathf.Abs(enemy.RealDistance - physical) > .5f) return;
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.Look.VisionSpeed.CloseDetection;
        bool original = settings.Enabled;
        float off, on;
        try
        {
            settings.Enabled = false;
            off = EnemyGainSightClass.GetGainSightModifier(enemy);
            settings.Enabled = true;
            on = EnemyGainSightClass.GetGainSightModifier(enemy);
        }
        finally { settings.Enabled = original; }
        record("lot2-third-sight",subject.ProfileId,new {primary=active.EnemyProfileId,target=secondary.ProfileId,
            third=third.ProfileId, distance=enemy.RealDistance,physical,angle,off,on,current=enemy.IsCurrentEnemy,
            known=enemy.EnemyKnown,role=secondary.Profile.Info.Settings.Role.ToString()});
        if (enemy.RealDistance >= 6 && Mathf.Abs(on-off)<1e-7f) farControl = true;
        if (farControl && enemy.RealDistance < 3 && on < off-1e-6f) closeEffect = true;
    }

    // Replay the same native hidden-contact frame on isolated rankers. Nothing is written to the bot's selection.
    private static bool SampleRanking(BotComponent bot, Enemy enemy, Action<string,string,object> record)
    {
        var assembly = typeof(BotComponent).Assembly;
        const string prefix = "SAIN.SAINComponent.Classes.Decision.";
        var scoreType = assembly.GetType(prefix+"CombatUtilityScores",true);
        var rankingType = assembly.GetType(prefix+"CombatRanking",true);
        var pickerType = assembly.GetType(prefix+"CombatChoiceVariation",true);
        var hidden = scoreType.GetMethod("Hidden",BindingFlags.Static|BindingFlags.NonPublic);
        var preset = SAINPlugin.LoadedPreset.GlobalSettings.General;
        var decider = bot.Decision.EnemyDecisions;
        var person = bot.Info.Personality;
        var aggression = bot.Info.PersonalitySettings.General.GetContactTacticAggression(person);
        var capture = decider.GetType().GetMethod("CaptureCombatContact",Methods);
        var contact = capture.Invoke(decider,new object[]{enemy,bot.EnemyController.KnownEnemies,aggression});
        var rank = Activator.CreateInstance(rankingType,true);
        var item = rankingType.GetProperty("Item",Methods);
        var applyWeights = rankingType.GetMethod("ApplySettings",Methods);
        var vary = pickerType.GetMethod("Apply",Methods);
        void Rank()
        {
            hidden.Invoke(null,new object[]{rank,contact,aggression,0d,false});
            applyWeights.Invoke(rank,new object[]{preset,false});
        }
        Rank();
        int count = (int)rankingType.GetProperty("Count",Methods).GetValue(rank);
        if (count < 2) return false;
        string Option(int i) => item.GetValue(rank,new object[]{i}).ToString();
        string[] top = Enumerable.Range(0,Math.Min(3,count)).Select(Option).ToArray();
        var config = new GeneralSettings {UseDecisionVariety=true,HiddenChoiceIntensity=3f,AllowTacticalMistakes=false};
        string[] Sequence()
        {
            var picker = Activator.CreateInstance(pickerType,true);
            var picks = new string[16];
            for (int i=0;i<picks.Length;i++)
            {
                Rank();
                vary.Invoke(picker,new object[]{rank,bot.ProfileId,enemy.EnemyProfileId,person,config,false,(double)Time.time});
                picks[i] = Option(0);
            }
            return picks;
        }
        var varied = Sequence();
        var replay = Sequence();
        config.UseDecisionVariety=false;
        var stable = Sequence();
        config.AllowTacticalMistakes=true;
        config.TacticalMistakeChances[person]=1;
        var mistakes = Sequence();
        record("lot2-ranking",bot.ProfileId,new {target=enemy.EnemyProfileId,visible=enemy.IsVisible,top,varied,replay,stable,mistakes});
        return varied.Distinct().Count()>1;
    }
}
