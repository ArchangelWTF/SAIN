using Comet.Core;

var config = new CometConfig();
char[] expected = new char[1024];
for (int i = 0; i < expected.Length; i++)
{
    var inputs = ThreatCases.Inputs(i);
    int current = i % 4 - 1;
    var frame = new ThreatFrame { Now = 10, IsAi = true, IsSupportedBot = true, IsAuthority = true, Active = true,
        Current = current < 0 ? "" : inputs[current].Id };
    foreach (var e in inputs)
        frame.Contacts.Add(new ThreatContact { Id=e.Id, Valid=true, Distance=e.Distance, Visible=e.Visible,
            LookingAtMe=e.Facing, IsPmc=e.Pmc, BadlyInjured=e.Hurt, Footsteps=e.Footsteps, HeardAge=e.HeardAge,
            HeardDistance=e.HeardDistance, HitAt=e.HitAt, ShotAt=e.ShotAt });
    string chosen = new ThreatSelection(config).Evaluate(frame).Selected;
    expected[i] = chosen.Length == 0 ? '-' : chosen[0];
}
File.WriteAllText(args.Single(), new string(expected) + "\n");
