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

Require("TurnDamnLightOffPatch", "PatchPrefix", "RifleReloadCheck.AllowsDraw");
Require("TurnDamnLightOffPatch", "RecordDraw", "BotWeaponInfoClass.RecordAcceptedRifleDraw");
// Filtering inside Logger or Record is too late to prevent argument evaluation.
void RequireLogGuard(string type, string method, string gate, string operation)
{
    var code = module.Types.Single(t => t.Name == type).Methods.Single(m => m.Name == method).Body.Instructions;
    var condition = code.FirstOrDefault(i => i.Operand is MethodReference call && call.Name == gate);
    var work = code.FirstOrDefault(i => i.Operand is MethodReference call && call.Name == operation);
    if (condition == null || work == null || condition.Offset >= work.Offset ||
        condition.Next.OpCode.Code is not (Code.Brfalse or Code.Brfalse_S) ||
        condition.Next.Operand is not Instruction after || after.Offset <= work.Offset)
        missing.Add($"{type}.{method} must skip {operation} when {gate} is false");
    checkedCalls++;
}
RequireLogGuard("BotWeaponInfoClass", "ManualUpdate", "get_Recording", "ObserveRifleInHands");
RequireLogGuard("TurnDamnLightOffPatch", "RecordDraw", "get_Recording", "RecordAcceptedRifleDraw");
RequireLogGuard("BotWeaponInfoClass", "ReportRetainedRifle", "get_InfoEnabled", "get_ShortName");
Require("DoorTacticClass", "get_LogOn", "Logger.get_InfoEnabled");
Require("DoorTacticClass", "LogVerbose", "Logger.get_DebugEnabled");
Require("MedicalIdleSelectionPatch", "AllowIdle", "RifleReloadCheck.AllowIdleUpdate");
Require("MedicalReturnPatch", "Restore", "RifleReloadCheck.TryMedicalReturn");
Require("DefaultPrimaryReturnPatch", "CanReturn", "RifleReloadCheck.AllowsDefaultPrimary");
Require("CombatWeaponSelection", "Draw", "RifleReloadCheck.CareHasPriority");
// The observer may read the owner before the first full bot update.
var personality = module.Types.Single(t => t.Name == "SAINExternal").Methods.Single(m => m.Name == "GetPersonality").Body.Instructions;
var infoRead = personality.Single(i => i.Operand is MethodReference { Name: "get_Info" });
var personalityRead = personality.Single(i => i.Operand is MethodReference { Name: "get_Personality" });
var between = personality.Where(i => i.Offset > infoRead.Offset && i.Offset < personalityRead.Offset).ToArray();
if (!between.Any(i => i.OpCode.FlowControl == FlowControl.Cond_Branch) || !between.Any(i => i.OpCode.Code == Code.Ret))
    missing.Add("GetPersonality must return early while Info is unavailable");
// A transiently empty equipment snapshot must exit the tick before the first use.
Require("AimClass","AimAtTarget","AimClass.AimAtContact");
Require("AimClass","AimAtContact","MarksmanRules.OpeningError","BotAimingData.set_EndTargetPoint");
var aim = module.Types.Single(t => t.Name == "AimClass").Methods.Single(m => m.Name == "AimAtContact").Body.Instructions;
var reads = aim.Where(i => i.Operand is MethodReference { Name: "get_CurrentWeaponInfo" }).ToArray();
var speed = aim.First(i => i.Operand is MethodReference { Name: "get_BulletSpeed" });
var guard = reads.Length == 1 ? reads[0].Next : null;
while (guard != null && guard.OpCode.FlowControl == FlowControl.Next) guard = guard.Next;
if (guard?.OpCode.Code is not (Code.Brfalse or Code.Brfalse_S) || guard.Operand is not Instruction skip ||
    skip.Offset >= speed.Offset || !aim.SkipWhile(i => i != skip).TakeWhile(i => i.Offset < speed.Offset)
        .Any(i => i.OpCode.Code == Code.Ret && i.Previous.OpCode.Code == Code.Ldc_I4_0))
    missing.Add("AimAtTarget must reject a missing equipment snapshot before using it");
checkedCalls++;
Require("RushEnemyAction","OnSteeringTicked","SAINShootData.ShootAnyVisibleEnemies","ContactManeuvers.SteerChase");
var solo = module.Types.Single(t=>t.Name=="CombatSoloLayer").Methods.Single(m=>m.Name=="GetNextAction");
if (!solo.Body.Instructions.Any(i=>i.OpCode.Code==Code.Ldtoken && i.Operand is TypeReference type && type.Name=="SquadCombatAction"))
    missing.Add("Native combat layer cannot dispatch the squad action");
