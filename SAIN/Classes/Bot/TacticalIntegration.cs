using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx.Bootstrap;
using SAIN.Components;

namespace SAIN.SAINComponent.Classes;

internal static class TacticalIntegration
{
    internal enum Availability
    {
        Inactive,
        Alive,
        Dead,
        Downed,
        Sleeping,
        Ending,
        ExternalAuthority,
    }

    // The first bot is created after BepInEx has finished loading plugins.
    private static readonly bool StandaloneOwnsTactics = Chainloader.PluginInfos.ContainsKey("com.chazut.comet");
    private static readonly Func<bool> IsFikaServer = Bind<Func<bool>>(
        "com.fika.core",
        "Fika.Core.Main.Utils.FikaBackendUtils",
        "get_IsServer",
        Type.EmptyTypes
    );
    private static readonly Func<string, bool> IsOrbitDormant = Bind<Func<string, bool>>(
        "com.chazut.orbit",
        "Orbit.Api.OrbitTelemetry",
        "IsBotDormant",
        new[] { typeof(string) }
    );
    private static readonly Func<string, bool> IsQuestingBotAsleep = Bind<Func<string, bool>>(
        "com.danw.questingbots",
        "QuestingBots.Controllers.BotRegistrationManager",
        "IsBotSleeping",
        new[] { typeof(string) }
    );
    private static Func<string, string> orbitExtractReason = FindOrbitExtractReason();
    private static bool integrationFailed;

    private static Func<string, string> FindOrbitExtractReason()
    {
        if (!Chainloader.PluginInfos.TryGetValue("com.chazut.orbit", out var info))
        {
            return null;
        }
        try
        {
            return BindExtractReason(info.Instance?.GetType().Assembly.GetType("Orbit.Api.OrbitTelemetry"));
        }
        catch (Exception ex)
        {
            Logger.LogWarning("SAIN could not bind ORBIT's optional extraction objective: " + ex.Message);
            return null;
        }
    }

    internal static Func<string, string> BindExtractReason(Type api)
    {
        var method = api?.GetMethod("GetBotObjective", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        var field = method?.ReturnType.GetField("ExtractReason", BindingFlags.Public | BindingFlags.Instance);
        if (field?.FieldType != typeof(string) || !method.ReturnType.IsClass)
        {
            return null;
        }
        var id = Expression.Parameter(typeof(string), "id");
        var objective = Expression.Variable(method.ReturnType, "objective");
        var body = Expression.Block(
            new[] { objective },
            Expression.Assign(objective, Expression.Call(method, id)),
            Expression.Condition(
                Expression.ReferenceEqual(objective, Expression.Constant(null, method.ReturnType)),
                Expression.Constant(null, typeof(string)),
                Expression.Field(objective, field)
            )
        );
        return Expression.Lambda<Func<string, string>>(body, id).Compile();
    }

    internal static bool OrbitWantsExtraction(string profileId)
    {
        try
        {
            return orbitExtractReason != null && !string.IsNullOrEmpty(orbitExtractReason(profileId));
        }
        catch (Exception ex)
        {
            orbitExtractReason = null;
            Logger.LogWarning("SAIN could not read ORBIT's extraction reason: " + ex.Message);
            return false;
        }
    }

    private static readonly Dictionary<Type, Func<object, bool>> DownedReaders = new();

    static TacticalIntegration() { }

    internal static bool Enabled
    {
        get { return SAINPlugin.LoadedPreset?.GlobalSettings?.CombatTacticsEnabled == true; }
    }

    internal static string ProviderStatus
    {
        get
        {
            return StandaloneOwnsTactics ? "standalone"
                : integrationFailed ? "integration-failed"
                : SAINPlugin.LoadedPreset?.GlobalSettings?.CombatTacticsEnabled == false ? "off"
                : "native";
        }
    }

    internal static bool Allows(BotComponent bot)
    {
        return Read(bot) == Availability.Alive;
    }

    internal static bool CanRecordDeath(EFT.Player player)
    {
        try
        {
            return Enabled && !StandaloneOwnsTactics && !integrationFailed && (IsFikaServer == null || IsFikaServer() && !IsDowned(player));
        }
        catch (Exception ex)
        {
            Disable(ex);
            return false;
        }
    }

    internal static bool IsAwakeTarget(string profileId)
    {
        try
        {
            return !integrationFailed
                && !(IsOrbitDormant?.Invoke(profileId) ?? false)
                && !(IsQuestingBotAsleep?.Invoke(profileId) ?? false);
        }
        catch (Exception ex)
        {
            Disable(ex);
            return false;
        }
    }

    internal static Availability Read(BotComponent bot)
    {
        if (!Enabled || StandaloneOwnsTactics || integrationFailed)
        {
            return Availability.ExternalAuthority;
        }
        if (bot == null)
        {
            return Availability.Inactive;
        }
        try
        {
            if (IsFikaServer != null && !IsFikaServer())
            {
                return Availability.ExternalAuthority;
            }
            if (bot.GameEnding)
            {
                return Availability.Ending;
            }
            // Fika may already report dead health while revival is still possible.
            if (IsFikaServer != null && bot.Player != null && IsDowned(bot.Player))
            {
                return Availability.Downed;
            }
            if (bot.IsDead)
            {
                return Availability.Dead;
            }
            if ((IsOrbitDormant?.Invoke(bot.ProfileId) ?? false) || (IsQuestingBotAsleep?.Invoke(bot.ProfileId) ?? false))
            {
                return Availability.Sleeping;
            }
            return bot.BotActive ? Availability.Alive : Availability.Inactive;
        }
        catch (Exception ex)
        {
            Disable(ex);
            return Availability.ExternalAuthority;
        }
    }

    private static bool IsDowned(object player)
    {
        var type = player.GetType();
        if (!DownedReaders.TryGetValue(type, out var read))
        {
            var prop = type.GetProperty("Downed", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (prop == null && !type.FullName.StartsWith("Fika.", StringComparison.Ordinal))
            {
                read = _ => false;
            }
            else
            {
                if (prop?.PropertyType != typeof(bool) || prop.GetMethod == null || prop.GetIndexParameters().Length != 0)
                {
                    throw new MissingMemberException(type.FullName, "bool Downed");
                }
                var instance = Expression.Parameter(typeof(object));
                read = Expression
                    .Lambda<Func<object, bool>>(Expression.Property(Expression.Convert(instance, type), prop), instance)
                    .Compile();
            }
            DownedReaders.Add(type, read);
        }
        return read(player);
    }

    private static T Bind<T>(string plugin, string typeName, string member, Type[] parameters)
        where T : Delegate
    {
        if (!Chainloader.PluginInfos.TryGetValue(plugin, out var info))
        {
            return null;
        }

        try
        {
            var type = info.Instance.GetType().Assembly.GetType(typeName);
            var method = type?.GetMethod(member, BindingFlags.Public | BindingFlags.Static, null, parameters, null);
            if (method == null)
            {
                throw new MissingMethodException(typeName, member);
            }
            return (T)method.CreateDelegate(typeof(T));
        }
        catch (Exception ex)
        {
            Disable(ex);
            return null;
        }
    }

    private static void Disable(Exception ex)
    {
        integrationFailed = true;
        Logger.LogWarning("SAIN disabled ported tactical behavior because an optional mod API failed: " + ex.Message);
    }
}
