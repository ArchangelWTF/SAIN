using EFT;
using SAIN.Layers.Combat.Solo;
using SAIN.SAINComponent.Classes.EnemyClasses;

int checks = 0;
void Case(string label, bool? visible, bool shot, bool cover, int? aim, bool watch, string expected,int? support=null,int? loss=null)
{
    var actor = new BotOwner { GoalEnemy = visible is bool v ? new Enemy { IsVisible = v } : null,
        CanShoot = shot, ContactMotion = new Motion { OwnsCoverAction = cover, CoverLookPoint = aim, Watch = watch } };
    actor.AfterContact.CombatSupportLook=support;
    actor.Decision.EnemyDecisions.LossWatchPoint=loss;
    new FreezeAction(actor).OnSteeringTicked();
    var calls = string.Join(",", actor.Calls);
    if (calls != expected) throw new Exception($"{label}: got {calls}, expected {expected}");
    checks++;
}
Case("No enemy", null, false, false, null, false, "native");
Case("Visible enemy", true, false, true, 42, true, "native");
Case("Shot takes precedence over a feint", false, true, true, 42, true, "shoot");
Case("Shot takes precedence over an approach", false, true, false, null, true, "shoot");
Case("Hidden enemy with feint", false, false, true, 42, true, "shoot,aim:42");
Case("Movement owned by relocation", false, false, true, null, true, "shoot,steer");
Case("Relocation holds the last known contact direction on arrival", false, false, true, 17, true, "shoot,aim:17");
Case("Approach accepted", false, false, false, null, true, "shoot,watch");
Case("Approach declined", false, false, false, null, false, "shoot,watch,steer");
Case("Guard looks towards the known threat", false,false,false,null,false,"shoot,aim:31",31);
Case("Visible secondary takes precedence over supporting angle",false,true,false,null,false,"shoot",31);
Case("Guard watches the sector of a witnessed loss",false,false,false,null,false,"shoot,aim:75",31,75);
Case("Newly seen opponent interrupts loss watch",true,false,false,null,false,"native",31,75);
Console.WriteLine($"{checks} native FreezeAction steering scenarios passed.");
var holder = new BotOwner { GoalEnemy = new Enemy(), ContactMotion = new Motion { CoverLookPoint = 42 } };
holder.Decision.CurrentSquadDecision = SAIN.Preset.Shared.Enums.ESquadDecision.CoverSquadThrow;
var holdAction = new FreezeAction(holder);
holdAction.Update(new DrakiaXYZ.BigBrain.Brains.CustomLayer.ActionData());
holdAction.OnSteeringTicked();
if (string.Join(",",holder.Calls)!="holding,shoot,steer")
    throw new Exception("The cover action must report a real hold and keep tracking its contact");
holder.Calls.Clear();
holder.CanShoot=true;
holdAction.OnSteeringTicked();
if (string.Join(",",holder.Calls)!="shoot")
    throw new Exception("A new visible threat must take precedence over holding the angle");
var patient=new SAIN.Layers.TeammateCoverClaim();
if (!patient.Take("one",0) || patient.Take("two",.1f)) throw new Exception("Two guards claimed one patient");
patient.Release("two");
if (!patient.Take("one",.5f) || patient.Take("two",.8f)) throw new Exception("Renewal or foreign release");
if (!patient.Take("two",1.3f)) throw new Exception("Expired guard blocked a handoff");
patient.Release("two");
if (!patient.Take("one",1.31f) || !patient.Take("three",0)) throw new Exception("Release or clock reset");
Console.WriteLine("Squad support steering, claim renewal, handoff and release passed.");