checkedCalls++;
Require("EnemyDecisionClass","GetDecision","TacticalRoleScope.Supports","ContactManeuvers.CanContinueRelocation","ContactManeuvers.SelectCoverAction");
Require("SAINEnemyController","set_GoalEnemy","TacticalRoleScope.AllowsOpponent","BotComponent.LeaveTacticalContact");
Require("SAINAILimit","CheckAILimit","PlayerSpawnTracker.FindClosestHumanPlayer","BotComponent.LeaveTacticalContact");
Require("SAINEnemyController","UsableThreat","TacticalRoleScope.AllowsOpponent");
Require("BotHitByEnemyClass","TryRememberDistantHit","TacticalRoleScope.AllowsOpponent");
Require("BotHitByEnemyClass","EvaluateIncomingFireCover","TacticalRoleScope.AllowsOpponent");
Require("PlayerSoundController","DispatchAiMovement","TacticalRoleScope.Supports");
Require("BotComponent","ReleaseTacticalActions","DoorTacticClass.ReleaseOwnership","SquadCombatClass.End",
    "ContactManeuvers.ResetAction","ContactManeuvers.EndCover","GrenadeThrowDecider.ResetTacticalThrow");
Require("SquadCombatClass","get_TacticsOn","TacticalRoleScope.Supports");
Require("DoorTacticClass","get_TacticsOn","TacticalRoleScope.Supports");
Require("ContactManeuvers","TickCover","ContactManeuvers.CanContinueRelocation");
Require("AfterContactAction", "OnSteeringTicked", "BotAction.TryShootAnyTarget");
Require("SquadCombatAction", "OnSteeringTicked", "BotAction.TryShootAnyTarget");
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
Require("BotPathDataManual", "CheckSprintSteering", "PlayerMovementController.get_RetreatLookPoint");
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
Require("GrenadeReactionClass","Init","GrenadeReactionClass.BindGrenadeController");
Require("GrenadeReactionClass","Dispose","GrenadeReactionClass.BindGrenadeController");
Require("GrenadeReactionClass","BindGrenadeController","GrenadeController.add_OnBotGrenadeThrown","GrenadeController.remove_OnBotGrenadeThrown");
Require("GrenadeReactionClass","ObservedGrenadeThrown","TacticalRoleScope.OwnsNativeCorrections","GrenadeReactionClass.EnemyGrenadeThrown");
Require("PredictiveLookSmoothing", "CalculateAdaptiveSmoothingFactor", "BotFrameTiming.Blend");
Require("BotPoseTimingPatch", "ScalePoseStep", "BotFrameTiming.Blend");
Require("BotMovementAimTimingPatch", "SmoothMovement", "BotFrameTiming.SmoothMovement");
Require("PoseClass","ManualUpdate","MovementSampleClock.Elapsed");
Require("LeanClass","SetTilt","MovementSampleClock.Elapsed");
Require("DogFightDecisionClass","CheckShallDogFight","DogFightDecisionClass.FindCloserVisibleEnemy");
Require("Enemy","IsEnemyValid","TacticalRoleScope.OwnsNativeCorrections");
Require("DoSurgeryAction","checkDoSurgery","BotSurgery.CheckAreaClearForSurgery");
Require("SAINSelfActionClass", "DoFirstAid", "SAINSelfActionClass.TryStartFirstAid");
Require("EnemyDecisionClass", "ResetTacticalState", "CombatChoiceVariation.EndContact");
Require("SAINSelfActionClass", "TryStartFirstAid", "SAINCoverClass.CanStartTreatmentHere", "TacticalFirstAid.ImmediateThreat");
Require("SAINSelfActionClass", "ManualUpdate", "TacticalFirstAid.TryInterrupt", "TacticalFirstAid.Finish");
Require("SelfActionDecisionClass", "checkContinueFirstAid", "TacticalFirstAid.get_Interrupted");
Require("AfterContactRecovery", "Act", "SAINSelfActionClass.TryStartFirstAid");
Require("TacticalFirstAidRepeatPatch", "CheckRepeat", "SAINCoverClass.CanStartTreatmentHere", "TacticalFirstAid.ImmediateThreat");
Require("CombatSoloLayer", "IsCurrentActionEnding", "SAINCoverClass.CanStartTreatmentHere");
Require("DoSurgeryAction", "checkDoSurgery", "SAINCoverClass.CanStartTreatmentHere");
Require("SelfActionDecisionClass", "StartBotHeal", "SelfActionDecisionClass.ChooseCombatCare");
Require("SelfActionDecisionClass", "ChooseCombatCare", "TacticalFirstAid.CountCarried", "EnemyHearing.HeardNearbyFootstep", "CombatCareChoice.Choose");
Require("SelfActionDecisionClass", "TryReload", "CombatCareChoice.RankReload", "BotWeaponInfoClass.TryRankedSidearm");
Require("SelfActionDecisionClass", "CheckDoReload", "CombatCareChoice.AmmoRatio");
Require("CombatWeaponSelection", "Update", "AcceptedWeaponReturn.Observe");
Require("SAINEquipmentClass", "Update", "SAINEquipmentClass.getAllWeapons", "WeaponInfo.RefreshIfContentsChanged");
Require("AfterContactRecovery", "Sample", "AfterContactWindow.ObserveCombat");
Require("AfterContactRecovery", "Available", "AfterContactWindow.Available");
Require("AfterContactRecovery", "Act", "AfterContactWindow.Begin", "AfterContactWindow.Hear",
    "AfterContactWindow.RenewWatch", "AfterContactRecovery.NeedsPostCombatReload", "AfterContactWindow.Regroup", "AfterContactWindow.get_Inspect");
