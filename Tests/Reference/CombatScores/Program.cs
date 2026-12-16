using System.Globalization;
using Comet.Core;

if (args.Length != 1) throw new ArgumentException("Expected the output TSV path.");

// Reference COMET f0ae3d8; SHA-256 of Comet.Tests: abfc0ff146d408d4aea76dc269af55717a906ecf5c0fea4dfff1ccc247465119.
var rows = new List<string>
{
    "case\thiddenPush\thiddenGrenade\thiddenHold\thiddenFlank\thiddenSearch\thiddenFallBack\tvisibleShoot\tvisibleCover\tvisiblePush"
};
for (int index = 0; index < CombatScoreCase.Count; index++)
{
    var test = CombatScoreCase.Create(index);
    var contact = test.Contact;
    var situation = new Situation
    {
        Health = contact.Health,
        Ammo = contact.Ammo,
        Weakness = contact.Weakness,
        ContactAge = contact.ContactAge,
        PathLength = contact.PathLength,
        Numbers = contact.Numbers,
        VisibleMates = contact.VisibleMates,
        KnownDistance = contact.KnownDistance,
        FreezeDistance = contact.FreezeDistance,
        RealDistance = contact.EnemyDistance,
        Busy = contact.Busy,
        GrenadeOut = contact.GrenadeOut,
        HoldsAngle = contact.HoldsAngle,
        BrokeOffToCover = contact.BrokeOffToCover,
        Indoor = contact.Indoor,
        Coming = contact.Coming,
        InCover = contact.InCover,
        OpenGround = contact.OpenGround,
        Looking = contact.Looking,
        CanHeal = contact.MedicalRetreatBonus,
        Fear = new FearTrace { Level = contact.Fear },
        Loadout = new LoadoutTrace
        {
            Cqb = contact.Cqb,
            Long = contact.Long,
            IdealRange = contact.IdealRange,
            Grenades = contact.Grenades,
            ResourcesKnown = true,
            MedicalItems = contact.MedicalRetreatBonus ? 1 : 0,
        },
        GrenadeReadiness = contact.GrenadeReady ? HiddenGrenadeReadiness.Ready : HiddenGrenadeReadiness.NoGrenade,
    };
    var hidden = ZzapUtility.Hidden(situation, test.Aggression, test.HeldSeconds, test.HoldBanned);
    var visible = ZzapUtility.Visible(new VisibleSituation
    {
        Contact = situation,
        CoverDistance = contact.CoverDistance,
        CurrentExposure = contact.CurrentExposure,
        RecentHit = contact.RecentHit,
        CoverReachable = contact.CoverReachable,
    }, test.Aggression);
    var scores = new[]
    {
        hidden[Tactic.Push], hidden[Tactic.Grenade], hidden[Tactic.Hold], hidden[Tactic.Flank],
        hidden[Tactic.Search], hidden[Tactic.FallBack], visible[VisibleTactic.Shoot],
        visible[VisibleTactic.Cover], visible[VisibleTactic.Push],
    };
    rows.Add(index.ToString(CultureInfo.InvariantCulture) + "\t" +
             string.Join("\t", scores.Select(score => score.ToString("R", CultureInfo.InvariantCulture))));
}
File.WriteAllLines(args[0], rows);
