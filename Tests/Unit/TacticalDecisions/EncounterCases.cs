using System.Numerics;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.Decision;

internal static class EncounterCases
{
    internal static void Run()
    {
        int checks = 0;
        var settings = new EncounterAngleSettings();
        var edge = new OpeningEvidence(11, 1, Vector3.One, Vector3.UnitX);
        var eye = Vector3.Zero;
        var seen = Vector3.UnitZ * 10;
        void Check(bool success, string label)
        {
            if (!success) throw new Exception(label);
            checks++;
        }
        void Sample(EncounterAngle track, int tick, bool visible, bool latest = true, bool watching = true,
            Vector3? observer = null, Vector3? sight = null, OpeningEvidence? geometry = null) =>
            track.Sample(tick * .1f, visible, latest, watching, observer ?? eye, sight ?? seen, geometry ?? edge, settings);
        EncounterAngle Repeated(int end = 31)
        {
            var track = new EncounterAngle();
            for (int tick = 0; tick <= end; tick++)
                Sample(track,tick, tick % 11 < 4);
            return track;
        }
        var track = Repeated();
        var justBehindCover = seen + Vector3.UnitX * 1.6f;
        Check(track.OpeningProbePoint(false,eye,justBehindCover,settings)==seen, "probe the observed opening after the native loss update");
        Check(track.OpeningProbePoint(true,eye,justBehindCover,settings)==justBehindCover, "resumed sight uses the new visible position");
        Check(track.OpeningProbePoint(false,eye,seen+Vector3.UnitX*5,settings)==seen+Vector3.UnitX*5, "a different contact position cannot borrow the old opening");
        Check(new EncounterAngle().OpeningProbePoint(false,eye,justBehindCover,settings)==justBehindCover, "no opening before a confirmed appearance");
        Check(track.MatchesContact(eye, seen, settings), "decision reads the same contact between samples");
        Check(!track.MatchesContact(eye, seen + Vector3.UnitX * 5, settings), "contact moved between samples");
        Check(!track.MatchesContact(eye + Vector3.UnitY * 2, seen, settings), "observer moved between samples");
        Check(track.Count == 3 && track.Bonus == 15, "three confirmed appearances at the same opening");
        Sample(track,32,false,latest:false);
        Check(track.Bonus == 0, "another source supplied the latest known position");
        Sample(track,33,false,geometry:default(OpeningEvidence));
        Check(track.Bonus == 0, "the opening is no longer verified");
        Sample(track,34,false);
        Check(track.Bonus == 15, "same opening can be verified again");
        Sample(track,35,true);
        Check(track.Bonus == 0, "visible target gets the native response");
        var continuous = new EncounterAngle();
        for (int tick = 0; tick < 40; ++tick) Sample(continuous,tick,true);
        Check(continuous.Count == 1, "continuous sight counts once");
        Sample(continuous,40,false);
        for (int tick = 41; tick <= 46; ++tick) Sample(continuous,tick,true);
        Check(continuous.Count == 1, "brief loss cannot rearm");
        Sample(continuous,52,true);
        Sample(continuous,55,true);
        Check(continuous.Count == 1, "missed sampling cannot rearm");
        var changes = new[] {new OpeningEvidence(12,1,Vector3.One,Vector3.UnitX),
            new OpeningEvidence(11,-1,Vector3.One,Vector3.UnitX),new OpeningEvidence(11,1,Vector3.One,Vector3.UnitZ),
            new OpeningEvidence(11,1,Vector3.One+Vector3.UnitY*2,Vector3.UnitX)};
        foreach (var other in changes)
        {
            var memory = Repeated();
            Sample(memory,32,false,geometry:other);
            Check(memory.Bonus == 0, "wrong surface, side, normal or edge");
        }
        var moved = Repeated();
        Sample(moved,32,false,observer:eye+Vector3.UnitX*3);
        Check(moved.Count == 0 && moved.Bonus == 0, "observer moved");
        var differentTargetPosition = Repeated();
        Sample(differentTargetPosition,32,true,sight:seen+Vector3.UnitY*2);
        Check(differentTargetPosition.Count == 0, "target appeared on another level");
        var stale = Repeated();
        Sample(stale,250,false);
        Check(stale.Count == 0 && stale.Bonus == 0, "window expired");
        var rewound = Repeated();
        Sample(rewound,1,false);
        Check(rewound.Count == 0, "clock moved backwards");
        Check(!EncounterAngle.Near(new(float.NaN,0,0),eye,2,1), "invalid observation");
        var away = Repeated();
        Sample(away,32,false,watching:false);
        Check(away.Bonus == 0, "observer facing away");
        var rank = new CombatRanking();
        rank.Add(CombatTactic.Search,24);
        rank.ApplyHoldBonus(15);
        Check(rank.Count == 1 && rank[0] == CombatTactic.Search, "cannot create an unavailable Hold action");
        rank.Add(CombatTactic.Hold,10);
        rank.ApplyHoldBonus(15);
        Check(rank[0] == CombatTactic.Hold && rank.Score(CombatTactic.Hold) == 25, "bounded bonus can change ranking");
        rank.ApplyHoldBonus(float.NaN);
        Check(rank.Score(CombatTactic.Hold) == 25, "invalid adjustment rejected");
        Console.WriteLine($"{checks} repeated opening checks passed.");
    }
}
