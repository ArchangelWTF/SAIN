using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses;

public partial class EnemyKnownChecker(EnemyData enemyData)
{
    private readonly Enemy Enemy = enemyData.Enemy;

    private bool _searchWatchUsed;

    public void Init(BotComponent bot)
    {
        bot.BotActivation.BotActiveToggle.OnToggle += BotStateChanged;
    }

    public void TickEnemy(float currentTime, float forgetEnemyTime, bool botSearching)
    {
        bool watching =
            Enemy.EnemyKnown
            && ReferenceEquals(Enemy.Bot.GoalEnemy, Enemy)
            && Enemy.Bot.Squad?.SquadInfo?.Siege.RetainsContact(Enemy.Bot, Enemy.EnemyProfileId, currentTime) == true;
        bool enemyKnown = ShallKnowEnemy(currentTime, forgetEnemyTime, botSearching, watching);
        if (enemyKnown && !watching && Enemy.Bot.Decision.EnemyDecisions.LeaveQuietly(Enemy))
        {
            enemyKnown = false;
        }

        // An unknown contact cannot start a search. Reset the monitors once on
        // transition instead of clearing seven structs every frame for every pair.
        bool monitor = enemyKnown && !watching;
        LastSearchRelease = monitor ? CheckTacticalSearch(currentTime) : null;
        if (!monitor && _searchWatchUsed)
        {
            ClearSearchWatch();
        }

        _searchWatchUsed = monitor;
        bool released = LastSearchRelease != null && Enemy.Events.OnEnemyKnownChanged.Value;
        SetEnemyKnown(enemyKnown && LastSearchRelease == null, currentTime);
        if (released)
        {
            Enemy.Bot.Search.Decider.ReportTacticalSearch(Enemy, LastSearchRelease, 0f, 0f);
        }
    }

    public void Dispose(BotComponent bot)
    {
        bot.BotActivation.BotActiveToggle.OnToggle -= BotStateChanged;
    }

    private void BotStateChanged(bool botActive)
    {
        if (!botActive)
        {
            ClearSearchWatch();
            _searchWatchUsed = false;
            SetEnemyKnown(false, Time.time);
        }
    }

    public void SetEnemyKnown(bool enemyKnown, float currentTime)
    {
        Enemy.Events.OnEnemyKnownChanged.CheckToggle(enemyKnown, currentTime);
    }

    private bool ShallKnowEnemy(float currentTime, float forgetEnemyTime, bool searching, bool watching)
    {
        var places = Enemy.KnownPlaces;
        if (places.LastKnownPlace == null || !Enemy.IsEnemyActive(Enemy))
        {
            return false;
        }

        float timeSinceUpdate = currentTime - places.TimeLastKnownUpdated;

        //if (Enemy.EnemyKnown && Enemy.EnemyPlayer.IsYourPlayer)
        //    Logger.LogDebug($"timesince update [{timeSinceUpdate}]");

        if (timeSinceUpdate > LAST_KNOWN_TIME_UPDATE_UPPER_LIMIT)
        {
            //if (Enemy.EnemyKnown)
            //    Logger.LogDebug("enemy forgotten becuz update too long");

            return false;
        }

        if (watching || timeSinceUpdate <= forgetEnemyTime)
        {
            return true;
        }

        if (searching && BotIsSearchingForMe())
        {
            return true;
        }

        //if (Enemy.EnemyKnown)
        //    Logger.LogDebug($"enemy forgotten. timesinceupdate: {timeSinceUpdate} forgetenemytime: {Bot.Info.ForgetEnemyTime}");

        return false;
    }

    private const float LAST_KNOWN_TIME_UPDATE_UPPER_LIMIT = 400f;

    public bool BotIsSearchingForMe()
    {
        if (Enemy.Events.OnSearch.Value)
        {
            return !Enemy.KnownPlaces.SearchedAllKnownLocations;
        }

        return false;
    }
}
