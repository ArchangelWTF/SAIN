using SAIN.SAINComponent.Classes.Decision;

internal sealed class CombatScoreCase
{
    internal const int Count = 64;
    internal CombatContact Contact;
    internal double Aggression, HeldSeconds;
    internal bool HoldBanned;

    internal static CombatScoreCase Create(int index)
    {
        var rng = new Random(71000 + index);
        bool Flag() => rng.Next(2) == 1;
        double Pick(params double[] choices) => choices[rng.Next(choices.Length)];
        var contact = new CombatContact
        {
            Health = Pick(.1, .35, .7, 1),
            Ammo = Pick(0, .14, .15, .24, .25, .39, .4, .49, .5, 1),
            Weakness = Pick(0, .25, .45, .55, .8, 1),
            ContactAge = Pick(1, 3, 8, 15, 20, 30, 45),
            PathLength = Pick(3, 8, 12, 25, 40, 65),
            Cqb = Pick(0, .25, .5, .75, 1),
            Long = Pick(0, .25, .55, .8, 1),
            IdealRange = Pick(8, 12, 25, 35, 60),
            Fear = Pick(0, .25, .75, .9),
            Numbers = Pick(-1, -.5, 0, .5, 1),
            VisibleMates = Pick(0, .5, 1),
            KnownDistance = Pick(3, 8, 12, 25, 35, 50, 80),
            FreezeDistance = Pick(25, 45, 65),
            EnemyDistance = Pick(5, 12, 20, 29, 30, 55, 80),
            CoverDistance = Pick(1, 2, 3, 4, 8, 12, 13, 35, 99),
            CurrentExposure = Pick(0, .25, .75, 1),
            Caution = 0,
            QuietSearchBonus = 0,
            Grenades = rng.Next(5),
            Busy = Flag(),  GrenadeOut = Flag(),  HoldsAngle = Flag(),  BrokeOffToCover = Flag(),
            GrenadeReady = Flag(),  Indoor = Flag(),  Coming = Flag(),  InCover = Flag(),
            OpenGround = Flag(),  Looking = Flag(),  RecentHit = Flag(),  CoverReachable = Flag(),
        };
        contact.MedicalRetreatBonus = !contact.InCover && contact.Health <= .35 && Flag();
        return new CombatScoreCase
        {
            Contact = contact,
            Aggression = Pick(0, .2, .3, .4, .5, .8, 1),
            HeldSeconds = Pick(0, 9, 10, 20, 40),
            HoldBanned = Flag(),
        };
    }

    internal static void VerifyReference(string path)
    {
        var lines = File.ReadAllLines(path);
        var rank = new CombatRanking();
        var hidden = new[] {CombatTactic.Push, CombatTactic.Grenade, CombatTactic.Hold, CombatTactic.Flank, CombatTactic.Search, CombatTactic.FallBack};
        var visible = new[] {CombatTactic.Shoot, CombatTactic.Cover, CombatTactic.Push};
        if (lines.Length != Count + 1) throw new InvalidDataException("Expected 64 COMET reference scenarios.");
        for (int index = 0; index < Count; index++)
        {
            var fields = lines[index + 1].Split('\t');
            if (fields.Length != 10 || int.Parse(fields[0]) != index) throw new InvalidDataException($"Invalid reference row {index}.");
            var data = Create(index);
            int column = 1;
            void Match(CombatTactic tactic)
            {
                var expected = double.Parse(fields[column++], System.Globalization.CultureInfo.InvariantCulture);
                var actual = rank.Score(tactic);
                if (!double.IsFinite(actual) || Math.Abs(actual - expected) > 1e-8)
                    throw new InvalidDataException($"Reference case {index}, column {column - 1} ({tactic}): expected {expected:R}, got {actual:R}.");
            }
            CombatUtilityScores.Hidden(rank, data.Contact, data.Aggression, data.HeldSeconds, data.HoldBanned);
            foreach (var tactic in hidden) Match(tactic);
            CombatUtilityScores.Visible(rank, data.Contact, data.Aggression);
            foreach (var tactic in visible) Match(tactic);
        }

        Console.WriteLine("64 COMET reference scenarios matched, including all 576 hidden and visible utility scores.");
    }
}
