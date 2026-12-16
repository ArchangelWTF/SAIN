using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics;
using UnityEngine;

int checks = 0;
void Check(bool passes, string name)
{
    checks++;
    if (!passes) throw new InvalidOperationException(name);
}

(SAINDecisionClass actor, DoorTacticClass door) Begin(bool coverHere)
{
    Time.Advance(1f);
    Physics.Covered = coverHere;
    var actor = new SAINDecisionClass();
    var door = new DoorTacticClass(actor.Bot);
    door.BeginRecoveredEpisode();
    actor.EnemyDecisions.Offer = door.ChooseFromExistingEpisode;
    actor.Manager.ManualUpdate();
    return (actor, door);
}

void Next(SAINDecisionClass actor)
{
    Time.Advance(.11f);
    actor.Manager.ManualUpdate();
}

// No native response interrupts the already owned animation. Both physical outcomes follow
// the same game callbacks and route ownership as the installed component.
{
    var (actor, door) = Begin(true);
    Check(actor.Manager.CurrentCombatDecision == ECombatDecision.Freeze, "Covered actor requests hold");
    Check(door.TickRecovery(ECombatDecision.Freeze), "Hold callback consumes this tick");
    Check(door.TickRecovery(ECombatDecision.Freeze), "Hold remains active before recovery");
    Check(door.Observations.SequenceEqual(["emergencyRetreat.hold"]), "Record one physical hold only");
    Check(!actor.Bot.Mover.Moving, "Hold never registers a path");
    door.HasReadyWeapon = true;
    Check(door.TickRecovery(ECombatDecision.Freeze), "Stabilizing hands retain a short hold");
    Time.Advance(.5f);
    Check(!door.TickRecovery(ECombatDecision.Freeze) && !door.Active, "Restored hands relinquish hold");
}
{
    var (actor, door) = Begin(false);
    Check(actor.Manager.CurrentCombatDecision == ECombatDecision.Retreat, "Uncovered actor accepts a valid route");
    Check(!door.TickRecovery(ECombatDecision.Freeze) && door.Active, "Wrong late action cannot consume the route");
    Check(door.TickRecovery(ECombatDecision.Retreat) && actor.Bot.Mover.Moving, "Matching callback owns the native route");
    Check(door.Observations.SequenceEqual(["emergencyRetreat.move"]), "Move recorded only after the mover accepted the path");
    actor.Bot.Position = new(0,0,-2);
    Check(door.TickRecovery(ECombatDecision.Retreat) && !actor.Bot.Mover.Moving, "Arrival releases only that route");
    Check(door.Observations.SequenceEqual(["emergencyRetreat.move", "emergencyRetreat.arrived"]), "Exactly one arrival");
}

// Raid 2f03bf47 episode 6: FreezeAction started; native close combat preempted it on the next
// selection while the hand item was still in use. The late callback cannot fabricate a hold.
{
    var (actor, door) = Begin(true);
    int calls = actor.EnemyDecisions.Calls;
    actor.DogFightDecision.DogFightActive = true;
    Next(actor);
    Check(actor.Manager.CurrentCombatDecision == ECombatDecision.DogFight, "Native close combat preempts D13");
    Check(actor.EnemyDecisions.Calls == calls, "The lower priority decision is not reconsidered");
    Check(!door.TickRecovery(ECombatDecision.Freeze) && !door.Active, "Stale action releases recovery ownership");
    Check(door.Observations.Count == 0, "A preempted action cannot count as a completed hold");
}
foreach (string cause in new[] { "danger", "medical", "contact", "layer", "timeout" })
{
    var (actor, door) = Begin(false);
    Check(door.TickRecovery(ECombatDecision.Retreat) && actor.Bot.Mover.Moving, $"{cause}: acquire route");
    switch (cause)
    {
        case "danger":
            actor.Bot.Grenade.GrenadeReactionClass.Avoid = true;
            Next(actor);
            Check(actor.Manager.CurrentCombatDecision == ECombatDecision.AvoidGrenade, "Native danger precedes recovery");
            break;
        case "medical":
            actor.SelfActionDecisions.Selected = ESelfActionType.FirstAid;
            Next(actor);
            Check(actor.Manager.CurrentSelfDecision == ESelfActionType.FirstAid, "Native medical decision precedes recovery");
            break;
        case "contact": actor.Bot.EnemyController.Selected = new Enemy(); break;
        case "layer": actor.Bot.SAINLayersActive = false; break;
        case "timeout": Time.Advance(3f); break;
    }
    Check(!door.TickRecovery(ECombatDecision.Retreat) && !door.Active, $"{cause}: old action no longer owns execution");
    Check(!actor.Bot.Mover.Moving, $"{cause}: release the outstanding recovery route");
    Check(door.Observations.SequenceEqual(["emergencyRetreat.move"]), $"{cause}: no false arrival");
}
{
    var (actor, _) = Begin(false);
    actor.EnemyDecisions.Offer = () => ECombatDecision.MoveToEngage;
    actor.SquadDecisions.Selected = ESquadDecision.GroupSearch;
    for (int i = 0; i < 8; i++) Next(actor);
    Check(actor.Manager.CurrentSquadDecision == ESquadDecision.GroupSearch, "Ordinary squad search remains active");
    actor.EnemyDecisions.PostBlocked = true;
    actor.EnemyDecisions.ProposesManeuver = true;
    Next(actor);
    Check(actor.Manager.CurrentSquadDecision == ESquadDecision.None &&
        actor.Manager.CurrentCombatDecision == ECombatDecision.MoveToEngage, "Blocked group search yields to personal detour");
}
Console.WriteLine($"{checks} native arbitration and recovery checks passed");