Require("AfterContactRecovery", "NeedsPostCombatReload", "SAINBotSuppressClass.CalcAmmoRatio", "AfterContactWindow.Reload");
Require("AfterContactRecovery", "Heard", "AfterContactSounds.Listen");
Require("EnemyDecisionClass", "TryReactToLoss", "SquadCombatClass.FindLossWatchPosition");
Require("SquadCombatClass", "FindLossWatchPosition", "SquadCombatClass.FindAnglePoint");
Require("FreezeAction", "OnSteeringTicked", "EnemyDecisionClass.get_LossWatchPoint");
// Exercise the policy separately, then check that these consumers call the tested production API.
Require("EnemyGainSightClass","GetGainSightModifier","ExposureResponse.Check","ExposureResponse.Multiplier","SceneExposure.Read");
Require("EnemyGainSightClass","CalcModifier","InitialSight.AdjustDelay");
Require("SearchPathFinder","ReachedEndOfPartialPath","SAINEnemyPath.get_PathCornerCount","SAINEnemyPath.get_PathCorners");
Require("SearchPathFinder","CheckEnemyPath","SAINEnemyPath.get_PathCornerCount","SAINEnemyPath.get_PathCorners");
Require("RushEnemyAction","checkJump","SAINEnemyPath.get_PathCornerCount","SAINEnemyPath.get_PathCorners");
Require("ContactManeuvers","WatchApproach","SAINEnemyPath.get_PathCornerCount","SAINEnemyPath.get_PathCorners");
Require("SAINEnemyPath","CheckCalcPath","SAINEnemyPath.CacheCorners","SAINEnemyPath.CalcPathLengthCreateVisionNodes");
Require("BotComponent","ChangeTacticalOwner","BotComponent.ReleaseTacticalActions");
Require("BotComponent","ReleaseTacticalActions","EnemyDecisionClass.ResetTacticalState");
Require("EnemyDecisionClass","ResetTacticalState","HiddenCombatMovement.Reset");
Require("SelfActionDecisionClass","ChooseCombatCare","EnemyHearing.HeardNearbyFootstep");
Require("EnemyDecisionClass","TryExecuteTactic","EnemyDecisionClass.shallThrowGrenade","EnemyDecisionClass.shallShiftCover","EnemyDecisionClass.shallSearch");
// One native tick source must apply recoil decay. A second call site would change the rate.
var recoilType = module.Types.Single(t => t.Name == "Recoil");
var impulse = recoilType.Methods.Single(m => m.Name == "calculateRecoil").Body.Instructions;
if (impulse.Count(i => i.Operand is MethodReference m && m.DeclaringType.Name == "RecoilImpulse" && m.Name == "Sample") != 2 ||
    impulse.Count(i => i.Operand is MethodReference m && m.DeclaringType.FullName == "UnityEngine.Random" && m.Name == "get_value") != 2)
    missing.Add("Each recoil axis must get its own signed sample");
checkedCalls++;
var decay = recoilType.Methods.Single(m => m.Name == "CalcRecoilDecay");
var callsToDecay = module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody)
    .SelectMany(m => m.Body.Instructions.Where(i => i.Operand is MethodReference called &&
        called.FullName == decay.FullName && (i.OpCode.Code is Code.Call or Code.Callvirt)).Select(_ => m)).ToList();
if (callsToDecay.Count != 1 || callsToDecay[0].Name != "ManualUpdate" || callsToDecay[0].DeclaringType.Name != "BotWeaponInfoClass")
    missing.Add("Recoil decay must run once per native weapon info tick");
if (decay.Body.Instructions.Count(i => i.Operand is MethodReference m && m.DeclaringType.Name == "RecoilDecay" && m.Name == "Advance") != 1)
    missing.Add("One managed recoil decay per tick");
if (decay.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name is "get_fixedDeltaTime" or "LerpAngle"))
    missing.Add("A frame-based recoil fallback remains in the compiled client");
checkedCalls++;
var shot = recoilType.Methods.Single(m => m.Name == "WeaponShot");
var cheater = shot.Body.Instructions.Single(i => i.Operand is MethodReference m && m.Name == "get_IsCheater");
if (cheater.Next.OpCode.Code is not (Code.Brfalse or Code.Brfalse_S) || cheater.Next.Next.OpCode.Code != Code.Ret ||
    !shot.Body.Instructions.SkipWhile(i => i != (Instruction)cheater.Next.Operand)
        .Any(i => i.Operand is MethodReference m && m.Name == "calculateRecoil"))
    missing.Add("Cheater must return before applying shot recoil");
checkedCalls += 3;
Require("PlayerComponent", "OnMakingShot", "ManualShootClass.get_ObservedShotTarget", "TacticalRaidJournal.Record");
if (missing.Count > 0)
{
    Console.Error.WriteLine("Missing native calls: " + string.Join(", ", missing));
    return 1;
}
Console.WriteLine($"{checkedCalls} compiled contact-action bindings verified in {module.Mvid}.");
return 0;
