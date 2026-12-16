using System;
using System.Collections.Generic;
using System.Reflection;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Components;
using SAIN.Helpers;
using SAIN.Layers;
using SAIN.Layers.Combat.Run;
using SAIN.Layers.Combat.Solo;
using SAIN.Layers.Combat.Squad;
using SAIN.Layers.Flashed;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.GlobalSettings.Categories;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using static SAIN.Helpers.EnumValues;

namespace SAIN;

public static class BigBrainHandler
{
    public const bool INCLUDE_RAIDER_BRAIN_FOR_PMCS = true;

    private static readonly string[] _commonVanillaLayersToRemove =
    [
        "GroupForce", // Used by Cursed Scavs, Rogues, and Oni (event) Cultist
        "AdvAssaultTarget",
        "Simple Target",
        "Pmc", // Used by Raiders, Bloodhounds, and Scav groups
        "AssaultHaveEnemy",
        "PushAndSup", // Used by Scavs and Shadow of Tagilla's followers
        "Pursuit",
        "Kill logic",
    ];

    private static readonly string[] _commonVanillaBossAndFollowerLayersToRemove =
    [
        "BirdEyeFight", // Used by Birdeye and Ghost (event) Cultist
        "BossSanitarFight", // Used by Sanitar and Harbinger (event) Cultist
        "SanitarGoal", // Used by Sanitar and his followers
        "TagillaAmbush", // Used by Tagilla and his followers
        "TagillaMain", // Used by Tagilla and his followers
        "BoarGrenadeDanger", // Used by Kaban and his followers
        "HoldOrCoverF", // Used by Cultists and Gluhar's followers
        "SecurityGluhar", // Used by Gluhar and his followers
        "HoldNearBoss", // Used by Gluhar's and Kollontay's followers
        "Kln_NIMH", // Used by Kollontay and his followers
        "KlnTrg", // Used by Kollontay and his followers
        "Kojaniy Target", // Used by Shturman and his followers
    ];

    private static readonly List<Type> _SAINLayers = [];
    private static readonly List<string> _SAINLayerNames = [];

    public static List<string> SAINLayerNames
    {
        get { return FindAllSAINLayers(); }
    }

    public static List<Type> SAINLayers
    {
        get
        {
            if (_SAINLayers.Count == 0)
            {
                Type[] allTypes = typeof(SAINPlugin).Assembly.GetTypes();
                for (int i = 0; i < allTypes.Length; i++)
                {
                    Type type = allTypes[i];
                    if (type.IsSubclassOf(typeof(SAINLayer)))
                    {
                        _SAINLayers.Add(type);
                    }
                }
            }

            return _SAINLayers;
        }
    }

    private static bool _toggleAfterRaid;

    public static void Init()
    {
        BrainAssignment.Init();
        PresetHandler.OnPresetUpdated += PresetUpdated;
        GameWorld.OnDispose += RaidEnded;
    }

    // BigBrain applies layer changes to live bots at once, and live bots keep the component they spawned with, so a raid in progress waits for its end.
    private static void PresetUpdated(SAINPresetClass preset)
    {
        if (BotManagerComponent.Instance != null)
        {
            _toggleAfterRaid = true;
            return;
        }

        BrainAssignment.ReapplyVanillaToggles();
    }

    private static void RaidEnded()
    {
        if (_toggleAfterRaid)
        {
            _toggleAfterRaid = false;
            BrainAssignment.ReapplyVanillaToggles();
        }
    }

    private static List<string> FindAllSAINLayers()
    {
        if (_SAINLayerNames.Count != 0)
        {
            return _SAINLayerNames;
        }

        foreach (Type layerType in SAINLayers)
        {
            FieldInfo nameFieldInfo = layerType.GetField("Name", BindingFlags.Public | BindingFlags.Static);
            if (nameFieldInfo == null)
            {
                Logger.LogError(
                    $"{layerType.Name} does not have a public static Name field. This is required for enabling vanilla layers!"
                );
                continue;
            }

            _SAINLayerNames.Add((string)nameFieldInfo.GetValue(null));
        }

        return _SAINLayerNames;
    }

