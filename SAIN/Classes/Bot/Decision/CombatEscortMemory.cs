using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using SAIN.Components;
using SAIN.Preset;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class CombatEscortMemory
{
    private sealed class Identification
    {
        internal readonly EnemyIdentity Identity;

        internal Identification(Player player)
        {
            var settings = player.Profile?.Info?.Settings;
            if (settings == null)
                return;
            var role = settings.Role;
            BotTypeDefinitions.BotTypes.TryGetValue(role, out var definition);
            Identity = EnemyIdentity.Identify(
                role.ToString(),
                definition?.Section,
                FactionsFor(role)
            );
        }
    }

    private static readonly ConditionalWeakTable<Player, Identification> identifications = new();
    private static FieldInfo factionIndex;
    private static Type managerType;
    private static bool bridgeChecked;

    // MoreBotsAPI attaches the manager to its plugin. Read its already-loaded raid index,
    // never its server endpoint or another bot's live group. No hard dependency for solo installs.
    private static IReadOnlyList<string> FactionsFor(WildSpawnType role)
    {
        if (
            !Chainloader.PluginInfos.TryGetValue("com.morebotsapi.tacticaltoaster", out var plugin)
            || plugin.Instance == null
        )
            return null;
        if (!bridgeChecked)
        {
            managerType = plugin
                .Instance.GetType()
                .Assembly.GetType("MoreBotsAPI.Components.FactionManager");
            factionIndex = managerType?.GetField("WildSpawnTypeFactionDict");
            bridgeChecked = true;
        }
        if (factionIndex == null || managerType == null)
            return null;
        var manager = plugin.Instance.GetComponent(managerType);
        return
            manager != null
            && factionIndex.GetValue(manager) is IDictionary<WildSpawnType, List<string>> byRole
            && byRole.TryGetValue(role, out var factions)
            ? factions
            : null;
    }

    private static EnemyIdentity IdentityOf(Player player) =>
        identifications.GetValue(player, p => new Identification(p)).Identity;

    private EnemyIdentity lastGroup;
    private UnityEngine.Vector3 lastPosition;
    private float lastSeen = float.NegativeInfinity;

    internal void Clear() { lastSeen = float.NegativeInfinity; lastGroup = default; }

    internal double Caution(BotComponent bot, Enemy enemy, UnityEngine.Vector3 mark, float now,
        int groupContacts, int allies, double aggression)
    {
        if (!bot.Info.Profile.IsPMC) return 0;
        var seen = enemy.KnownPlaces.LastSeenPlace;
        var shared = enemy.KnownPlaces.LastSquadSeenPlace;
        if (shared != null && (seen == null || shared.TimeSincePositionUpdated < seen.TimeSincePositionUpdated)) seen = shared;
        EnemyIdentity identity = default;
        if ((enemy.IsVisible || enemy.Seen || seen != null) && enemy.IsAI && enemy.EnemyPlayer is Player player)
        {
            identity = IdentityOf(player);
            if (identity.ExpectsGroup && (enemy.IsVisible || seen != null))
            {
                float at = enemy.IsVisible ? now : now - seen.TimeSincePositionUpdated;
                if (at >= lastSeen)
                {
                    lastGroup = identity;
                    lastPosition = enemy.IsVisible ? enemy.EnemyPosition : seen.Position;
                    lastSeen = at;
                }
            }
        }
        var cue = now >= lastSeen && now - lastSeen <= 30f && (mark-lastPosition).sqrMagnitude <= 35f*35f
            ? lastGroup : default;
        if (!(identity.ExpectsGroup || cue.ExpectsGroup)) return 0;
        var timer = Singleton<AbstractGame>.Instance?.GameTimer;
        double? elapsed = timer?.SessionTime is TimeSpan t && t.TotalSeconds > 0 ? timer.PastTime.TotalSeconds / t.TotalSeconds : null;
        return new EnemyRoleAssessment(identity,cue,elapsed,groupContacts,allies).Caution(aggression);
    }
}
