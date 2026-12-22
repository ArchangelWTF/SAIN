using System.Collections.Generic;
using EFT;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Helpers;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public partial class SAINEnemyController : BotComponentClassBase
{
    private float _nextOpponentSample;

    internal void ObserveVisibleOpponent(Enemy enemy)
    {
        if (enemy.IsCurrentEnemy && !enemy.IsZombie)
        {
            enemy.Events.ObserveVisibleOpponent(enemy.RealDistance, ref _nextOpponentSample);
        }
    }

    public override void Init()
    {
        Events.OnEnemyAdded += EnemyAdded;
        Events.OnEnemyRemoved += EnemyRemoved;
        _listController.Init();
        base.Init();
    }

    public Dictionary<string, Enemy> Enemies
    {
        get { return _listController.Enemies; }
    }

    public HashSet<Enemy> EnemiesArray
    {
        get { return _listController.EnemiesArray; }
    }

    public EnemyList KnownEnemies { get; private set; } = new("Known Enemies");
    public EnemyList EnemiesInLineOfSight { get; private set; } = new("Enemies In LoS");
    public EnemyList VisibleEnemies { get; private set; } = new("Visible Enemies");

    public EnemyControllerEvents Events { get; }

    public bool AtPeace
    {
        get { return Events.OnPeaceChanged.Value && Events.OnPeaceChanged.TimeSinceTrue > 1f; }
    }

    public bool ActiveHumanEnemy
    {
        get { return Events.ActiveHumanEnemyEvent.Value; }
    }

    public bool HumanEnemyInLineofSight
    {
        get { return Events.HumanInLineOfSightEvent.Value; }
    }

    private const float CHANGE_ENEMY_DIST_RATIO_MELEE = 0.9f;
    private const float ZOMBIE_THREAT_DISTANCE = 10f;
    private const float ZOMBIE_STRIKE_DISTANCE = 4f;
    private const float ZOMBIE_HEARD_TIME = 1f;
    private const float ZOMBIE_SWITCH_MARGIN = 1.5f;

    public SAINEnemyController(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyBotActive;
        _listController = new EnemyListController(this);
        Events = new EnemyControllerEvents(this);
    }

    public override void ManualUpdate()
    {
        UpdateEnemies(Bot, UnityEngine.Time.time);
        _listController.ManualUpdate();
        SampleEncounterAngle(UnityEngine.Time.time);
        checkDiscrepency();
        base.ManualUpdate();
    }

    public override void Dispose()
    {
        _listController.Dispose();
        Events.OnEnemyAdded -= EnemyAdded;
        Events.OnEnemyRemoved -= EnemyRemoved;
        KnownEnemies.Clear();
        EnemiesInLineOfSight.Clear();
        VisibleEnemies.Clear();
        base.Dispose();
    }

    public Enemy GetEnemy(string profileID, bool mustBeActive)
    {
        return _listController.GetEnemy(profileID, mustBeActive);
    }

    public Enemy CheckAddEnemy(IPlayer IPlayer)
    {
        return _listController.CheckAddEnemy(IPlayer);
    }

    public void RemoveEnemy(string profileID)
    {
        _listController.RemoveEnemy(profileID);
    }

    public bool IsPlayerAnEnemy(string profileID)
    {
        return _listController.IsPlayerAnEnemy(profileID);
    }

    private void EnemyAdded(Enemy enemy)
    {
        EnemyEvents events = enemy.Events;
        KnownEnemies.Subscribe(ref events.OnEnemyKnownChanged.OnToggle);
        VisibleEnemies.Subscribe(ref events.OnVisionChange.OnToggle);
        events.OnVisionChange.OnToggle += OnThreatVisibility;
        EnemiesInLineOfSight.Subscribe(ref events.OnEnemyLineOfSightChanged.OnToggle);
    }

    private void EnemyRemoved(string profileID, Enemy enemy)
    {
        EnemyEvents events = enemy.Events;
        KnownEnemies.Unsubscribe(ref events.OnEnemyKnownChanged.OnToggle, enemy);
        VisibleEnemies.Unsubscribe(ref events.OnVisionChange.OnToggle, enemy);
        events.OnVisionChange.OnToggle -= OnThreatVisibility;
        EnemiesInLineOfSight.Unsubscribe(ref events.OnEnemyLineOfSightChanged.OnToggle, enemy);
        if (GoalEnemy != null && GoalEnemy == enemy)
        {
            GoalEnemy = null;
        }

        if (LastGoalEnemy != null && LastGoalEnemy == enemy)
        {
            LastGoalEnemy = null;
        }
    }

    public void UpdateEnemies(BotComponent bot, float currentTime)
    {
        List<IPlayer> Allies = bot.BotOwner?.BotsGroup?.Allies;
        if (Allies == null)
        {
#if DEBUG
            Logger.LogError($"[{bot.name}] No Allies List!");
#endif
            return;
        }

        bool searching = bot.Decision.CurrentCombatDecision == ECombatDecision.Search;
        float forgetEnemyTime = bot.Info.ForgetEnemyTime;
        bool lighter = GlobalSettings.General.Performance.LighterScavAI && ScavBackground.Eligible(bot);
        foreach (Enemy Enemy in EnemiesArray)
        {
            if (!Enemy.CheckValid())
            {
                _invalidIdsToRemove.Add(Enemy.EnemyProfileId);
                continue;
            }

            if (Allies.Contains(Enemy.EnemyPlayer))
            {
#if DEBUG
                if (SAINPlugin.DebugMode)
                {
                    Logger.LogWarning(
                        $"{Enemy.EnemyPlayer.name} is an ally of {Bot.Player.name} and will be removed from its enemies collection"
                    );
                }
#endif

                _allyIdsToRemove.Add(Enemy.EnemyProfileId);
                continue;
            }

            // Use the existing 4 Hz angle deadline for unknown AI. Keep validation, hostility
            // changes and all newly completed vision work ahead of the early exit.
            if (lighter && !Enemy.Vision.Angles.IsDue(currentTime) && ScavBackground.Dormant(Enemy, currentTime))
            {
                // Sound localization and flashlight checks still need the latest geometry.
                Enemy.UpdateDistAndDirection();
                continue;
            }

            Enemy.TickEnemy(currentTime, forgetEnemyTime, searching);
        }

        if (_invalidIdsToRemove.Count > 0)
        {
            foreach (var id in _invalidIdsToRemove)
            {
                RemoveEnemy(id);
            }
#if DEBUG
            Logger.LogWarning($"Removed {_invalidIdsToRemove.Count} Invalid Enemies");
#endif
            _invalidIdsToRemove.Clear();
        }

        if (_allyIdsToRemove.Count > 0)
        {
            foreach (var id in _allyIdsToRemove)
            {
                RemoveEnemy(id);
            }
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                Logger.LogWarning($"Removed {_allyIdsToRemove.Count} allies");
            }
#endif
            _allyIdsToRemove.Clear();
        }
    }

    public Enemy GoalEnemy
    {
        get { return _goalEnemy; }
        private set
        {
            if (value == _goalEnemy)
            {
                return;
            }

            if (value != null)
            {
                if (value.LastKnownPosition == null)
                {
                    //Logger.LogError($"Bot: [{Bot.name}] cant set enemy [{value.EnemyName}] with null last known![Timesinceseen {value.TimeSinceSeen}: timesinceheard{value.TimeSinceHeard}] [IsAlive:{value.EnemyPlayer?.HealthController.IsAlive} : IsSainBot:[{value.EnemyPlayerComponent?.IsSAINBot}]]");
                    return;
                }
            }

            LastGoalEnemy = _goalEnemy;
            _goalEnemy = value;
            if (
                !TacticalRoleScope.AllowsOpponent(Bot, value?.EnemyPlayer)
                && LastGoalEnemy?.EnemyPlayer is { } previous
                && TacticalRoleScope.Supports(Bot, previous)
                && TacticalIntegration.Allows(Bot)
            )
            {
                Bot.LeaveTacticalContact();
            }

            Events.EnemyChanged(value, LastGoalEnemy);
        }
    }

    public Enemy LastGoalEnemy { get; private set; }

    public Enemy ChooseEnemy()
    {
        if (KnownEnemies.Count == 0)
        {
            ClearEnemy();
        }
        else
        {
            GoalEnemy = SelectEnemy();
            setGoalEnemy(GoalEnemy?.EnemyInfo);
        }

        return GoalEnemy;
    }

    public void ClearEnemy()
    {
        GoalEnemy = null;
        setGoalEnemy(null);
    }

    private readonly List<Enemy> _preAllocList = [];

    // A zombie this close reaches the bot in a second or two, so it beats any target further away
    private Enemy FindCloseZombie()
    {
        Enemy closest = null;
        float closestDistance = float.MaxValue;
        foreach (Enemy enemy in KnownEnemies)
        {
            if (!enemy.IsZombie || enemy.LastKnownPosition == null)
            {
                continue;
            }

            float distance = enemy.KnownDistance;
            bool threat = enemy.IsVisible
                ? distance < ZOMBIE_THREAT_DISTANCE
                : distance < ZOMBIE_STRIKE_DISTANCE && enemy.TimeSinceLastKnownUpdated < ZOMBIE_HEARD_TIME;
            // The current target keeps a margin so two zombies at about the same range don't swap every tick
            float ranked = enemy == _goalEnemy ? distance - ZOMBIE_SWITCH_MARGIN : distance;
            if (threat && ranked < closestDistance)
            {
                closest = enemy;
                closestDistance = ranked;
            }
        }

        return closest;
    }

    private Enemy SelectEnemy()
    {
        Enemy closeZombie = FindCloseZombie();
        if (Bot.Decision.DogFightDecision.CheckShallDogFight(KnownEnemies, out Enemy dogFightEnemy))
        {
            _chosenThreat = null;
            return closeZombie != null && closeZombie.KnownDistance < dogFightEnemy.KnownDistance ? closeZombie : dogFightEnemy;
        }

        if (closeZombie != null)
        {
            _chosenThreat = null;
            return closeZombie;
        }

        if (PrioritizeThreat() is { } tacticalEnemy)
        {
            return tacticalEnemy;
        }

        const float CHANGE_ENEMY_DIST_RATIO_SHOOTER = 0.75f;
        const float CHANGE_ENEMY_DIST_RATIO_NON_SHOOTER = 0.33f;
        const float CHANGE_ENEMY_KNOWN_KNOWN_DIST_RATIO = 0.5f;
        const float CHANGE_ENEMY_KNOWN_SHOT_AT_ME_DIST_RATIO = 0.5f;
        const float MAX_DISTANCE_NON_ENGAGED_PRIORITIZE_DIST = 50f;

        if (
            _goalEnemy != null
            && (
                !_goalEnemy.CheckValid()
                || !Enemy.IsEnemyActive(_goalEnemy)
                || !_goalEnemy.EnemyKnown
                || _goalEnemy.LastKnownPosition == null
            )
        )
        {
            LastGoalEnemy = _goalEnemy;
            _goalEnemy = null;
        }

        if (VisibleEnemies.Count > 0)
        {
            if (PrefersMelee())
            {
                return SelectMeleeEnemy();
            }

            var visible = SelectVisibleEnemy(CHANGE_ENEMY_DIST_RATIO_SHOOTER, CHANGE_ENEMY_DIST_RATIO_NON_SHOOTER);
            if (visible == null || !visible.DeferredPost)
            {
                return visible;
            }

            // A deferred post may still be visible while another contact is known.
            foreach (var other in VisibleEnemies)
            {
                if (other != null && !other.DeferredPost)
                {
                    return other;
                }
            }
        }

        if (Bot.Medical.TimeSinceShot < 2f)
        {
            Enemy enemy = Bot.Medical.HitByEnemy.EnemyWhoLastShotMe;
            if (enemy != null && enemy.LastKnownPosition != null && KnownEnemies.Contains(enemy))
            {
                return enemy;
            }
        }

        //
        //if (BotOwner.Memory.IsUnderFire)
        //{
        //    Enemy enemy = Bot.Memory.LastUnderFireEnemy;
        //    if (enemy != null && KnownEnemies.Contains(enemy))
        //    {
        //        return enemy;
        //    }
        //}

        if (_goalEnemy != null)
        {
            if (_goalEnemy.Events.OnSearch.Value)
            {
                return _goalEnemy;
            }

            var decision = Bot.Decision.CurrentCombatDecision;
            switch (decision)
            {
                case ECombatDecision.SeekCover:
                case ECombatDecision.Retreat:
                case ECombatDecision.RunAway:
                case ECombatDecision.ShiftCover:
                case ECombatDecision.FightZombies:
                case ECombatDecision.None:
                    break;

                default:
                    return _goalEnemy;
            }
        }

        List<Enemy> seenEnemies = _preAllocList;
        KnownEnemies.FilterByPredicateNonAlloc(seenEnemies, x => x.Seen);
        if (seenEnemies.Count > 0)
        {
            seenEnemies.Sort((x, y) => x.TimeSinceSeen.CompareTo(y.TimeSinceSeen));
            foreach (Enemy seenEnemy in seenEnemies)
            {
                if (seenEnemy.IsShooter() && (seenEnemy.Status.ShotAtMe || seenEnemy.Status.ShotMe))
                {
                    return seenEnemy;
                }
            }

            return seenEnemies[0];
        }

        KnownEnemies.SortBy(EnemyList.EBotListSortType.ByLastKnownDistance);
        Enemy closestKnownEnemy = KnownEnemies[0];
        if (_goalEnemy == null)
        {
            return closestKnownEnemy;
        }

        if (_goalEnemy == closestKnownEnemy)
        {
            return closestKnownEnemy;
        }

        for (int i = 0; i < KnownEnemies.Count; i++)
        {
            Enemy knownEnemy = KnownEnemies[i];
            if (knownEnemy.KnownPlaces.BotDistanceFromLastKnown <= MAX_DISTANCE_NON_ENGAGED_PRIORITIZE_DIST)
            {
                return knownEnemy;
            }

            if (knownEnemy.KnownPlaces.EnemyDistanceFromLastKnown < CHANGE_ENEMY_KNOWN_KNOWN_DIST_RATIO * _goalEnemy.RealDistance)
            {
                return closestKnownEnemy;
            }
        }

        List<Enemy> enemiesWhoEngagedMe = _preAllocList;
        KnownEnemies.FilterByPredicateNonAlloc(enemiesWhoEngagedMe, x => x.Status.ShotAtMe || x.Status.ShotMe);
        if (enemiesWhoEngagedMe.Count > 0)
        {
            Enemy lastEngagedEnemy = enemiesWhoEngagedMe[0];
            if (_goalEnemy == null)
            {
                return lastEngagedEnemy;
            }

            if (_goalEnemy == lastEngagedEnemy)
            {
                return lastEngagedEnemy;
            }

            for (int i = 0; i < enemiesWhoEngagedMe.Count; i++)
            {
                Enemy engagedEnemy = enemiesWhoEngagedMe[i];
                if (
                    engagedEnemy.KnownPlaces.EnemyDistanceFromLastKnown
                    < CHANGE_ENEMY_KNOWN_SHOT_AT_ME_DIST_RATIO * _goalEnemy.RealDistance
                )
                {
                    return engagedEnemy;
                }
            }
        }

        return closestKnownEnemy;
    }

    private bool PrefersMelee()
    {
        return BotOwner.WeaponManager?.IsMelee == true
            || Bot.Info.Profile.WildSpawnType is WildSpawnType.bossTagilla or WildSpawnType.bossTagillaAgro;
    }

    private Enemy SelectMeleeEnemy()
    {
        if (VisibleEnemies.Count > 1)
        {
            VisibleEnemies.SortBy(EnemyList.EBotListSortType.ByRealDistance);
        }

        Enemy closestVisibleEnemy = VisibleEnemies[0];

        if (_goalEnemy == null || _goalEnemy == closestVisibleEnemy || !VisibleEnemies.Contains(_goalEnemy))
        {
            return closestVisibleEnemy;
        }

        if (closestVisibleEnemy.RealDistance < CHANGE_ENEMY_DIST_RATIO_MELEE * _goalEnemy.RealDistance)
        {
            return closestVisibleEnemy;
        }

        return _goalEnemy;
    }

    private Enemy SelectVisibleEnemy(float CHANGE_ENEMY_DIST_RATIO_SHOOTER, float CHANGE_ENEMY_DIST_RATIO_NON_SHOOTER)
    {
        if (VisibleEnemies.Count > 1)
        {
            VisibleEnemies.SortBy(EnemyList.EBotListSortType.ByRealDistance);
        }

        Enemy closestVisibleEnemy = VisibleEnemies[0];

        if (_goalEnemy == null)
        {
            return closestVisibleEnemy;
        }

        List<Enemy> visibleShooters = _preAllocList;
        VisibleEnemies.FilterByPredicateNonAlloc(visibleShooters, x => x.IsShooter());
        if (visibleShooters.Count > 0)
        {
            // Zombies close enough to matter were taken before this point
            if (_goalEnemy.IsZombie || closestVisibleEnemy.IsZombie)
            {
                foreach (Enemy shooter in visibleShooters)
                {
                    if (shooter.Status.ShotMeRecently || shooter.Status.ShotAtMeRecently)
                    {
                        return shooter;
                    }
                }
            }

            Enemy visibleShooter = visibleShooters[0];
            if (
                closestVisibleEnemy != visibleShooter
                && closestVisibleEnemy.RealDistance < CHANGE_ENEMY_DIST_RATIO_NON_SHOOTER * visibleShooter.RealDistance
            )
            {
                return closestVisibleEnemy;
            }

            if (visibleShooter == _goalEnemy)
            {
                return _goalEnemy;
            }
            else if (visibleShooter.RealDistance < CHANGE_ENEMY_DIST_RATIO_SHOOTER * _goalEnemy.RealDistance)
            {
                return visibleShooter;
            }
        }

        for (int i = 0; i < VisibleEnemies.Count; i++)
        {
            Enemy visibleEnemy = VisibleEnemies[i];
            if (visibleEnemy == _goalEnemy)
            {
                return _goalEnemy;
            }
            else if (visibleEnemy.RealDistance < CHANGE_ENEMY_DIST_RATIO_SHOOTER * _goalEnemy.RealDistance)
            {
                return visibleEnemy;
            }
        }

        return closestVisibleEnemy;
    }

    private void setGoalEnemy(EnemyInfo enemyInfo)
    {
        if (enemyInfo != null)
        {
            BotOwner.Memory.IsPeace = false;
        }

        if (BotOwner.Memory.GoalEnemy != enemyInfo)
        {
            try
            {
                BotOwner.Memory.GoalEnemy = enemyInfo;
            }
            catch
            {
                // Sometimes bsg code throws an error here :D
            }
        }
    }

    private void checkDiscrepency()
    {
        EnemyInfo goalEnemy = BotOwner.Memory.GoalEnemy;
        if (goalEnemy != null && GoalEnemy == null)
        {
            //if (_nextLogTime < Time.time)
            //{
            //_nextLogTime = Time.time + 1f;

            //Logger.LogError("Bot's Goal Enemy is not null, but SAIN enemy is null.");
            if (goalEnemy.Person == null)
            {
                //Logger.LogError("Bot's Goal Enemy Person is null");
                return;
            }

            if (goalEnemy.ProfileId == Bot.ProfileId)
            {
                //Logger.LogError("goalEnemy.ProfileId == SAINBot.ProfileId");
                return;
            }

            if (goalEnemy.ProfileId == Bot.Player.ProfileId)
            {
                //Logger.LogError("goalEnemy.ProfileId == SAINBot.Player.ProfileId");
                return;
            }

            if (goalEnemy.ProfileId == Bot.BotOwner.ProfileId)
            {
                //Logger.LogError("goalEnemy.ProfileId == SAINBot.Player.ProfileId");
                return;
            }

            Bot.EnemyController.CheckAddEnemy(goalEnemy.Person);
            //}
        }
    }

    private Enemy _goalEnemy;

    private readonly List<string> _allyIdsToRemove = [];
    private readonly List<string> _invalidIdsToRemove = [];

    private readonly EnemyListController _listController;
}
