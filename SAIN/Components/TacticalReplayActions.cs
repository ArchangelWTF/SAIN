using System;

namespace SAIN.Components;

// Translates execution receipts. A requested route, failed interaction or proposed maneuver
// must never be shown as a completed action.
internal static class TacticalReplayActions
{
    internal static string Maneuver(string feature, string stage)
    {
        return (feature, stage) switch
        {
            ("C16", "left cover") => "LeftExposedCover",
            ("M02", "stop observed") => "PausedToFire",
            ("M03", "reached firing opening") => "CornerPeek",
            ("M04", "tilt observed") => "MovedHeadInCombat",
            ("M05", "pursuit observed") => "ChasedAroundCorner",
            ("M06", "first shot") => "Prefire",
            ("M08", "step observed") => "SteppedToWidenAngle",
            ("M11", "direction changed") => "Zigzag",
            ("M12", "takeoff observed") => "TacticalJump",
            ("M13", "moving to new cover") => "ChoseOutdoorCover",
            ("M13", "holding new cover") => "ReachedNewCover",
            ("M13", "hold completed") => "FinishedCoverHold",
            ("M14", "magazine animation") => "FakeReload",
            ("M14", "peek exposed") => "CoverFeint",
            ("S07", "waiting on squad shot") => "WaitedForFriendlyFireLane",
            ("S07", "stepping clear") => "SteppedClearOfFriendlyFire",
            ("S08", "withheld for squadmate") => "WithheldFriendlyShot",
            ("D15", "breach observed") => "KickedDoorOpen",
            ("D15", "entry crossed") => "CrossedBreachedDoor",
            ("S01", "crossfire shot") => "FiredFromCrossfireAngle",
            ("W08", "devices on") => "SwitchedDevicesOn",
            ("W08", "devices dark") => "SwitchedDevicesOff",
            ("W02", "sidearm ready empty") => "DrewPistolEmpty",
            ("W02", "sidearm ready") => "DrewPistol",
            ("W05", "range weapon ready") => "SwitchedForRange",
            ("W03", "returned from holster") => "BackToPrimary",
            ("W03", "primary ready") => "SwitchedPrimary",
            _ => null,
        };
    }

    internal static string Door(string receipt, bool search)
    {
        return receipt switch
        {
            "door.stack.moving" => "ApproachedDoorInCover",
            "door.stack.arrived" => "ReachedDoorStack",
            "door.takeoff" => "DoorwayJump",
            "door.sprintedPast" => "SprintedPastDoor",
            "door.stepPeek" => "DoorwayPeek",
            "fakeNade.putAway" or "fakeNade.putAwayOnLand" => "FakeGrenade",
            "fakeStim.returnedUnspent" => "FakeStim",
            "fakeHeal.returnedUnspent" => "FakeHeal",
            "door.clear.preparing" => search ? "CheckingRoom" : "PreparingRoomEntry",
            "door.clear.projectileObserved" => "ThrewIntoRoom",
            "door.clear.entered" => search ? "EnteredRoomToSearch" : "EnteredRoomAsPlanned",
            "door.hold.stay" => "KeptDoorAngle",
            "door.hold.reposition" => "ChoseNewDoorAngle",
            "door.resumeArmed" => "InterruptedDoorPlan",
            "door.resume" => "ResumedDoorPlan",
            "trick.cancelledOnSound" or "door.clear.fakeCancelledOnSound" => "CancelledDoorPreparation",
            "emergencyRetreat.arrived" => "RetreatedFromDoorThreat",
            "emergencyRetreat.hold" => "HeldAgainstDoorThreat",
            _ => null,
        };
    }

    internal static string MedicationResult(string activity, bool resolved, string interruption)
    {
        return activity switch
        {
            "TreatingFracture" when resolved => "TreatedFracture",
            "TreatingHeavyBleed" when resolved => "StoppedHeavyBleed",
            "TreatingLightBleed" when resolved => "StoppedLightBleed",
            "PerformingSurgery" when resolved => "RepairedLimb",
            "PerformingSurgery" when interruption == "threat" => "InterruptedSurgeryThreat",
            "PerformingSurgery" when interruption == "hit" => "InterruptedSurgeryHit",
            "PerformingSurgery" when interruption == "cancelled" => "InterruptedSurgery",
            _ => null,
        };
    }
}
