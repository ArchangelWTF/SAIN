using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

internal static class ScavChecks
{
    internal static void Verify()
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception($"Lighter Scav AI failed: {detail}");
        }

        var bot = new BotComponent();
        var enemy = new Enemy { IsAI = true, EnemyKnown = false };
        bool Idle() => ScavBackground.Eligible(bot) && ScavBackground.Dormant(enemy, 3f);
        var parts = enemy.Vision.EnemyParts;
        Check(!Idle(), "first sample");
        parts.Update(3f);
        Check(Idle() && !parts.HasCachedMiss(2.5f), "miss and clock rewind");

        foreach (var role in Enum.GetValues<WildSpawnType>())
        {
            bot.Info.WildSpawnType = role;
            Check(Idle() == (role == WildSpawnType.assault), role.ToString());
        }
        bot.Info.WildSpawnType = WildSpawnType.assault;
        Action<bool>[] signals =
        [
            b => bot.Info.IsPlayerScav = b,
            b => bot.SAINLayersActive = b,
            b => bot.GoalEnemy = b ? enemy : null,
            b => bot.BotOwner.IsUnderFire = b,
            b => { if (b) bot.EnemyController.KnownEnemies.Add(enemy); else bot.EnemyController.KnownEnemies.Clear(); },
            b => enemy.IsAI = !b,
            b => enemy.EnemyKnown = b,
            b => enemy.IsCurrentEnemy = b,
            b => enemy.IsVisible = b,
            b => enemy.EnemyInfo.IsVisible = b,
            b => enemy.Heard = b,
            b => enemy.Seen = b,
            b => enemy.IsSniper = b,
            b => enemy.KnownPlaces.LastKnownPlace = b ? new EnemyPlace(bot, enemy) : null,
        ];
        foreach (var set in signals)
        {
            set(true);
            Check(!Idle(), "non-idle contact");
            set(false);
            Check(Idle(), "idle contact");
        }

        // A ray received between background updates must wake the target before its flags refresh.
        parts.PartsArray[0].ApplyRaycastHits(default, default, default, default, default, 3f);
        Check(!Idle(), "pending ray");
        parts.Update(3f);
        Check(!Idle() && parts.CanBeSeen, "fresh exposure");
        parts.Update(3.25f);
        Check(!Idle(), "inclusive visibility lifetime");
        parts.Update(3.26f);
        Check(parts.HasCachedMiss(3.26f), "expiration");

        var forward = new Vector3(0, 0, 1);
        Check(ScavBackground.Behind(new(0, 0, -21), forward, 180f), "distant rear contact");
        Check(!ScavBackground.Behind(new(0, 0, -19), forward, 90f), "near contact");
        Check(!ScavBackground.Behind(new(0, 0, -21), forward, 270f), "wide field of view");
        Check(!ScavBackground.Behind(new(21, 0, -1), forward, 180f), "peripheral contact");
        Check(!ScavBackground.Behind(new(0, 0, -21), forward * -1f, 90f), "reacquisition after a turn");
        Console.WriteLine("Passed Scav eligibility, human exclusions, new ray wake-up, expiry and rear sweep checks.");
    }
}
