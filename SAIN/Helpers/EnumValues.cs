using System;
using System.Collections.Generic;
using EFT;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Helpers;

internal static class EnumValues
{
    internal static class WildSpawn
    {
        static WildSpawn()
        {
            Bosses = CheckAdd("boss");
            Followers = CheckAdd("follower");
        }

        private static List<WildSpawnType> CheckAdd(string search)
        {
            var list = new List<WildSpawnType>();
            foreach (WildSpawnType type in GetEnum<WildSpawnType>())
            {
                if (type.ToString().ToLower().StartsWith(search))
                {
                    list.Add(type);
                }
            }

            return list;
        }

        public static bool IsScav(WildSpawnType type)
        {
            return Array.IndexOf(Scavs, type) >= 0;
        }

        public static bool IsGoons(WildSpawnType type)
        {
            return Array.IndexOf(Goons, type) >= 0;
        }

        public static bool IsNormalBoss(WildSpawnType type)
        {
            return Array.IndexOf(NormalBosses, type) >= 0;
        }

        public static bool IsNormalFollower(WildSpawnType type)
        {
            return Array.IndexOf(NormalFollowers, type) >= 0;
        }

        public static bool IsLabyrinthBot(WildSpawnType type)
        {
            return Array.IndexOf(LabyrinthBots, type) >= 0;
        }

        public static bool IsSpecialBot(WildSpawnType type)
        {
            return Array.IndexOf(SpecialBots, type) >= 0;
        }

        public static bool IsAlwaysVanilla(WildSpawnType type)
        {
            return type.IsInfected() || System.Array.IndexOf(AlwaysVanilla, type) >= 0;
        }

        // The game gives these roles brains SAIN registers no layers on, so SAIN must never take them over.
        public static WildSpawnType[] AlwaysVanilla =
        [
            WildSpawnType.marksman,
            WildSpawnType.bossBoarSniper,
            WildSpawnType.bossZryachiy,
            WildSpawnType.followerZryachiy,
            WildSpawnType.peacefullZryachiyEvent,
            WildSpawnType.ravangeZryachiyEvent,
            WildSpawnType.sectactPriestEvent,
            WildSpawnType.shooterBTR,
        ];

        // Every role the game puts on the Assault or CursAssault brain, plus assaultGroup on the PMC brain.
        public static WildSpawnType[] Scavs =
        [
            WildSpawnType.assault,
            WildSpawnType.assaultGroup,
            WildSpawnType.cursedAssault,
            WildSpawnType.followerTest,
            WildSpawnType.test,
            WildSpawnType.spiritWinter,
            WildSpawnType.spiritSpring,
            WildSpawnType.peacemaker,
            WildSpawnType.skier,
        ];

        public static WildSpawnType[] Goons = [WildSpawnType.bossKnight, WildSpawnType.followerBigPipe, WildSpawnType.followerBirdEye];

        public static WildSpawnType[] LabyrinthBots =
        [
            WildSpawnType.bossTagillaAgro,
            WildSpawnType.bossKillaAgro,
            WildSpawnType.tagillaHelperAgro,
        ];

        public static WildSpawnType[] SpecialBots = [WildSpawnType.crazyAssaultEvent, WildSpawnType.gifter];

        public static List<WildSpawnType> Bosses;
        public static List<WildSpawnType> Followers;

        public static WildSpawnType[] NormalBosses =
        [
            WildSpawnType.bossBully,
            WildSpawnType.bossGluhar,
            WildSpawnType.bossKojaniy,
            WildSpawnType.bossSanitar,
            WildSpawnType.bossTagilla,
            WildSpawnType.bossTest,
            WildSpawnType.bossKilla,
            WildSpawnType.bossBoar,
            WildSpawnType.bossKolontay,
            WildSpawnType.bossPartisan,
        ];

        public static WildSpawnType[] NormalFollowers =
        [
            WildSpawnType.followerBully,
            WildSpawnType.followerGluharAssault,
            WildSpawnType.followerGluharSecurity,
            WildSpawnType.followerGluharScout,
            WildSpawnType.followerGluharSnipe,
            WildSpawnType.followerKojaniy,
            WildSpawnType.followerSanitar,
            WildSpawnType.followerTagilla,
            WildSpawnType.followerBoar,
            WildSpawnType.followerBoarClose1,
            WildSpawnType.followerBoarClose2,
            WildSpawnType.followerKolontayAssault,
            WildSpawnType.followerKolontaySecurity,
        ];
    }

    public static T Parse<T>(string value)
    {
        return (T)Enum.Parse(typeof(T), value);
    }

    public static readonly BotDifficulty[] Difficulties =
    [
        BotDifficulty.easy,
        BotDifficulty.normal,
        BotDifficulty.hard,
        BotDifficulty.impossible,
    ];

    public static EWeaponClass ParseWeaponClass(string weaponClass)
    {
        if (Enum.TryParse(weaponClass, out EWeaponClass result))
        {
            return result;
        }

        Logger.LogError($"Weapon Class [{weaponClass}] does not exist in IWeaponClass Enum!");
        return EWeaponClass.Default;
    }

    public static T TryParse<T>(string _string)
        where T : struct, Enum
    {
        if (Enum.TryParse(_string, out T result))
        {
            return result;
        }

        Logger.LogError($"[{_string}] does not exist in [{typeof(T)}] Enum!");
        return default;
    }

    public static T[] GetEnum<T>()
    {
        return EnumCache<T>.Values;
    }

    private static class EnumCache<T>
    {
        public static readonly T[] Values = (T[])Enum.GetValues(typeof(T));
    }
}
