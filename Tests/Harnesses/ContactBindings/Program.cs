using Mono.Cecil;
using Mono.Cecil.Cil;

// Inspect the assembly that is actually installed by the raid runner. A passing policy
// suite cannot catch a disconnected native callback or a walk used for both peek legs.
using var module = ModuleDefinition.ReadModule(args.Single());
var missing = new List<string>();
int checkedCalls = 0;
void Require(string callerType, string callerMethod, params string[] callees)
{
    var method = module.Types.SingleOrDefault(t => t.Name == callerType)?.Methods.SingleOrDefault(m => m.Name == callerMethod);
    if (method == null || !method.HasBody)
    {
        missing.Add($"{callerType}.{callerMethod} has no compiled body");
        return;
    }
    var calls = method.Body.Instructions
        .Where(i => i.OpCode.Code is Code.Call or Code.Callvirt)
        .Select(i => (MethodReference)i.Operand)
        .Select(m => m.DeclaringType.Name + "." + m.Name)
        .ToHashSet(StringComparer.Ordinal);
    foreach (string callee in callees)
    {
        checkedCalls++;
        if (!calls.Contains(callee)) missing.Add($"{callerType}.{callerMethod} -> {callee}");
    }
}

Require("DogFightAction", "Update", "ContactManeuvers.CloseFight");
Require("RushEnemyAction", "Update", "RushEnemyAction.updateRushBehavior");
Require("RushEnemyAction", "updateRushBehavior", "ContactManeuvers.Pursue");
Require("RushEnemyAction", "TryRushJump", "ContactManeuvers.NativeRushJump");
Require("FreezeAction", "Update", "ContactManeuvers.TickCover");
Require("FreezeAction", "OnSteeringTicked", "BotAction.TryShootAnyTarget", "ContactManeuvers.WatchApproach", "ContactManeuvers.get_CoverLookPoint");
Require("ContactManeuvers", "get_CoverLookPoint", "OutdoorRelocation.get_Holding", "CoverFeintPolicy.get_LookPoint");
Require("ContactManeuvers", "TryPlanFeintPoint", "CoverFeintPolicy.PeekOffset", "NavMesh.Raycast", "CoverFeintPolicy.Plan");
Require("ContactManeuvers", "TickCover", "ContactManeuvers.TryPlanFeintPoint", "CoverFeintPolicy.get_OppositePeekProbe");
Require("ContactManeuvers", "CloseFight", "CombatStep.Observe", "FirePause.TryStart", "ContactManeuvers.Corner", "ContactManeuvers.Head");
Require("ContactManeuvers", "CloseFight", "SAINMoverClass.TryStopForFiringPause", "ContactManeuvers.ApplyFiringPauseInput");
Require("SAINMoverClass", "TryStopForFiringPause", "BotPathDataManual.Stop");
Require("ContactManeuvers", "ApplyFiringPauseInput", "Player.Move");
Require("ContactManeuvers", "Pursue", "CornerChase.Observe", "ContactManeuvers.PrefireCorner");
Require("ContactManeuvers", "Pursue", "BotMemory.get_IsUnderFire", "CornerChaseFrame.ReadPrefireOpportunity", "ContactManeuvers.RequestChaseLeg", "CornerChase.Fallback");
Require("ContactManeuvers", "RequestChaseLeg", "CornerChase.Route", "SAINMoverClass.RunToPointByWay", "SAINMoverClass.WalkToPointByWay");
Require("ContactManeuvers", "EndChase", "SAINMoverClass.CancelTacticalRoute", "ContactManeuvers.ReleasePrefire");
Require("RushEnemyAction", "updateRushBehavior", "ContactManeuvers.ObserveChaseSight");
Require("RushEnemyAction", "OnSteeringTicked", "ContactManeuvers.SteerChase");
Require("ContactManeuvers", "Shot", "FirePause.Shot", "TacticalJumpPolicy.Shot", "CornerPrefire.Shot");
Require("ContactManeuvers", "WatchApproach", "AngleWatch.Tick", "HoldAngle.Begin", "CornerSightline.PastCorner",
    "ContactManeuvers.AnotherContactCanSeeBot", "SourcePeekSpot.Tick");
