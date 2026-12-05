using System;
using System.Collections.Generic;
using EFT;
using SAIN;
using SAIN.Interop;
using SAIN.Models.Structs;
using SAIN.Preset.Server;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevSquadActionTrial
{
    private int episode = -1;
    private float nextSample, nextCue;
    private bool sampledProfile;
    internal bool RecordingReady { get; private set; }

    internal void Tick(int index,GameWorld world,DevActors actors,Action<Player> protect,Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode=index;
            RecordingReady=false;
            sampledProfile=false;
            nextCue=nextSample=0;
        }
        float now=Time.time;
        if (now<nextSample || actors.Usec is not { } lead || actors.Bear is not { } opponent) return;
        nextSample=now+.25f;
        if (!sampledProfile)
        {
            var profile = ServerConfigClient.Tactics;
            var loaded = SAINPlugin.LoadedPreset;
            record("lot4-live-tactical-profile",lead.ProfileId,new { name=profile?.Name, difficulty=profile?.Base,
                native=loaded.Info.Name, applied=ReferenceEquals(loaded.GlobalSettings,GlobalSettingsClass.Instance),
                grenadeChance=loaded.GlobalSettings.General.GrenadeJudgmentChance });
            sampledProfile=true;
        }
        protect(lead); protect(opponent);
        opponent.AIData.BotOwner.ShootData.BlockFor(.6f);
        if (!actors.PollDoorActor(world,true,out _) || !actors.PollDoorActor(world,true,out _,secondAlly:true)) return;
        var wing=actors.DoorAlly;
        var rear=actors.DoorSecondAlly;
        if (wing==null || rear==null) return;
        protect(wing); protect(rear);
        if (!RecordingReady)
        {
            if (!DevContactSite.Arrange(lead,opponent,record,24f)) return;
            var side=Vector3.Cross(Vector3.up,(opponent.Position-lead.Position).normalized)*2f;
            if (!NavMesh.SamplePosition(lead.Position+side,out var left,.7f,NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(lead.Position-side,out var right,.7f,NavMesh.AllAreas)) return;
            wing.Teleport(left.position+Vector3.up*.03f);
            rear.Teleport(right.position+Vector3.up*.03f);
            if (!SAINEnableClass.GetSAIN(lead.ProfileId,out var leader) ||
                !SAINEnableClass.GetSAIN(wing.ProfileId,out var leftBot) ||
                !SAINEnableClass.GetSAIN(rear.ProfileId,out var rightBot)) return;
            leader.Info.SetPersonality(SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.GigaChad);
            leftBot.Info.SetPersonality(SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.Chad);
            rightBot.Info.SetPersonality(SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.Rat);
            RecordingReady=true;
        }
        var states=new List<object>();
        foreach (var actor in new[] {lead,wing,rear})
        {
            if (!SAINEnableClass.GetSAIN(actor.ProfileId,out var bot)) continue;
            var enemy=bot.EnemyController.CheckAddEnemy(opponent);
            if (enemy!=null && now>=nextCue)
                enemy.Hearing.SetHeard(new SAINHearingReport {position=opponent.Position,soundType=SAINSoundType.Surgery,
                    placeType=EEnemyPlaceType.Hearing,isDanger=true,shallReportToSquad=false},now);
            states.Add(new {id=actor.ProfileId,same=bot.Squad.Members.ContainsKey(lead.ProfileId),
                target=bot.GoalEnemy?.EnemyProfileId,age=bot.GoalEnemy?.TimeSinceLastKnownUpdated,
                distance=bot.GoalEnemy?.Path.PathLength,personality=bot.Info.Personality.ToString(),
                ammo=bot.Decision.SelfActionDecisions.AmmoRatio,self=bot.Decision.CurrentSelfDecision.ToString(),
                underFire=bot.BotOwner.Memory.IsUnderFire, injury=enemy?.Events.GetObservedOpponent().Injury.Value,
                decision=bot.Decision.CurrentSquadDecision.ToString(),action=bot.BotActivation.CurrentAction?.GetType().Name,
                caption=SAINExternal.GetActiveTacticalAction(actor.ProfileId)});
        }
        if (now>=nextCue) nextCue=now+3f;
        record("lot4-squad-actions",lead.ProfileId,new {enemy=opponent.ProfileId,members=states});
    }
}
