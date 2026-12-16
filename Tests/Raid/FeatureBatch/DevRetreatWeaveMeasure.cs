using System;
using System.Reflection;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Tactics.Contact;

namespace PortBaseline;

internal sealed class DevRetreatWeaveMeasure
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly PropertyInfo Motor = typeof(BotComponent).GetProperty("ContactMotion", Members);
    private static readonly FieldInfo Weave = Motor?.PropertyType.GetField("_weave", Members);
    private int lastSide;
    private float capturedAt = -1;

    internal void Record(BotComponent bot, float time, Action<string,string,object> record)
    {
        var motor = Motor?.GetValue(bot);
        if (motor == null || Weave?.GetValue(motor) is not RetreatWeavePolicy policy) return;
        var trace = policy.Trace;
        var path = bot.Mover.ActivePath;
        if (!policy.Active || !policy.Fresh(UnityEngine.Time.time) || trace == null || trace.Yaw == 0 ||
            !trace.MoveRequested || !bot.Player.IsSprintEnabled || path?.Moving != true) return;
        int side = Math.Sign(trace.Yaw);
        if (side == lastSide && time - capturedAt < .4f) return;
        lastSide = side;
        capturedAt = time;
        var dest = path.Destination;
        var pos = bot.Position;
        record("lot2-weave",bot.ProfileId,new {target=bot.GoalEnemy?.EnemyProfileId,context=trace.Context,
            observed=trace.ObservedSwitches,lateral=trace.LateralMeters,yaw=trace.Yaw,sprinting=bot.Player.IsSprintEnabled,goal=new[]{dest.x,dest.y,dest.z},
            position=new[]{pos.x,pos.y,pos.z}});
    }
}
