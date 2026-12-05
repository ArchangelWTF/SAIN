using System;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.SAINComponent.Classes.Info;
using SAIN.Preset.Shared.Enums;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevSquadCrossingTrial
{
    private int episode = -1;
    private int stage;
    private float since, next;
    private bool arranged;
    private PlayerComponent shooter;
    private int rounds, initialRounds;
    private bool sawBlock;
    private float alignedSince = -1;
    internal bool RecordingReady { get; private set; }

    private BotComponent source;
    private Action<string,string,object> recorder;
    private string mateId, targetId;
    private int blockedShots;

    private void CountShot(WeaponInfo weapon, Vector3 force)
    {
        rounds++;
        if (source == null || recorder == null) return;
        bool blocked = !source.FriendlyFire.ClearShot;
        if (stage == 1 && blocked && alignedSince >= 0 && Time.time - alignedSince > .15f) blockedShots++;
        recorder("lot4-squad-shot", source.ProfileId, new { stage, mate = mateId, target = targetId,
            rounds, blocked, blockedShots, blockedFor = alignedSince < 0 ? 0f : Time.time - alignedSince });
    }

    private void Observe(PlayerComponent nextShooter)
    {
        if (shooter != null) shooter.OnShoot -= CountShot;
        shooter = nextShooter;
        if (shooter != null) shooter.OnShoot += CountShot;
    }

    internal void Tick(int index, string variant, GameWorld world, DevActors actors, Action<Player> protect,
        Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            Observe(null);
            rounds = initialRounds = 0;
            sawBlock = false;
            blockedShots = 0;
            source = null;
            recorder = null;
            alignedSince = -1;
            stage = 0;
            arranged = RecordingReady = false;
            next = 0;
        }
        var actor = actors.Usec;
        var enemy = actors.Bear;
        if (stage == 4 || Time.time < next || actor == null || enemy == null ||
            !SAINEnableClass.GetSAIN(actor.ProfileId, out var bot)) return;
        next = Time.time + .12f;
        if (variant == "timed-inventory")
        {
            var items = actor.Inventory.GetPlayerItems(EPlayerItems.Equipment).OfType<ThrowWeap>().ToArray();
            var decider = bot.Grenade.GrenadeThrowDecider;
            var select = AccessTools.Method(decider.GetType(), "PreferredTimedGrenade");
            foreach (var request in new[] { (12f, false), (35f, true), (35f, false) })
            {
                var pick = (ThrowWeap)select.Invoke(decider, new object[] {request.Item1, request.Item2});
                record("lot4-timer", actor.ProfileId, new { distance = request.Item1, roof = request.Item2,
                    actualEnvironment = actor.Environment.ToString(), selected = pick?.Id.ToString(),
                    inventory = items.Select(item => new { id = item.Id.ToString(), template = item.TemplateId.ToString(),
                        seconds = item.GetExplDelay, contact = item.MinTimeToContactExplode, kind = item.ThrowType.ToString() }).ToArray() });
            }
            RecordingReady = true;
            stage = 4;
            return;
        }
        if (!FactoryDoorTrial.HoldLotPair(world, actor, enemy, true) ||
            !actors.PollDoorActor(world, true, out _) || actors.DoorAlly is not { } mate ||
            !bot.Squad.Members.ContainsKey(mate.ProfileId)) return;
        protect(actor);
        protect(mate);
        protect(enemy);
        if (!arranged)
        {
            arranged = DevContactSite.Arrange(actor, enemy, record);
            return;
        }
        var axis = enemy.Position - actor.Position;
        axis.y = 0;
        if (axis.sqrMagnitude < 4) return;
        var midpoint = (actor.Position + enemy.Position) * .5f;
        var side = Vector3.Cross(Vector3.up, axis.normalized);
        var goal = stage == 1 ? midpoint : midpoint + side * 2f;
        if (!NavMesh.SamplePosition(goal, out var floor, .8f, NavMesh.AllAreas)) return;
        if (Vector3.Distance(mate.Position, floor.position) > .3f) mate.Teleport(floor.position + Vector3.up * .03f);
        mate.AIData.BotOwner.ShootData.BlockFor(.5f);
        enemy.AIData.BotOwner.ShootData.BlockFor(.5f);
        bot.EnemyController.CheckAddEnemy(enemy);
        bot.Steering.LookToPoint(enemy.Position + Vector3.up);
        if (stage == 0 && !RecordingReady)
        {
            source = bot;
            recorder = record;
            mateId = mate.ProfileId;
            targetId = enemy.ProfileId;
            Observe(bot.PlayerComponent);
            since = Time.time;
            RecordingReady = true;
        }
        bool clear = bot.FriendlyFire.ClearShot;
        if (stage == 1 && clear) alignedSince = -1;
        if (stage == 1 && !clear && alignedSince < 0)
        {
            sawBlock = true;
            alignedSince = Time.time;
            initialRounds = rounds;
        }
        record("lot4-squad-line", actor.ProfileId, new { stage, mate = mate.ProfileId, target = enemy.ProfileId,
            clear, rounds, initialRounds, sawBlock, blockedShots, elapsedSinceBlock = alignedSince < 0 ? 0f : Time.time - alignedSince,
            shooting = actor.AIData.BotOwner.ShootData.Shooting,
            sameSquad = bot.Squad.Members.ContainsKey(mate.ProfileId), offset = Vector3.Distance(mate.Position, midpoint) });
        bool complete = stage == 1 ? sawBlock && !clear && Time.time - alignedSince >= 1.5f
                                      && rounds == initialRounds : clear && rounds > initialRounds;
        if (Time.time - since >= 2f && complete)
        {
            since = Time.time;
            initialRounds = rounds;
            if (++stage == 3)
            {
                Observe(null);
                stage = 4;
            }
        }
    }
}