    public static class BrainAssignment
    {
        // A brain can be shared with a role that must stay vanilla, such as infectedTagilla on the Tagilla brain.
        private static readonly List<WildSpawnType> _sainRoles = FindSAINRoles();

        public static VanillaBotSettings AppliedVanillaBots { get; } = new();

        private static List<WildSpawnType> FindSAINRoles()
        {
            List<WildSpawnType> roles = [];
            foreach (WildSpawnType role in Enum.GetValues(typeof(WildSpawnType)))
            {
                if (!WildSpawn.IsAlwaysVanilla(role))
                {
                    roles.Add(role);
                }
            }

            return roles;
        }

        public static void Init()
        {
            BrainManager.AddCustomLayer(typeof(MagazineRecoveryLayer), new() { "PMC", "PmcUsec", "PmcBear", "Assault", "Killa" }, 20);
            BrainManager.AddCustomLayer(typeof(AfterContactLayer), new() { "PMC", "PmcUsec", "PmcBear", "Assault", "Killa" }, 21);
            AddCustomLayersToPMCs();
            AddCustomLayersToScavs();
            AddCustomLayersToRaiders([WildSpawnType.pmcBot]);
            AddCustomLayersToRogues();
            AddCustomLayersToBloodHounds();
            AddCustomLayersToNormalBosses();
            AddCustomLayersToNormalFollowers();
            AddCustomLayersToGoons();
            AddCustomLayersToLabyrinthBots();
            AddCustomLayersToCultists();
            AddCustomLayersToSpecialBots();

            ToggleVanillaLayersForPMCs(false);
            ToggleVanillaLayersForAllBots();

            ApplyModdedBotLayers();
        }

        public static void ReapplyVanillaToggles()
        {
            ToggleVanillaLayersForAllBots();
            // A restore for a whole category also drops the modded exclusions that share its brains.
            ForEachModdedBotType((_, brains, layers, roles) => ToggleVanillaLayers(brains, layers, roles, false));
        }

        /// <summary>
        /// Attaches SAIN's layers to bot types registered by other mods through the server interop
        /// </summary>
        public static void ApplyModdedBotLayers()
        {
            ForEachModdedBotType(
                (botType, brains, layers, roles) =>
                {
                    AddCustomLayersToBrainsAndRoles(brains, roles, false);
                    ToggleVanillaLayers(brains, layers, roles, false);
                    Logger.LogInfo($"[SAIN] Applied SAIN layers to modded bot '{botType.Name}' ({botType.WildSpawnType}).");
                }
            );
        }

        private static void ForEachModdedBotType(Action<BotType, List<string>, List<string>, List<WildSpawnType>> action)
        {
            foreach (BotType botType in BotTypeDefinitions.BotTypesList)
            {
                List<string> brains = botType.BrainsToApply;
                if (brains == null || brains.Count == 0)
                {
                    if (string.IsNullOrEmpty(botType.BaseBrain))
                    {
                        continue;
                    }

                    brains = [botType.BaseBrain];
                }

                List<string> layers = [.. _commonVanillaLayersToRemove];

                if (botType.LayersToRemove != null)
                {
                    layers.AddRange(botType.LayersToRemove);
                }

                action(botType, brains, layers, [botType.WildSpawnType]);
            }
        }

