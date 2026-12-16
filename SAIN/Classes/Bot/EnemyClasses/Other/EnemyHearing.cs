using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses;

public class EnemyHearing(EnemyData enemyData) : EnemyBase(enemyData, enemyData.Enemy.Bot)
{
    private MovementSoundStamp _step;
    private MovementSoundStamp _jump;
    private MovementSoundStamp _landing;

    internal bool AcceptMovementSound(SAINSoundType type, bool added, float emitted, float interval)
    {
        return type switch
        {
            SAINSoundType.FootStep or SAINSoundType.Sprint => _step.Accept(emitted, added, interval),
            SAINSoundType.Jump => _jump.Accept(emitted, added, interval),
            SAINSoundType.Land => _landing.Accept(emitted, added, interval),
            _ => true,
        };
    }

    internal float LastAudibleShotAt { get; set; } = float.NegativeInfinity;
    public bool Heard { get; private set; }
    public bool EnemyHeardFromPeace { get; set; }

    public float TimeSinceHeard
    {
        get { return Heard ? Time.time - _timeLastHeard : float.MaxValue; }
    }

    public BotSound LastSoundHeard { get; set; }
    public Vector3? LastHeardPosition { get; private set; }

    private float _lastFootstepAt = float.NegativeInfinity;
    private Vector3 _lastFootstepPosition;

    internal bool HeardNearbyFootstep(float now, Vector3 listener)
    {
        return now >= _lastFootstepAt && now - _lastFootstepAt < 5f && (listener - _lastFootstepPosition).sqrMagnitude < 900f;
    }

    private const float REPORT_HEARD_FREQUENCY = 1f;

    public override void Init()
    {
        Enemy.Events.OnFirstSeen += resetHeardFromPeace;
        base.Init();
    }

    public void TickEnemy(float currentTime)
    {
        if (Enemy.Seen && EnemyHeardFromPeace)
        {
            EnemyHeardFromPeace = false;
        }
    }

    private void resetHeardFromPeace(Enemy enemy)
    {
        EnemyHeardFromPeace = false;
    }

    public override void Dispose()
    {
        Enemy.Events.OnFirstSeen -= resetHeardFromPeace;
        base.Dispose();
    }

    protected override void OnEnemyKnownChanged(bool known, Enemy enemy)
    {
        if (!known)
        {
            Heard = false;
            LastAudibleShotAt = float.NegativeInfinity;
            _lastFootstepAt = float.NegativeInfinity;
            LastSoundHeard = null;
            LastHeardPosition = null;
            _timeLastHeard = 0f;
            EnemyHeardFromPeace = false;
        }
    }

    public EnemyPlace SetHeard(SAINHearingReport report, float currentTime)
    {
        if (Bot.Hearing.HearingInput.IsIgnoringSounds(report.soundType.IsGunShot()))
        {
            return null;
        }

        if (Enemy.IsVisible)
        {
            report.position = Enemy.EnemyPosition;
        }

        Heard = true;
        bool wasGunfire = report.soundType.IsGunShot();
        Enemy.Status.HeardRecently = true;
        _timeLastHeard = Time.time;

        EnemyPlace place = UpdateHeardPosition(report, currentTime);

        if (!Bot.HasEnemy)
        {
            EnemyHeardFromPeace = true;
        }

        if (place != null)
        {
            Enemy.Events.EnemyHeard(report.soundType, report.isDanger, place);
        }

        if (wasGunfire || !report.shallReportToSquad)
        {
            return place;
        }

        updateEnemyAction(report.soundType, report.position, currentTime);
        return place;
    }

    private void updateEnemyAction(SAINSoundType soundType, Vector3 soundPosition, float currentTime)
    {
        EEnemyAction action;
        switch (soundType)
        {
            case SAINSoundType.GrenadeDraw:
            case SAINSoundType.GrenadePin:
                action = EEnemyAction.HasGrenade;
                break;

            case SAINSoundType.Reload:
            case SAINSoundType.DryFire:
                action = EEnemyAction.Reloading;
                break;

            case SAINSoundType.Looting:
                action = EEnemyAction.Looting;
                break;

            case SAINSoundType.Heal:
                action = EEnemyAction.Healing;
                break;

            case SAINSoundType.Surgery:
                action = EEnemyAction.UsingSurgery;
                break;

            default:
                action = EEnemyAction.None;
                break;
        }

        if (action != EEnemyAction.None)
        {
            Enemy.Status.SetVulnerableAction(action);
            Bot.Squad.SquadInfo.UpdateSharedEnemyStatus(EnemyPlayer, action, Bot, soundType, soundPosition, currentTime);
        }
    }

    public EnemyPlace UpdateHeardPosition(SAINHearingReport report, float currentTime)
    {
        _lastFootstepAt = report.soundType is SAINSoundType.FootStep or SAINSoundType.Sprint ? currentTime : float.NegativeInfinity;
        _lastFootstepPosition = report.position;
        EnemyPlace place = Enemy.KnownPlaces.UpdatePersonalHeardPosition(report, currentTime);
        if (report.shallReportToSquad && place != null && _nextReportHeardTime < currentTime)
        {
            _nextReportHeardTime = currentTime + REPORT_HEARD_FREQUENCY;
            Bot.Squad?.SquadInfo?.ReportEnemyPosition(Enemy, place, false, currentTime, report.movementPlayback);
        }

        return place;
    }

    private float _nextReportHeardTime;
    private float _timeLastHeard;
}
