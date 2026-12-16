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

    private static ConditionalWeakTable<Player, Identification> _identifications = new();
    private static FieldInfo _factionIndex;
    private static Type _managerType;
    private static BepInEx.BaseUnityPlugin _provider;
    private static GameWorldComponent _world;

    // MoreBotsAPI attaches the manager to its plugin. Read its already-loaded raid index,
    // never its server endpoint or another bot's live group. No hard dependency for solo installs.
    private static IReadOnlyList<string> FactionsFor(WildSpawnType role)
    {
        if (_factionIndex == null || _managerType == null || _provider == null)
        {
            return null;
        }

        var manager = _provider.GetComponent(_managerType);
        return
            manager != null
            && _factionIndex.GetValue(manager) is IDictionary<WildSpawnType, List<string>> byRole
            && byRole.TryGetValue(role, out var factions)
            ? factions
            : null;
    }

    internal static void ClearWorld(GameWorldComponent ended)
    {
        if (!ReferenceEquals(_world, ended))
        {
            return;
        }

        Bind(null, null);
    }

    private static void Bind(GameWorldComponent current, BepInEx.BaseUnityPlugin plugin)
    {
        _world = current;
        _provider = plugin;
        _identifications = new ConditionalWeakTable<Player, Identification>();
        _managerType = plugin?.GetType().Assembly.GetType("MoreBotsAPI.Components.FactionManager");
        _factionIndex = _managerType?.GetField("WildSpawnTypeFactionDict");
    }

    internal static EnemyIdentity IdentityOf(Player player)
    {
        Chainloader.PluginInfos.TryGetValue("com.morebotsapi.tacticaltoaster", out var info);
        var instance = info?.Instance;
        if (!ReferenceEquals(_world, GameWorldComponent.Instance) || !ReferenceEquals(instance, _provider))
        {
            Bind(GameWorldComponent.Instance, instance);
        }

        return _identifications.GetValue(player, p => new Identification(p)).Identity;
    }
}
