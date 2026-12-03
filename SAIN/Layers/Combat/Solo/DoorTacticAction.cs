using UnityEngine;
using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.Layers.Combat.Solo;

/// <summary>
/// Runs DoorTacticClass (jump peek, fake grenade, room trap, door grenade, silent ambush) as an
/// action of the regular SAIN combat layer.
/// </summary>
internal class DoorTacticAction(BotOwner bot) : BotAction(bot, nameof(DoorTacticAction)), IBotAction
{
    private object _executingSession;
    internal bool IsExecuting(object session) => session != null && ReferenceEquals(_executingSession, session);

    public override void Update(CustomLayer.ActionData data)
    {
        _executingSession = Bot.DoorTactic.LiveSession;
        Bot.DoorTactic.Tick();
    }

    public override void OnSteeringTicked()
    {
        Enemy enemy = Bot.GoalEnemy;
        if (TryShootAnyTarget(enemy))
        {
            Bot.Steering.SteerByPriority(enemy, false);
            return;
        }
        var lookTarget = Bot.DoorTactic.LookTarget;
        if (lookTarget != null)
        {
            // Door / room look points kept level (crouched bots aimed up at "door center + 1.2m" from close).
            Bot.Steering.LookToPoint(ClampPitch(Bot.Transform.WeaponRoot, lookTarget.Value, Bot.Transform.LookDirection, 12f));
            return;
        }
        Bot.Steering.SteerByPriority(enemy);
    }

    /// <summary>
    /// Shown in SAIN's in-game debug overlay (SAIN debug mode) for the selected bot.
    /// </summary>
    public override void BuildDebugText(StringBuilder stringBuilder)
    {
        stringBuilder.AppendLine($"Door Tactic: plan={Bot.DoorTactic.Plan} step={Bot.DoorTactic.Step} look={(Bot.DoorTactic.LookTarget != null ? "door/room" : "default")}");
        base.BuildDebugText(stringBuilder);
    }

    public override void Stop()
    {
        _executingSession = null;
        base.Stop();
        Bot.DoorTactic.OnActionStopped();
    }
    private static Vector3 ClampPitch(Vector3 from, Vector3 target, Vector3 forward, float maxDeg = 10f)
    {
        Vector3 d = target - from;
        Vector3 flat = new(d.x, 0f, d.z);
        float h = flat.magnitude;
        if (h < 0.3f)
        {
            // Right under / over the point: nothing sensible to aim at up there - keep looking ahead, level.
            Vector3 f = new(forward.x, 0f, forward.z);
            return from + (f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward) * 2f;
        }
        float maxRise = Mathf.Max(h, 1.5f) * Mathf.Tan(maxDeg * Mathf.Deg2Rad);
        return new Vector3(target.x, from.y + Mathf.Clamp(d.y, -maxRise, maxRise), target.z);
    }
}
