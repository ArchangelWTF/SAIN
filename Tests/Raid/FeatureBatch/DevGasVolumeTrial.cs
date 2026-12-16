using System;
using EFT;
using HarmonyLib;
using SAIN;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevGasVolumeTrial
{
    internal static string Template(string variant) => variant switch
    {
        "gas-cs" => "6a5d6a5f4ed8c025a0a2cff0",
        "gas-rda68" => "6a9854e0788619fe8502a6b7",
        "gas-rda78" => "6a9854955358fa10380b8509",
        _ => null
    };

    private int episode = -1;
    private float next, entered, firstExposure;
    private Vector3 destination, departure;
    private bool released, movedOut, finished;
    internal bool RecordingReady => entered > 0;

    internal void Tick(int index, string variant, DevActors actors, Action<Player> protect,
        Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            released = movedOut = finished = false;
            next = entered = firstExposure = 0;
        }
        float now = Time.time;
        var recipient = actors.Usec;
        var thrower = actors.Bear;
        if (finished || recipient == null || thrower == null || now < next ||
            !SAINEnableClass.GetSAIN(recipient.ProfileId, out var bot)) return;
        next = now + .3f;
        protect(recipient);
        protect(thrower);
        recipient.AIData.BotOwner.ShootData.BlockFor(.65f);
        thrower.AIData.BotOwner.ShootData.BlockFor(.65f);
        var eye = bot.Transform.EyePosition;
        var reaction = bot.Grenade.GrenadeReactionClass;
        if (!released)
        {
            if (!NavMesh.SamplePosition(recipient.Position, out var floor, 1.5f, NavMesh.AllAreas)) return;
            destination = floor.position;
            departure = thrower.Position;
            if ((departure - destination).sqrMagnitude < 12f * 12f)
            {
                bool found = false;
                for (int i = 0; i < 12 && !found; i++)
                {
                    var probe = destination + Quaternion.Euler(0, i * 30f, 0) * Vector3.forward * 20f;
                    if (NavMesh.SamplePosition(probe,out var safe,4f,NavMesh.AllAreas) &&
                        (safe.position-destination).sqrMagnitude >= 16f*16f)
                    {
                        departure = safe.position;
                        found = true;
                    }
                }
                if (!found) { record("lot4-gas-setup",recipient.ProfileId,new {variant,reason="no separate recovery position"}); return; }
            }
            // This measures exposure. Use EFT's normal world reconstruction entry point so an
            // unrelated combat decision or the room's ceiling cannot withhold the input.
            var world = Comfort.Common.Singleton<GameWorld>.Instance;
            var smoke = world.GrenadeFactory.CreateStillSmokeGrenade(Guid.NewGuid().ToString("N").Substring(0,24),
                Template(variant), destination + Vector3.up * .15f, Quaternion.identity, 0f);
            world.RegisterGrenade(smoke);
            released = true;
            record("lot4-gas-world-input", recipient.ProfileId, new { variant, item = smoke.WeaponSource.Id.ToString(),
                template = smoke.WeaponSource.TemplateId.ToString(), grenade = smoke.GetInstanceID(),
                registered = world.Grenades.TryGetByKey(smoke.Id, out var active) && ReferenceEquals(active, smoke) });
            return;
        }
        // Anchor only the disposable recipient to the chosen test area. The actual provider creates,
        // tracks and expires its volume, and SAIN decides if the bot's eyes are inside it.
        Vector3 anchor = movedOut ? departure : destination;
        if ((recipient.Position - anchor).sqrMagnitude > .45f) recipient.Teleport(anchor + Vector3.up * .03f);
        string gas = AccessTools.Property(reaction.GetType(), "GasVariant")?.GetValue(reaction) as string;
        float intensity = (float)AccessTools.Field(reaction.GetType(), "_gasIntensity").GetValue(reaction);
        if (gas != null && entered == 0) entered = now;
        if (intensity > 0 && firstExposure == 0) firstExposure = now;
        record("lot4-gas-sample", recipient.ProfileId, new { variant, thrower = thrower.ProfileId,
            gas, intensity, flash = bot.Flashed.IsFlashed, reaction = reaction.Reaction.ToString(),
            insideSince = entered, withdrawal = movedOut, x = eye.x, y = eye.y, z = eye.z });
        if (!movedOut && firstExposure > 0 && now - firstExposure >= 4f)
        {
            if ((departure - destination).sqrMagnitude < 64f) return;
            movedOut = true;
        }
        if (movedOut && gas == null && intensity == 0 && !bot.Flashed.IsFlashed) finished = true;
    }
}
