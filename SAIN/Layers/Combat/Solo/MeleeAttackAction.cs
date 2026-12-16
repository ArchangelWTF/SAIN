using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Layers.Combat.Solo;

// Zombies come to the bot, so it holds its ground and shoots, and only gives ground once one gets close
internal class FightZombiesAction(BotOwner bot) : BotAction(bot, "Fight Zombies"), IBotAction
{
    private const float BACK_OFF_DISTANCE = 10f;
    private const float HUNT_UNSEEN_TIME = 6f;
    private const float HUNT_GAP = 8f;
    private const float HUNT_WAIT_TIME = 8f;

    private float _huntWaitStart = -1f;

    public override void Update(CustomLayer.ActionData data)
    {
        Enemy enemy = Bot.GoalEnemy;
        Bot.Mover.SetTargetPose(1f);
        if (enemy == null)
        {
            Bot.Mover.Stop();
            return;
        }

        // A zombie that stays out of sight is not coming. The bot walks up until it can see it.
        if (!enemy.IsVisible && enemy.TimeSinceSeen > HUNT_UNSEEN_TIME)
        {
            if (enemy.LastKnownPosition == null || IsAheadOfSquad(enemy.LastKnownPosition.Value))
            {
                Bot.Mover.Stop();
            }
            else
            {
                Bot.Mover.WalkToPointByWay(enemy.Path.PathToEnemy);
            }

            return;
        }

        if (enemy.KnownDistance < BACK_OFF_DISTANCE)
        {
            Bot.Mover.DogFight.DogFightMove(false, enemy);
            return;
        }

        Bot.Mover.Stop();
    }

    // The bot in front stops while every squadmate is both far from it and further from the zombie.
    // It waits at most HUNT_WAIT_TIME since a squadmate may be busy with something else.
    private bool IsAheadOfSquad(Vector3 target)
    {
        var members = Bot.Squad.Members;
        if (members == null || !Bot.Squad.BotInGroup)
        {
            return false;
        }

        Vector3 position = Bot.Position;
        float mySqrDistance = (target - position).sqrMagnitude;
        bool anyMate = false;
        foreach (var member in members.Values)
        {
            if (member == null || member == Bot || member.IsDead)
            {
                continue;
            }

            Vector3 matePosition = member.Position;
            if ((matePosition - position).sqrMagnitude < HUNT_GAP * HUNT_GAP || (target - matePosition).sqrMagnitude <= mySqrDistance)
            {
                _huntWaitStart = -1f;
                return false;
            }

            anyMate = true;
        }

        if (!anyMate)
        {
            return false;
        }

        if (_huntWaitStart < 0f)
        {
            _huntWaitStart = Time.time;
        }

        return Time.time - _huntWaitStart < HUNT_WAIT_TIME;
    }

    public override void OnSteeringTicked()
    {
        Enemy enemy = Bot.GoalEnemy;
        TryShootAnyTarget(enemy);
        if (!Bot.Steering.SteerByPriority(enemy, false))
        {
            Bot.Steering.LookToLastKnownEnemyPosition(enemy);
        }
    }

    public override void Stop()
    {
        base.Stop();
        Bot.Mover.DogFight.ResetDogFightStatus();
    }
}

internal class MeleeAttackAction : BotAction
{
    public MeleeAttackAction(BotOwner bot)
        : base(bot, "Melee Attack") { }

    public override void OnSteeringTicked()
    {
        // handled in RunToEnemyUpdate
    }

    public override void Update(CustomLayer.ActionData data)
    {
        BotOwner.WeaponManager.Melee.RunToEnemyUpdate();
    }
}
