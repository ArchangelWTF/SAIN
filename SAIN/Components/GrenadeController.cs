using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Helpers;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Components;

public class GrenadeController(BotManagerComponent controller) : BotManagerBase(controller)
{
    private const float THROWER_ERROR_SHARE = 0.5f;
    private const float KNOWN_THROWER_TIME = 10f;

    public event Action<Grenade, float> OnGrenadeCollision;

    public event Action<Grenade, Vector3, string> OnGrenadeThrown;
    internal event Action<Grenade, Vector3, Vector3, string> OnBotGrenadeThrown;

    public event Action<Grenade, Vector3> OnGrenadeDangerUpdated;
    internal event Action<string, int> OnProjectileExploded;

    public void Subscribe(GlobalEventDispatcher eventHandler)
    {
        eventHandler.OnGrenadeThrow += GrenadeThrown;
        eventHandler.OnGrenadeExplosive += GrenadeExplosion;
    }

    public void UnSubscribe(GlobalEventDispatcher eventHandler)
    {
        eventHandler.OnGrenadeThrow -= GrenadeThrown;
        eventHandler.OnGrenadeExplosive -= GrenadeExplosion;
    }

    public void GrenadeCollided(Grenade grenade, float maxRange)
    {
        OnGrenadeCollision?.Invoke(grenade, maxRange);
    }

    private void GrenadeExplosion(
        Vector3 explosionPosition,
        string playerProfileID,
        bool isSmoke,
        float smokeRadius,
        float smokeLifeTime,
        int throwableId
    )
    {
        if (!Singleton<GlobalEventDispatcher>.Instantiated || playerProfileID == null)
        {
            return;
        }

        OnProjectileExploded?.Invoke(playerProfileID, throwableId);
        Player player = GameWorld.GetAlivePlayerByProfileID(playerProfileID);
        if (player != null)
        {
            if (!isSmoke)
            {
                RegisterGrenadeExplosionForSAINBots(explosionPosition, player, playerProfileID, 200f);
            }
            else
            {
                RegisterGrenadeExplosionForSAINBots(explosionPosition, player, playerProfileID, 50f);

                float radius = smokeRadius * HelpersGClass.SMOKE_GRENADE_RADIUS_COEF;
                Vector3 position = player.Position;

                if (BotController.DefaultController != null)
                {
                    foreach (var keyValuePair in BotController.DefaultController.Groups())
                    {
                        foreach (BotsGroup botGroupClass in keyValuePair.Value.GetGroups(true))
                        {
                            botGroupClass.AddSmokePlace(explosionPosition, smokeLifeTime, radius, position);
                        }
                    }

                    if (BotController.DefaultController.BotSmokesVisionSystem != null)
                    {
                        BotController.DefaultController.BotSmokesVisionSystem.TryAddGrenade(throwableId, explosionPosition);
                    }
                }
            }
        }
    }

    private void RegisterGrenadeExplosionForSAINBots(Vector3 explosionPosition, Player player, string playerProfileID, float range)
    {
        // Play a sound with the input range.
        Singleton<GlobalEventDispatcher>.Instance?.PlaySound(player, explosionPosition, range, AISoundType.gun);
        float currentTime = Time.time;
        // We dont want bots to think the grenade explosion was a place they heard an enemy, so set this manually.
        foreach (var bot in Bots.Values)
        {
            if (bot?.BotActive == true)
            {
                float distance = (bot.Position - explosionPosition).magnitude;
                if (distance < range)
                {
                    Enemy enemy = bot.EnemyController.GetEnemy(playerProfileID, true);
                    var settings = SAINPlugin.LoadedPreset.GlobalSettings.General;
                    if (
                        enemy == null
                        && settings.HearNearbyThrower
                        && distance < settings.ExplosionContactRange
                        && bot.ProfileId != playerProfileID
                        && bot.Squad?.Members?.ContainsKey(playerProfileID) != true
                        && TacticalRoleScope.Supports(bot)
                        && TacticalIntegration.Allows(bot)
                        && bot.BotOwner.BotsGroup is { } group
                        && group.IsPlayerEnemy(player)
                    )
                    {
                        enemy = bot.EnemyController.CheckAddEnemy(player);
                        if (enemy == null && !group.Enemies.ContainsKey(player))
                        {
                            group.AddEnemy(player, EBotEnemyCause.checkAddTODO);
                            enemy = bot.EnemyController.CheckAddEnemy(player);
                        }
                    }
                    if (enemy != null)
                    {
                        float dispersion = distance / 10f;
                        if (!enemy.IsVisible)
                        {
                            // A blast is heard where it lands. It tells a bot that the thrower is within a throw of it and little more.
                            Vector3 thrown = enemy.EnemyPosition - explosionPosition;
                            thrown.y = 0f;
                            dispersion = Mathf.Max(dispersion, thrown.magnitude * THROWER_ERROR_SHARE);
                        }
                        Vector3 random = UnityEngine.Random.onUnitSphere * dispersion;
                        random.y = 0;
                        // A position the bot learned a moment ago beats a guess from the blast
                        Vector3 estimatedThrowPosition =
                            !enemy.IsVisible
                            && enemy.LastKnownPosition is Vector3 known
                            && enemy.TimeSinceLastKnownUpdated < KNOWN_THROWER_TIME
                                ? known
                                : enemy.EnemyPosition + random;

                        SAINHearingReport report = new()
                        {
                            position = estimatedThrowPosition,
                            soundType = SAINSoundType.GrenadeExplosion,
                            placeType = EEnemyPlaceType.Hearing,
                            isDanger = distance < 100f || enemy.InLineOfSight,
                            shallReportToSquad = true,
                        };
                        enemy.Hearing.SetHeard(report, currentTime);
                        bot.DiagnosticJournal?.Detail(
                            bot,
                            "G10",
                            "heard-explosion",
                            new
                            {
                                distance,
                                range,
                                dispersion,
                                estimatedX = estimatedThrowPosition.x,
                                estimatedY = estimatedThrowPosition.y,
                                estimatedZ = estimatedThrowPosition.z,
                                report.isDanger,
                            },
                            playerProfileID
                        );
                    }
                }
            }
        }
    }

