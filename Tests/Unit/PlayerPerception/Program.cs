// Run from this directory with dotnet run -c Release
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Components.Helpers;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

CheckEnemyTransitions();
CheckHandsSounds();
CheckPlayerPairLifetime();
CheckEyePosition();
Console.WriteLine("Passed enemy membership, hands sounds, lazy line-of-sight lifetime and eye position checks.");

static void CheckEyePosition()
{
    var tracking = new SAIN.Classes.PlayerTransformClass();
    var player = new Player();
    void Expect(float height)
    {
        tracking.ManualUpdate(player, true);
        if (tracking.EyePosition.y != height)
            throw new Exception($"Expected eye height {height}, got {tracking.EyePosition.y}.");
    }

    var parts = player.PlayerBones.BodyPartCollidersDictionary;
    var eyes = parts[EBodyPartColliderType.Eyes];
    eyes.Center.y = 1.7f;
    Expect(1.7f);
    eyes.Center.y = 1.1f;
    Expect(1.1f);
    eyes.Destroyed = true;
    player.PlayerBones.Head.position.y = 1.5f;
    Expect(1.5f);
    parts.Remove(EBodyPartColliderType.Eyes);
    parts[EBodyPartColliderType.HeadCommon] = new() { Center = new() { y = 1.6f } };
    Expect(1.6f);
    parts[EBodyPartColliderType.Eyes] = new() { Center = new() { y = 1.8f } };
    Expect(1.8f);
    player.PlayerBones = new();
    player.PlayerBones.BodyPartCollidersDictionary[EBodyPartColliderType.Eyes].Center.y = 1.2f;
    Expect(1.2f);
}

static void CheckEnemyTransitions()
{
    var list = new EnemyList("known");
    List<bool> membership = [], humans = [];
    list.OnListEmptyOrGetFirst += (present, _) => membership.Add(present);
    list.OnListEmptyOrGetFirstHuman += (present, _) => humans.Add(present);

    var human = new Enemy();
    var bot = new Enemy { IsAI = true };
    list.AddEnemy(null);
    list.AddOrRemoveEnemy(true, bot);
    list.AddOrRemoveEnemy(true, bot);
    list.AddEnemy(human);
    list.AddEnemy(human);
    list.RemoveEnemy(new Enemy());
    if ((list.Count, list.Humans, list.Bots) != (2, 1, 1))
        throw new Exception("Repeated or unrelated notifications changed enemy counts.");

    list.RemoveEnemy(human);
    list.RemoveEnemy(human);
    if (list.Count != 1 || !membership.SequenceEqual([true]) || !humans.SequenceEqual([true, false]))
        throw new Exception("Losing the only human should leave one bot.");

    list.RemoveEnemy(bot);
    if ((list.Count, list.Humans, list.Bots) != (0, 0, 0) || !membership.SequenceEqual([true, false]))
        throw new Exception("Enemy list did not return to empty exactly once.");
}

static void CheckHandsSounds()
{
    var player = new Player();
    var sounds = BotManagerComponent.Instance.BotHearing.Played;
    SAINSoundTypeHandler.AISoundFileChecker("Draw", player);
    player.HandsController = new();
    SAINSoundTypeHandler.AISoundFileChecker("Reload", player);
    player.HandsController.Item = new ThrowWeap();
    SAINSoundTypeHandler.AISoundFileChecker("Other", player);
    if (sounds.Count != 0)
        throw new Exception("Missing hands, empty hands or unknown grenade animation emitted a sound.");

    SAINSoundTypeHandler.AISoundFileChecker("Pin", player);
    SAINSoundTypeHandler.AISoundFileChecker("Draw", player);
    player.HandsController.Item = new Meds();
    SAINSoundTypeHandler.AISoundFileChecker("Inject", player);
    player.HandsController.Item = new object();
    Time.time = 10;
    SAINSoundTypeHandler.AISoundFileChecker("Reload", player);
    GameWorldComponent.Component.TimeLastShot = 9;
    SAINSoundTypeHandler.AISoundFileChecker("Bolt", player);
    if (!sounds.SequenceEqual([
        (SAINSoundType.GrenadePin, 12f), (SAINSoundType.GrenadeDraw, 12f),
        (SAINSoundType.Heal, 4f), (SAINSoundType.Reload, 15f), (SAINSoundType.GearSound, 15f)]))
        throw new Exception("Grenade, injection, reload or post-shot sound changed.");
}

static void CheckPlayerPairLifetime()
{
    var component = new PlayerComponent();
    var unused = new OtherPlayerData("unused", component);
    unused.Dispose();
    unused.Dispose();
    CheckDisposed(unused);
    if (NativeArray<RaycastCommand>.Allocations != 0 || NativeArray<RaycastHit>.Allocations != 0)
        throw new Exception("Unused player pairs allocated raycast buffers.");

    var pair = new OtherPlayerData("used", component);
    var data = pair.LoSData;
    if (!ReferenceEquals(data, pair.LoSData) || NativeArray<RaycastCommand>.Allocations != 1 || NativeArray<RaycastHit>.Allocations != 1)
        throw new Exception("Repeated access should reuse both buffers.");
    data.ScheduleRaycasts(default, default);
    foreach (var read in new Action[] { data.ReadLoSRaycastResults, data.ReadVisionRaycastResults, data.ReadShootRaycastResults })
    {
        data.ScheduleRaycasts(default, default);
        read();
        if (JobHandle.Pending) throw new Exception("Raycast results read before completion.");
        data.ScheduleRaycasts(default, default);
    }
    pair.Dispose();
    pair.Dispose();
    data.Dispose();
    CheckDisposed(pair);
    if (JobHandle.Pending || data.RaycastCommands.IsCreated || data.RaycastHits.IsCreated ||
        NativeArray<RaycastCommand>.Disposals != 1 || NativeArray<RaycastHit>.Disposals != 1)
        throw new Exception("Disposal should finish the job and release both buffers exactly once.");
}

static void CheckDisposed(OtherPlayerData pair)
{
    try { _ = pair.LoSData; }
    catch (ObjectDisposedException) { return; }
    throw new Exception("Retired player pairs should not recreate native buffers.");
}
