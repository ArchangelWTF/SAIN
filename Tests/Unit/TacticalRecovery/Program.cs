using SAIN.SAINComponent.Classes;

int checks=0;
void Require(bool value, string name)
{
    checks++;
    if (!value) throw new Exception(name);
}
var fault=new FaultIsolation();
var f=new FaultIsolationConfig();
object a=new(), b=new();
fault.Fail(a,"mover","tick",new Exception("simulated"),1,f);
Require(!fault.Ready(a,"mover",5,out _),"suspend faulty module");
Require(fault.Ready(b,"mover",2,out _) && fault.Ready(a,"talk",2,out _),"other bots and modules continue");
Require(fault.Ready(a,"mover",6,out var retry) && retry?.State=="retrying","timed retry");
fault.Fail(a,"mover","tick",new Exception("again"),7,f);
fault.Fail(a,"mover","tick",new Exception("third"),13,f);
Require(!fault.Ready(a,"mover",180,out _),"repeated fault disables only this module");
Require(fault.Ready(a,"talk",180,out _),"healthy sibling remains active");
fault.Clear();
Require(fault.Ready(a,"mover",0,out _),"raid teardown resets isolation");
var policy=new MovementRecoveryPolicy();
var config=new MovementRecoveryConfig();
var frame=new MovementRecoveryFrame { Intent=true,Owner="sain" };
var steps=new List<string>();
for (int tick=0;tick<=40;tick++)
{
    frame.Now=tick*.5;
    string command=policy.Observe(frame,config);
    if (command.Length>0) steps.Add(command);
}
Require(steps.SequenceEqual(new[]{"early-vault","repath","vault-or-jump","stop"}),"stalled on-foot route stages without teleport");
frame.X=1.5;frame.Now+=.5;
Require(policy.Observe(frame,config)=="" && policy.Trace.State=="recovered","require physical progress to recover");
for (int tick=0;tick<=35;tick++)
{
    frame.Now+=.5;frame.Pause="treating";
    Require(policy.Observe(frame,config)=="","treatment pause");
}
frame.X=double.NaN;
Require(policy.Observe(frame,config)=="" && policy.Trace.State=="ended","invalid position");
policy = new MovementRecoveryPolicy();
config.Teleport = true;
frame = new MovementRecoveryFrame { Intent = true, Owner = "sain" };
int relocations = 0;
for (int tick = 0; tick <= 40; tick++)
{
    frame.Now = tick * .5;
    if (policy.Observe(frame,config) != "teleport") continue;
    relocations++;
    policy.Result(true, "local relocation");
    frame.X += 1.8;
}
Require(relocations == 1 && policy.Trace.State == "exhausted", "correction alone cannot restart a stalled route");
frame.Now += .5;
frame.X += 1.5;
Require(policy.Observe(frame,config) == "" && policy.Trace.State == "recovered", "subsequent walking resolves the stall");
Console.WriteLine($"{checks} recovery and isolation checks passed.");
