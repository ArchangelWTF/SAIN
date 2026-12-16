using System;
using System.Collections.Generic;
using System.Linq;
using SAIN.SAINComponent.Classes.Tactics.Contact;

// zzap fbb86b83 behavior; see SOURCE_BASELINE.md.
internal static class CornerChaseTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool ok, string why)
        {
            n++;
            if (!ok)
                throw new Exception("CornerChase: " + why);
        }

        var c = new CornerChaseConfig();
        c.Validate();
        CornerChaseFrame F(double now = 10) =>
            new()
            {
                Combat = new()
                {
                    Now = now,
                    Action = "RushEnemy",
                    Target = "e",
                    Visible = false,
                    Known = new(4, 0, 4),
                    Personality = "Chad",
                },
                SeenAt = 9.5,
                ObservationEpisode = 1,
                RealCorner = true,
                PathLength = 8,
                Speed = 3,
                CanJump = true,
                Fleeing = true,
            };
        var prefire = new CornerPrefireConfig();
        string SelectStyle(int rounds, int capacity, double distance, double seen, double heard, double heardDistance)
        {
            var input = F();
            input.ReadPrefireOpportunity(prefire, rounds, capacity, distance, seen, heard, heardDistance);
            var selection = new CornerChase();
            Check(selection.Begin(input, c, 0, 0, 1), "native opportunity reaches style selection");
            return selection.Trace!.Style;
        }
        Check(SelectStyle(12,30,2,.5,20,20)=="prefire","fresh personal vision and exact start ammo");
        Check(SelectStyle(20,30,2,3,1,3)=="prefire","recent hearing at the same corner");
        Check(SelectStyle(11,30,2,.5,1,2)!="prefire","below the start ammo threshold");
        Check(SelectStyle(30,0,2,.5,1,2)!="prefire","missing magazine capacity");
        Check(SelectStyle(30,30,double.PositiveInfinity,.5,1,2)!="prefire","no visible path corner");
        Check(SelectStyle(30,30,3,.5,1,2)!="prefire","known position outside corner radius");
        Check(SelectStyle(30,30,2,2.5,2,2)!="prefire","both observations expired");
        Check(SelectStyle(30,30,2,3,1,4)!="prefire","heard position belongs to another area");
        Check(SelectStyle(30,30,2,-1,-1,2)!="prefire","negative time is not fresh evidence");
        prefire.Chance=0;
        Check(SelectStyle(30,30,2,.5,1,2)!="prefire","zero chance disables even a fresh opportunity");

        var p = new CornerChase();
        Check(p.Begin(F(), c, 0, .99, 1), "source close chase");
        Check(
            Math.Abs(p.Deadline - (F().SeenAt + c.ObservationMaxAge)) < .001,
            "source six-second opportunity deadline"
        );
        var f = F(10.1);
        f.Combat.ProtectedCover = true;
        f.Combat.Ready = false;
        Check(p.Observe(f, c), "source chase not vetoed by cover or extra ready flag");
        f.Combat.Visible = true;
        Check(!p.Observe(f, c), "source stops chase on visibility");
        var q = new CornerChase();
        f = F();
        f.PathLength = c.PathLimit + 1;
        Check(!q.Begin(f, c, 0, .99, 1), "source chase path limit retained");

        return n;
    }
}