        public static void ToggleVanillaLayersForAllBots()
        {
            VanillaBotSettings settings = VanillaBotSettings;
            ToggleVanillaLayersForScavs(settings.VanillaScavs);
            ToggleVanillaLayersForRogues(settings.VanillaRogues);
            ToggleVanillaLayersForRaiders([WildSpawnType.pmcBot], settings.VanillaRaiders);
            ToggleVanillaLayersForBloodHounds(settings.VanillaBloodHounds);
            ToggleVanillaLayersForNormalBosses(settings.VanillaBosses);
            ToggleVanillaLayersForNormalFollowers(settings.VanillaFollowers);
            ToggleVanillaLayersForGoons(settings.VanillaGoons);
            ToggleVanillaLayersForLaybrinthBots(settings.VanillaLabyrinthBots);
            ToggleVanillaLayersForCultists(settings.VanillaCultists);
            ToggleVanillaLayersForSpecialBots(settings.VanillaSpecialBots);
            CloneSettingsClass.CopyFields(settings, AppliedVanillaBots);
        }

        public static void ToggleVanillaLayersForScavs(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.Scavs);

            List<string> LayersToToggle = ["Help", "AssaultEnemyFar", .. _commonVanillaLayersToRemove];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);

            ToggleVanillaLayersForRaiders([WildSpawnType.assaultGroup], useVanillaLayers);
        }

        public static void ToggleVanillaLayersForRaiders(List<WildSpawnType> roles, bool useVanillaLayers)
        {
            List<string> brainList = [nameof(EBrain.PMC)];

            List<string> LayersToToggle =
            [
                "AssaultEnemyFar", // Used by Raiders and Scav groups
                .. _commonVanillaLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, roles, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForSpecialBots(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.SpecialBots);

            List<string> LayersToToggle =
            [
                "ObdolbosFight", // Used by crazy event Scavs
                .. _commonVanillaLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForRogues(bool useVanillaLayers)
        {
            List<string> brainList = [nameof(EBrain.ExUsec)];

            List<string> LayersToToggle = [.. _commonVanillaLayersToRemove];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForBloodHounds(bool useVanillaLayers)
        {
            List<string> brainList = [nameof(EBrain.ArenaFighter)];

            List<string> LayersToToggle = [.. _commonVanillaLayersToRemove];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);

            ToggleVanillaLayersForRaiders([WildSpawnType.arenaFighterEvent], useVanillaLayers);
        }

        public static void ToggleVanillaLayersForLaybrinthBots(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.LabyrinthBots);

            List<string> LayersToToggle =
            [
                "KillaAgro", // Used by Vengeful Killa
                "TagillaAgro", // Used by Shadow of Tagilla
                .. _commonVanillaLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForCultists(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.Cultists);

            List<string> LayersToToggle =
            [
                "Run&Strike", // Used by Cultist followers
                "MeleeS_IN", // Used by Cultist followers
                "R&H_OUT", // Used by Cultist priests
                "SupShootSect_IN", // Used by Cultist followers
                .. _commonVanillaLayersToRemove,
                .. _commonVanillaBossAndFollowerLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForNormalBosses(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.NormalBosses);

            List<string> LayersToToggle =
            [
                "PrtFMN", // Used by Partisan
                "PrtPst", // Used by Partisan
                "PrtZrSvg", // Used by Partisan
                "PrtFight", // Used by Partisan
                "PrtBadTrg", // Used by Partisan
                "PrtMany", // Used by Partisan
                "PrtStalk", // Used by Partisan
                "HoldOrCoverT", // Used by Partisan
                "BossBoarFight", // Used by Kaban
                "BossGlFight", // Used by Gluhar
                "KojaniyB_Enemy", // Used by Shturman
                "Bully Layer", // Used by Reshala
                "KlnSolo", // Used by Kollontay
                "KolontayFight", // Used by Kollontay
                .. _commonVanillaLayersToRemove,
                .. _commonVanillaBossAndFollowerLayersToRemove,
            ];
            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForNormalFollowers(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.NormalFollowers);

            List<string> LayersToToggle =
            [
                "BoarStationary", // Used by Kaban's followers
                "BoarPatrol", // Used by Kaban's followers
                "BoarClPatrol", // Used by Kaban's followers
                "FBoarFght", // Used by Kaban's followers
                "SecurityKln", // Used by Kollontay's followers
                "KlnForceAtk", // Used by Kollontay's followers
                "KolontayAP", // Used by Kollontay's followers
                "FolKojEnemy", // Used by Shturman's followers
                "GluharKilla", // Used by Gluhar's followers
                "GluhAssKilla", // Used by Gluhar's followers
                "FlGlScout", // Used by Gluhar's followers
                "GlGoal", // Used by Gluhar's followers
                "FlSanFight", // Used by Sanitar's followers
                "TagillaFollower", // Used by Tagilla's followers
                "Follower bully", // Used by Reshala's followers
                .. _commonVanillaLayersToRemove,
                .. _commonVanillaBossAndFollowerLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForGoons(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.Goons);

            List<string> LayersToToggle =
            [
                "KnightFight", // Used by Knight
                "Assault Building", // Used by Knight, Big Pipe, and Birdeye
                "Enemy Building", // Used by Knight, Big Pipe, and Birdeye
                "BirdHold", // Used by Birdeye
                .. _commonVanillaLayersToRemove,
                .. _commonVanillaBossAndFollowerLayersToRemove,
            ];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);
        }

        public static void ToggleVanillaLayersForPMCs(bool useVanillaLayers)
        {
            List<string> brainList = GetBrainList(AIBrains.PMCs);

            List<string> LayersToToggle = ["PmcBear", "PmcUsec", .. _commonVanillaLayersToRemove];

            ToggleVanillaLayers(brainList, LayersToToggle, useVanillaLayers);

            if (INCLUDE_RAIDER_BRAIN_FOR_PMCS)
            {
                ToggleVanillaLayersForRaiders([WildSpawnType.pmcBEAR, WildSpawnType.pmcUSEC], useVanillaLayers);
            }
        }

        public static void AddCustomLayersToBrains(List<string> brainList, bool withExtract)
        {
            AddCustomLayersToBrainsAndRoles(brainList, _sainRoles, withExtract);
        }

        public static void AddCustomLayersToBrainsAndRoles(List<string> brainList, List<WildSpawnType> roles, bool withExtract)
        {
            var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.Layers;

            BrainManager.AddCustomLayer(typeof(DebugLayer), brainList, 99, roles);
            BrainManager.AddCustomLayer(typeof(SAINAvoidThreatLayer), brainList, 80, roles);
            BrainManager.AddCustomLayer(typeof(SAINFlashedLayer), brainList, 85, roles);
            BrainManager.AddCustomLayer(typeof(CombatSquadLayer), brainList, settings.SAINCombatSquadLayerPriority, roles);
            BrainManager.AddCustomLayer(typeof(CombatSoloLayer), brainList, settings.SAINCombatSoloLayerPriority, roles);

            if (withExtract)
            {
                BrainManager.AddCustomLayer(typeof(ExtractLayer), brainList, settings.SAINExtractLayerPriority, roles);
            }
        }

        private static void ToggleVanillaLayers(List<string> brainNames, List<string> layerNames, bool useVanillaLayers)
        {
            ToggleVanillaLayers(brainNames, layerNames, _sainRoles, useVanillaLayers);
        }

        private static void ToggleVanillaLayers(
            List<string> brainNames,
            List<string> layerNames,
            List<WildSpawnType> roles,
            bool useVanillaLayers
        )
        {
            if (useVanillaLayers)
            {
                BrainManager.RemoveLayers(SAINLayerNames, brainNames, roles);
                BrainManager.RestoreLayers([.. layerNames, "Exfiltration"], brainNames, roles);
            }
            else
            {
                CheckExtractEnabled(layerNames);

                BrainManager.RestoreLayers(SAINLayerNames, brainNames, roles);
                BrainManager.RemoveLayers(layerNames, brainNames, roles);
            }
        }

        private static void AddCustomLayersToPMCs()
        {
            AddCustomLayersToBrains(GetBrainList(AIBrains.PMCs), true);

            if (INCLUDE_RAIDER_BRAIN_FOR_PMCS)
            {
                AddCustomLayersToRaiders([WildSpawnType.pmcBEAR, WildSpawnType.pmcUSEC]);
            }
        }

        private static void AddCustomLayersToScavs()
        {
            AddCustomLayersToBrains(GetBrainList(AIBrains.Scavs), true);
            AddCustomLayersToRaiders([WildSpawnType.assaultGroup]);
        }

        private static void AddCustomLayersToRaiders(List<WildSpawnType> roles)
        {
            AddCustomLayersToBrainsAndRoles([nameof(EBrain.PMC)], roles, true);
        }

        private static void AddCustomLayersToSpecialBots()
        {
            AddCustomLayersToBrains(GetBrainList(AIBrains.SpecialBots), true);
        }

        private static void AddCustomLayersToLabyrinthBots()
        {
            AddCustomLayersToBrains(GetBrainList(AIBrains.LabyrinthBots), true);
        }

        private static void AddCustomLayersToCultists()
        {
            List<string> brainList = GetBrainList(AIBrains.Cultists);

            BrainManager.AddCustomLayer(typeof(DebugLayer), brainList, 150, _sainRoles);
            BrainManager.AddCustomLayer(typeof(SAINAvoidThreatLayer), brainList, 118, _sainRoles);
            BrainManager.AddCustomLayer(typeof(SAINFlashedLayer), brainList, 123, _sainRoles);
            BrainManager.AddCustomLayer(typeof(ExtractLayer), brainList, 108, _sainRoles);
            BrainManager.AddCustomLayer(typeof(CombatSquadLayer), brainList, 104, _sainRoles);
            BrainManager.AddCustomLayer(typeof(CombatSoloLayer), brainList, 102, _sainRoles);
        }

        private static void AddCustomLayersToRogues()
        {
            AddCustomLayersToBrains([nameof(EBrain.ExUsec)], true);
        }

        private static void AddCustomLayersToBloodHounds()
        {
            AddCustomLayersToBrains([nameof(EBrain.ArenaFighter)], true);

            // The game runs Smugglers on the PMC brain, not the ArenaFighter one
            AddCustomLayersToRaiders([WildSpawnType.arenaFighterEvent]);
        }

        private static void AddCustomLayersToNormalBosses()
        {
            AddBossLayers(GetBrainList(AIBrains.NormalBosses), 70, 69);
        }

        private static void AddCustomLayersToNormalFollowers()
        {
            AddBossLayers(GetBrainList(AIBrains.NormalFollowers), 70, 69);
        }

        private static void AddCustomLayersToGoons()
        {
            AddBossLayers(GetBrainList(AIBrains.Goons), 64, 62);
        }

        private static void AddBossLayers(List<string> brainList, int squadPriority, int soloPriority)
        {
            BrainManager.AddCustomLayer(typeof(DebugLayer), brainList, 99, _sainRoles);
            BrainManager.AddCustomLayer(typeof(SAINAvoidThreatLayer), brainList, 80, _sainRoles);
            BrainManager.AddCustomLayer(typeof(SAINFlashedLayer), brainList, 85, _sainRoles);
            BrainManager.AddCustomLayer(typeof(CombatSquadLayer), brainList, squadPriority, _sainRoles);
            BrainManager.AddCustomLayer(typeof(CombatSoloLayer), brainList, soloPriority, _sainRoles);
        }

        private static void CheckExtractEnabled(List<string> layersToRemove)
        {
            if (GlobalSettingsClass.Instance.General.Extract.SAIN_EXTRACT_TOGGLE)
            {
                layersToRemove.Add("Exfiltration");
            }
        }

        private static List<string> GetBrainList(List<EBrain> brains)
        {
            List<string> brainList = [];
            for (int i = 0; i < brains.Count; i++)
            {
                brainList.Add(brains[i].ToString());
            }

            return brainList;
        }

        private static VanillaBotSettings VanillaBotSettings
        {
            get { return SAINPlugin.LoadedPreset.GlobalSettings.General.VanillaBots; }
        }
    }
}
