using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using EFT;
using SAIN.Components;
using SAIN.Preset;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class CombatEscortIdentities
{
    private sealed class Identification
    {
        internal readonly EnemyIdentity Identity;

        internal Identification(Player player)
        {
            var settings = player.Profile?.Info?.Settings;
            if (settings == null)
            {
                return;
            }
            var role = settings.Role;
            BotTypeDefinitions.BotTypes.TryGetValue(role, out var definition);
            Identity = EnemyIdentity.Identify(role.ToString(), definition?.Section, FactionsFor(role));
        }
    }

    private static ConditionalWeakTable<Player, Identification> identifications = new();
    private static FieldInfo factionIndex;
    private static Type managerType;
    private static BepInEx.BaseUnityPlugin provider;
    private static GameWorldComponent world;

    // MoreBotsAPI attaches the manager to its plugin. Read its already-loaded raid index,
    // never its server endpoint or another bot's live group. No hard dependency for solo installs.
    private static IReadOnlyList<string> FactionsFor(WildSpawnType role)
    {
        if (factionIndex == null || managerType == null || provider == null)
        {
            return null;
        }
        var manager = provider.GetComponent(managerType);
        return
            manager != null
            && factionIndex.GetValue(manager) is IDictionary<WildSpawnType, List<string>> byRole
            && byRole.TryGetValue(role, out var factions)
            ? factions
            : null;
    }

    internal static void ClearWorld(GameWorldComponent ended)
    {
        if (!ReferenceEquals(world, ended))
        {
            return;
        }
        Bind(null, null);
    }

    private static void Bind(GameWorldComponent current, BepInEx.BaseUnityPlugin plugin)
    {
        world = current;
        provider = plugin;
        identifications = new ConditionalWeakTable<Player, Identification>();
        managerType = plugin?.GetType().Assembly.GetType("MoreBotsAPI.Components.FactionManager");
        factionIndex = managerType?.GetField("WildSpawnTypeFactionDict");
    }

    internal static EnemyIdentity IdentityOf(Player player)
    {
        Chainloader.PluginInfos.TryGetValue("com.morebotsapi.tacticaltoaster", out var info);
        var instance = info?.Instance;
        if (!ReferenceEquals(world, GameWorldComponent.Instance) || !ReferenceEquals(instance, provider))
        {
            Bind(GameWorldComponent.Instance, instance);
        }
        return identifications.GetValue(player, p => new Identification(p)).Identity;
    }
}