    private void GrenadeThrown(Grenade grenade, Vector3 position, Vector3 force, float mass)
    {
        if (grenade == null || ActiveGrenades.ContainsKey(grenade))
        {
            return;
        }

        Player player = GameWorld.GetAlivePlayerByProfileID(grenade.ProfileId);
        // Delayed world events can outlive their owner, for example after Partisan dies.
        if (player?.HealthController?.IsAlive != true)
        {
            return;
        }

        Vector3 dangerPoint = Vector.DangerPoints(position, force, mass, out var forwardPoint);
        grenade.DestroyEvent += grenadeDestroyed;
        Singleton<GlobalEventDispatcher>.Instance?.PlaySound(player, grenade.transform.position, 20f, AISoundType.gun);
        OnGrenadeThrown?.Invoke(grenade, dangerPoint, grenade.ProfileId);
        OnBotGrenadeThrown?.Invoke(grenade, dangerPoint, forwardPoint, grenade.ProfileId);
        if (GameWorldComponent.TryGetPlayerComponent(player, out PlayerComponent playerComponent))
        {
            List<PlayerComponent> RelevantPlayers = [];
            foreach (var otherPlayer in playerComponent.OtherPlayersData.DataDictionary.Values)
            {
                if (otherPlayer.DistanceData.Distance < 125f && otherPlayer.OtherPlayerComponent.IsSAINBot)
                {
                    RelevantPlayers.Add(otherPlayer.OtherPlayerComponent);
                }
            }
            ActiveGrenades[grenade] = RelevantPlayers;
            BotController.StartCoroutine(GrenadeTracker(grenade, playerComponent, RelevantPlayers, dangerPoint));
        }
    }

    public readonly Dictionary<Throwable, List<PlayerComponent>> ActiveGrenades = [];

    private void grenadeDestroyed(Throwable Grenade)
    {
        ActiveGrenades.Remove(Grenade);
    }

    private IEnumerator GrenadeTracker(Grenade Grenade, PlayerComponent Thrower, List<PlayerComponent> RelevantPlayers, Vector3 DangerPoint)
    {
        Rigidbody Rigidbody = (Rigidbody)_rigidBodyField.GetValue(Grenade);

        if (Rigidbody == null)
        {
#if DEBUG
            Logger.LogError("RigidBody Null");
#endif
            yield break;
        }
        while (Grenade != null && BotController != null && Rigidbody != null)
        {
            Vector3 Velocity = Rigidbody.velocity;
            if (Velocity.magnitude < 0.1f)
            {
                OnGrenadeDangerUpdated?.Invoke(Grenade, Grenade.transform.position);
            }
            else if (Velocity.y < 0)
            {
                Vector3 VelocityNormal = Velocity.normalized;
                if (
                    Vector3.Dot(VelocityNormal, Vector3.down) > 0.5f
                    && Physics.Raycast(
                        Grenade.transform.position,
                        VelocityNormal,
                        out RaycastHit Hit,
                        5,
                        LayersMaskController.HighPolyWithTerrainMask
                    )
                )
                {
                    OnGrenadeDangerUpdated?.Invoke(Grenade, Hit.point);
                }
            }
            yield return null;
        }
    }

    static GrenadeController()
    {
        _rigidBodyField = AccessTools.Field(typeof(Throwable), "Rigidbody");
    }

    private static FieldInfo _rigidBodyField;
}
