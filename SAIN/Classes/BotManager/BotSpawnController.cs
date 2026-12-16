using System;
using System.Collections.Generic;
using EFT;
using Newtonsoft.Json;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Extensions;
using SAIN.Preset.Server;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.Components.BotController;

public class BotSpawnController : BotManagerBase
{
    public event Action<BotComponent> OnBotAdded;

    public event Action<BotComponent> OnBotRemoved;

    public BotSpawnController(BotManagerComponent botController)
        : base(botController)
    {
        ActiveRaidOwner<BotSpawnController>.Set(this);
        SAINGameWorld.PlayerTracker.OnPlayerRemoved += PlayerRemoved;
    }

    private void PlayerRemoved(string id, PlayerComponent player)
    {
        if (player.BotOwner != null)
        {
            RemoveBot(player.BotOwner);
        }
    }

    public static BotSpawnController Instance
    {
        get { return ActiveRaidOwner<BotSpawnController>.Current; }
    }

    public Dictionary<string, BotComponent> BotDictionary { get; } = [];
    private static IReadOnlyList<WildSpawnType> StrictExclusionList { get; set; } = [];

    public static void LoadExclusionList()
    {
        var list = new List<WildSpawnType>();
        try
        {
            string json = ServerDataClient.GetBotTypeExclusions();
            var shared = JsonConvert.DeserializeObject<List<ESainWildSpawnType>>(json);
            if (shared != null)
            {
                foreach (var type in shared)
                {
                    list.Add(type.ToEft());
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"[SAIN] Failed to fetch bot exclusion list from the server: {ex.Message}");
        }

        StrictExclusionList = list.AsReadOnly();
    }

    public static bool IsExcluded(WildSpawnType type)
    {
        for (int i = 0; i < StrictExclusionList.Count; i++)
        {
            if (StrictExclusionList[i] == type)
            {
                return true;
            }
        }

        return false;
    }

    public void ManualUpdate(float currentTime, float deltaTime)
    {
        if (Subscribed && GameEnding)
        {
            UnSubscribe();
        }
    }

    public bool GameEnding
    {
        get
        {
            var status = GameStatus;
            return status == GameStatus.Stopping || status == GameStatus.Stopped || status == GameStatus.SoftStopping;
        }
    }

    private GameStatus GameStatus
    {
        get
        {
            var botGame = BotController?.BotGame;
            if (botGame != null)
            {
                return botGame.Status;
            }

            return GameStatus.Starting;
        }
    }

    public void AddBot(BotOwner botOwner)
    {
        //Logger.LogDebug($"Checking {botOwner.name} for adding sain");
        PlayerComponent playerComponent = null;
        BotComponent botComponent = null;
        try
        {
            CheckExisting(botOwner);
            //Logger.LogDebug($"Checking {botOwner.name}...");
            playerComponent = botOwner.gameObject.GetComponent<PlayerComponent>();
            playerComponent.InitializeBotOwner(botOwner);

            //Logger.LogDebug($"Checking if {botOwner.name} excluded...");
            if (SAINEnableClass.IsSAINDisabledForBot(botOwner))
            {
                return;
            }

            //Logger.LogDebug($"Adding SAIN to {botOwner.name}...");
            botComponent = botOwner.gameObject.AddComponent<BotComponent>();
        }
        catch (Exception e)
        {
            Logger.LogError(e);
            return;
        }

        if (botComponent == null)
        {
#if DEBUG
            Logger.LogError($"Bot Component Null!");
#endif
            return;
        }

        if (playerComponent == null)
        {
            botComponent.Dispose();
#if DEBUG
            Logger.LogError($"Player Component Null!");
#endif
            return;
        }

        // When this botowner gets set to active is when we should initialize sain.
        botComponent.OnBotActivated += OnBotActivated;
        botComponent.ActivateIfBotActive(botOwner);
    }

    private void OnBotActivated(BotComponent bot)
    {
        bot.OnBotActivated -= OnBotActivated;

        SAINBots.Add(bot);
        if (BotGroup1.Count < BotGroup2.Count)
        {
            BotGroup1.Add(bot);
        }
        else if (BotGroup1.Count > BotGroup2.Count)
        {
            BotGroup2.Add(bot);
        }
        else
        {
            BotGroup1.Add(bot);
        }

        BotDictionary.Add(bot.ProfileId, bot);
        bot.PlayerComponent.InitializeBotComponent(bot);
        bot.BotOwner.LeaveData.OnLeave += RemoveBot;
        OnBotAdded?.Invoke(bot);
    }

    public HashSet<BotComponent> BotGroup1 { get; } = [];
    public HashSet<BotComponent> BotGroup2 { get; } = [];

    public HashSet<BotOwner> VanillaBots { get; } = [];
    public HashSet<BotComponent> SAINBots { get; } = [];

    public void Subscribe(BotSpawner botSpawner)
    {
        if (ReferenceEquals(_subscribedSpawner, botSpawner))
        {
            return;
        }

        UnSubscribe();
        _subscribedSpawner = botSpawner;
        if (botSpawner != null)
        {
            botSpawner.OnBotRemoved += RemoveBot;
        }
    }

    public void UnSubscribe()
    {
        if (_subscribedSpawner != null)
        {
            _subscribedSpawner.OnBotRemoved -= RemoveBot;
        }

        _subscribedSpawner = null;
    }

    private BotSpawner _subscribedSpawner;

    private bool Subscribed
    {
        get { return _subscribedSpawner != null; }
    }

    internal void Dispose()
    {
        ActiveRaidOwner<BotSpawnController>.Release(this);
        UnSubscribe();
        SAINGameWorld.PlayerTracker.OnPlayerRemoved -= PlayerRemoved;
        foreach (var bot in new List<BotComponent>(SAINBots))
        {
            try
            {
                RemoveRegistered(bot);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Could not release a SAIN bot during raid teardown: {ex}");
            }
        }

        BotDictionary.Clear();
        SAINBots.Clear();
        BotGroup1.Clear();
        BotGroup2.Clear();
        VanillaBots.Clear();
    }

    public BotComponent GetSAIN(BotOwner botOwner)
    {
        var bot = GetSAIN(botOwner?.ProfileId);
        return bot != null && ReferenceEquals(bot.BotOwner, botOwner) ? bot : null;
    }

    public BotComponent GetSAIN(string profileId)
    {
        if (!profileId.IsNullOrEmpty() && BotDictionary.TryGetValue(profileId, out BotComponent component))
        {
            return component;
        }

        return null;
    }

    private void CheckExisting(BotOwner botOwner)
    {
        string ProfileId = botOwner.ProfileId;
        if (BotDictionary.TryGetValue(ProfileId, out var previous))
        {
#if DEBUG
            Logger.LogDebug($"{ProfileId} was already present in Bot Dictionary. Removing...");
#endif
            RemoveRegistered(previous);
        }

        GameObject gameObject = botOwner.gameObject;
        // If somehow this bot already has components attached, destroy it.
        if (gameObject.TryGetComponent(out BotComponent botComponent) && !ReferenceEquals(botComponent, previous))
        {
#if DEBUG
            Logger.LogDebug($"{ProfileId} already had a BotComponent attached. Destroying...");
#endif
            botComponent.Dispose();
        }
    }

    public void RemoveBot(BotOwner botOwner)
    {
        try
        {
            if (botOwner != null)
            {
                if (BotDictionary.TryGetValue(botOwner.ProfileId, out var bot) && ReferenceEquals(bot.BotOwner, botOwner))
                {
                    RemoveRegistered(bot);
                }
            }
            else
            {
#if DEBUG
                Logger.LogError("Bot is null, cannot dispose!");
#endif
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"Dispose Component Error: {ex}");
        }
    }

    private void RemoveRegistered(BotComponent bot)
    {
        if (bot == null || !SAINBots.Remove(bot))
        {
            return;
        }

        if (BotDictionary.TryGetValue(bot.ProfileId, out var current) && ReferenceEquals(current, bot))
        {
            BotDictionary.Remove(bot.ProfileId);
        }

        BotGroup1.Remove(bot);
        BotGroup2.Remove(bot);
        if (bot.BotOwner?.LeaveData != null)
        {
            bot.BotOwner.LeaveData.OnLeave -= RemoveBot;
        }

        try
        {
            var removed = OnBotRemoved;
            if (removed != null)
            {
                foreach (Action<BotComponent> notify in removed.GetInvocationList())
                {
                    try
                    {
                        notify(bot);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError($"SAIN bot removal observer failed: {ex}");
                    }
                }
            }
        }
        finally
        {
            bot.Dispose();
        }
    }
}
