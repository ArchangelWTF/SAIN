using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using UnityEngine;

namespace PortBaseline;

// Scope the controlled faults to the test actor. Measure the live SAIN component
// on later frames, including a real firearm's native operation state.
internal sealed class DevEquipmentTrial
{
    private int episode = -1;
    private float started, nextSample;
    private bool refreshed, armed, observedReload, observedRecovery;
    private bool expirySeen;
    private int magazineEpisode = -1;
    private Magazine original;
    private float inspectAt, requestAt;
    private bool requested, inserted;
    private bool withdrawn, recovered;
    private int originalRounds;
    private readonly List<Magazine> spares = new();

    internal void MagazineReload(int index,BotComponent bot,Player opponent,Action<string,string,object> record)
    {
        float now = Time.time;
        if (magazineEpisode != index)
        {
            magazineEpisode=index;
            original=null;
            requested=inserted=withdrawn=recovered=false;
            inspectAt=0f;
        }
        if (opponent == null || now < inspectAt || bot.Player.HandsController is not Player.FirearmController gun) return;
        inspectAt=now+.25f;
        var weapon=gun.Item;
        var reload=bot.BotOwner.WeaponManager.Reload;
        if (requested)
        {
            if (!inserted && weapon.GetCurrentMagazine() is { } current && current!=original &&
                !gun.IsInReloadOperation() && !reload.Reloading)
            {
                inserted=true;
                record("lot3-live-magazine",bot.ProfileId,new {target=opponent.ProfileId,old=original.Id.ToString(),
                    current=current.Id.ToString(),remaining=current.Count,elapsed=now-requestAt});
            }
            if (inserted && !withdrawn && DevDecisionConsumerTrial.HideOpponent(opponent,bot.Player,record))
            {
                withdrawn=true;
                bot.EnemyController.RemoveEnemy(opponent.ProfileId);
                record("lot3-magazine-withdrawal",bot.ProfileId,new {target=opponent.ProfileId,old=original.Id.ToString()});
            }
            if (withdrawn && !recovered)
            {
                opponent.AIData?.BotOwner?.ShootData?.BlockFor(.65f);
                var returned=bot.Player.Inventory.Equipment.GetAllItems().OfType<Magazine>()
                    .FirstOrDefault(item=>item.Id==original.Id && item!=weapon.GetCurrentMagazine());
                if (returned!=null)
                {
                    recovered=true;
                    record("lot3-magazine-inventory",bot.ProfileId,new {target=opponent.ProfileId,old=original.Id.ToString(),
                        sameObject=ReferenceEquals(original,returned),originalRounds,rounds=returned.Count,elapsed=now-requestAt});
                }
            }
            return;
        }
        if (reload.Reloading || gun.IsInReloadOperation() || weapon.GetCurrentMagazine() is not { } old) return;
        var enemy=bot.GoalEnemy;
        if (enemy?.EnemyProfileId != opponent.ProfileId || !(bot.BotOwner.Memory.IsUnderFire ||
            enemy.RealDistance<35f && (enemy.IsVisible || enemy.Seen && enemy.TimeSinceSeen<3f))) return;
        spares.Clear();
        bot.Player.InventoryController.GetReachableItemsOfTypeNonAlloc(spares);
        Magazine replacement=null;
        int count=0;
        foreach (var m in spares)
            if (m!=old && m.Count>3 && m.IsAmmoCompatible(weapon.Chambers) && weapon.GetMagazineSlot().CanAccept(m))
            {
                count++;
                if (replacement==null || m.Count>replacement.Count) replacement=m;
            }
        if (count<2) return;
        while (old.Count>2)
        {
            int before=old.Count;
            if (!old.Cartridges.PopToNowhere(bot.Player.InventoryController).Succeeded || old.Count>=before) return;
        }
        original=old;
        originalRounds=old.Count;
        requestAt=now;
        requested=true;
        record("lot3-native-reload-input",bot.ProfileId,new {target=opponent.ProfileId,spares=count,old=old.Id.ToString(),
            rounds=old.Count,replacement=replacement.Id.ToString(),replacementRounds=replacement.Count,
            visible=enemy.IsVisible,underFire=bot.BotOwner.Memory.IsUnderFire});
        reload.Reloading=true;
        reload.ReloadMagazine(replacement);
    }

    internal void Tick(int index, BotComponent bot, Player opponent, Action<string,string,object> record)
    {
        var reload = bot.BotOwner?.WeaponManager?.Reload;
        if (reload == null || opponent == null || bot.Player.HandsController is not Player.FirearmController gun) return;
        float now = Time.time;
        var flash = bot.Flashed;
        if (episode != index)
        {
            if (reload.Reloading || gun.IsInReloadOperation() || flash.IsFlashed) return;
            episode = index;
            started = nextSample = now;
            observedReload = refreshed = observedRecovery = expirySeen = false;
            var threat = opponent.Position;
            flash.ApplyFlash(2f, threat);
            reload.Reloading = true;
            armed = true;
            record("lot3-equipment-input",bot.ProfileId,new {target=opponent.ProfileId, flash=flash.TimeRemaining,
                reloadFlag=reload.Reloading, nativeReload=gun.IsInReloadOperation(), gun=gun.Item.Id.ToString()});
        }
        float elapsed = now - started;
        if (elapsed >= .3f && !refreshed)
        {
            refreshed = true;
            float before = flash.TimeRemaining;
            var point = flash.LastSeenEnemyPoint;
            bool ready = flash.BlindFireReady;
            bool accepted = flash.RefreshFlash(8f);
            record("lot3-flash-refresh",bot.ProfileId,new {target=opponent.ProfileId,before,after=flash.TimeRemaining,
                accepted,memoryUnchanged=point==flash.LastSeenEnemyPoint,blindFireUnchanged=ready==flash.BlindFireReady,elapsed});
        }
        if (armed && now >= nextSample && elapsed <= 12f)
        {
            if (refreshed && !flash.IsFlashed && !expirySeen && elapsed > 7f)
            {
                expirySeen=true;
                bool restarted=flash.RefreshFlash(8f);
                record("lot3-flash-expired",bot.ProfileId,new {elapsed,restarted,remaining=flash.TimeRemaining,
                    memoryCleared=flash.LastSeenEnemyPoint==null});
            }
            nextSample = now + .25f;
            bool nativeReload = gun.IsInReloadOperation();
            observedReload |= nativeReload;
            if (!reload.Reloading && !observedRecovery)
            {
                observedRecovery = true;
                record("lot3-reload-cleared",bot.ProfileId,new {elapsed,observedReload,nativeReload});
            }
            record("lot3-equipment-sample",bot.ProfileId,new {elapsed,reloadFlag=reload.Reloading,nativeReload,
                flash=flash.TimeRemaining,gun=gun.Item.Id.ToString()});
        }
    }
}
