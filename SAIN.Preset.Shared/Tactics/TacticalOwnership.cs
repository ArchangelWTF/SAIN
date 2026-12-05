using System;
using System.Collections.Generic;

namespace SAIN.Preset.Shared.Tactics;

// Only these fields and their descendants belong to the separate tactics profile.
internal static class TacticalOwnership
{
    internal static readonly Dictionary<string, HashSet<string>> Roots = new(StringComparer.Ordinal)
    {
        ["General"] = new(StringComparer.Ordinal)
        {
            "AllowOffensiveFlash", "AllowTacticalMistakes", "AllowTacticalReposition",
            "CheckManualFireGeometry", "ChooseTimedGrenade", "CoordinateSquadAssault",
            "CoverBusySquadmate", "CoverTravel", "DoorTactics", "SquadCombat",
            "DoorThrowDepthFirst", "DoorThrowDepthSecond", "DoorThrowDepthThird",
            "EncounterAngles", "ExplosionContactRange", "FilterOffensiveGrenades",
            "FilterSeasonalFoliage", "GasCoughInterval", "GasExposureRamp",
            "GasExposureRecovery", "GasSampleInterval", "GrenadeCornerTargets",
            "GrenadeDoorTargets", "GrenadeJudgmentChance", "HearNearbyThrower",
            "HeardOpportunities", "HiddenChoiceIntensity", "HiddenFallBackWeight",
            "HiddenFlankWeight", "HiddenGrenadeWeight", "HiddenHoldWeight",
            "HiddenPushWeight", "HiddenSearchWeight", "HoldPostCombatReady",
            "JudgeOffensiveGrenades", "KeepLastSeenAngle", "LeaveSpottedCover",
            "MinimumGrenadeTimer", "OpponentObservations", "OwnGrenadeDepartureGrace",
            "OwnGrenadeExitPadding", "OwnGrenadeRefresh", "PersonalGrenadeReaction",
            "PostCombatReadySeconds", "PredictSquadCrossings", "PreferShortGrenadeIndoors",
            "PreparedThrowLifetime", "ProtectMedicalPosture", "ReactToGas",
            "ReactToSquadLoss", "RecoverAfterContact", "RecoverTacticalMovement",
            "ShortGrenadeDistance", "SightCloseDistance", "SightCloseDuration",
            "SightMaxDistance", "SightMediumDuration", "SpreadGrenadeEscapes",
            "SquadAssaultWeakness", "SquadCrossingPrediction", "SquadCrossingRadius",
            "TacticalDevices", "TacticalDifficulty", "TacticalEnvironment", "TacticalFear",
            "TacticalGrenadeTrajectories", "TacticalLoadout", "TacticalMistakeChances",
            "TacticalMistakeMultiplier", "TacticalOpeningShot", "TacticalSearch",
            "TacticalSquadCallouts", "TacticalSurgery", "TacticalThrowCornerDistance",
            "TacticalThrowRange", "TacticsForAiPlayerScavs", "TacticsForPmcs",
            "ThreatPriority", "TrackOwnGrenades", "TravelAim",
            "UseDecisionVariety", "UseHiddenContactTactics", "UseTacticalFirstAid",
            "UseVisibleContactTactics", "VisibleCoverMemory", "VisibleCoverWeight",
            "VisiblePushDistance", "VisiblePushWeight", "VisibleShootWeight",
            "YieldToSquadFire", "WatchBuildingExits", "CoordinateSquadThrow",
        },
        ["General.Cover"] = new(StringComparer.Ordinal)
        {
            "DistantHitMinimumDistance", "KeepCompletedSearch", "TakeCoverOnDistantHit",
        },
        ["General.Doors"] = new(StringComparer.Ordinal)
        {
            "CarveOpenDoorLeaves", "CheckLiveDoorPanels", "CloseBlockingDoors",
            "CorrectDoorMotion", "DoorAnimationGrace", "DoorCloseRetry",
            "DoorHumanClearance", "DoorJamDelay", "DoorLeafDistance",
            "DoorOccupiedRadius", "DoorOpenGrace", "DoorPanelClearance",
            "DoorPushAway", "DoorSampleInterval", "DoorStableDuration",
            "DoorSuspicionDelay", "DoorSwingDuration", "DoorTransitAnticipation",
            "DoorTransitBlockedLimit", "DoorTransitEnabled", "DoorTransitSlowDistance",
            "DoorTransitSpeedCap", "DoorUncertaintyLimit", "NativeDoorEntry",
            "RecoverFrozenDoors",
        },
        ["Hearing"] = new(StringComparer.Ordinal)
        {
            "AllowDistantGunfireSearch", "FloorHearing", "GunfireInterestDistance",
            "GunfireLookInterval", "GunfireSearchInterval", "IncomingGunfireMemory",
            "MovementSounds", "TacticalGunfire",
        },
        ["Look.VisionSpeed"] = new(StringComparer.Ordinal)
        {
            "CloseDetection",
        },
        ["Mind"] = new(StringComparer.Ordinal)
        {
            "CustomRoleInjuryReports", "TacticalContactLifetime",
        },
    };
}