Require("ContactManeuvers", "SelectCoverAction", "OutdoorRelocation.Begin", "CoverFeintPolicy.Begin");
Require("ContactManeuvers", "TickRelocationSearch", "DoorTransitBudget.TryBegin", "OutdoorRelocation.Candidate",
    "OutdoorRelocation.Select", "PathData.CalcPath");
Require("ContactManeuvers", "CoverFrame", "OutdoorRelocation.ClassifyRoute");
Require("PlayerMovementController", "SetTargetMoveDirection", "ContactManeuvers.FilterRetreat");
Require("ContactManeuvers", "FilterRetreat", "RetreatWeavePolicy.RouteContext", "RetreatWeavePolicy.Tick");
Require("ContactManeuvers", "TickCover", "ContactManeuvers.TickRelocationSearch", "SAINCoverClass.HoldRelocationPoint",
    "SAINMoverClass.WalkToPointByWay", "SAINMoverClass.CancelTacticalRoute");
Require("ContactManeuvers", "Walk", "SAINMoverClass.CanGoToPoint", "SAINMoverClass.WalkToPointByWay");
Require("ContactManeuvers", "Capture", "SAINMoverClass.FindTacticalRoute");
Require("ContactManeuvers", "StopPath", "SAINMoverClass.CancelTacticalRoute");
Require("ContactManeuvers", "StopFeintRoute", "SAINMoverClass.CancelTacticalRoute");
Require("ContactManeuvers", "TickCover", "CoverFeintPolicy.get_SprintPeekLeg", "SAINMoverClass.RunToPointByWay",
    "SAINMoverClass.WalkToPointByWay", "CoverFeintPolicy.get_TargetPeekPose", "SAINMoverClass.SetTargetPose",
    "SAINMoverClass.SetTargetMoveSpeed", "ContactManeuvers.StopFeintRoute", "ContactManeuvers.EndCover");
Require("ContactManeuvers", "EndCover", "CoverFeintPolicy.StillOwnsLoweredPose", "ContactManeuvers.StopFeintRoute");
Require("ContactManeuvers", "FeintPullBack", "CoverFeintPolicy.ShouldPullBack");
Require("EnemyDecisionClass", "ObserveOutcome", "TacticalOutcomes.Retain", "TacticalOutcomes.Observe");
Require("EnemyDecisionClass", "RecordEncounterDamage", "TacticalOutcomes.RecognizedAttacker", "TacticalOutcomes.Hit");
Require("EnemyDecisionClass", "AdjustOutcomes", "EnemyDecisionClass.ScoreOutcomes", "BotComponent.OnTacticalManeuver");
Require("EnemyDecisionClass", "ScoreOutcomes", "TacticalOutcomes.Review", "CombatRanking.ApplyOutcome", "CombatRanking.Sort");
Require("GrenadeController","GrenadeThrown","Vector.DangerPoints");
Require("GrenadeReactionClass","Init","GrenadeController.add_OnBotGrenadeThrown");
Require("GrenadeReactionClass","Dispose","GrenadeController.remove_OnBotGrenadeThrown");
Require("GrenadeReactionClass","ObservedGrenadeThrown","TacticalRoleScope.OwnsNativeCorrections","GrenadeReactionClass.EnemyGrenadeThrown");
Require("PoseClass","ManualUpdate","MovementSampleClock.Elapsed");
Require("LeanClass","SetTilt","MovementSampleClock.Elapsed");
Require("DogFightDecisionClass","CheckShallDogFight","DogFightDecisionClass.FindCloserVisibleEnemy");
Require("Enemy","IsEnemyValid","TacticalRoleScope.OwnsNativeCorrections");
Require("DoSurgeryAction","checkDoSurgery","BotSurgery.CheckAreaClearForSurgery");
if (missing.Count > 0)
{
    Console.Error.WriteLine("Missing native calls: " + string.Join(", ", missing));
    return 1;
}
Console.WriteLine($"{checkedCalls} compiled contact-action bindings verified in {module.Mvid}.");
return 0;
