using System;
using System.Collections.Generic;
using System.Linq;
using SAIN.SAINComponent.Classes.Tactics.Contact;

// zzap fbb86b83 behavior; see SOURCE_BASELINE.md.
internal static class CornerPeekTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool ok, string why)
        {
            n++;
            if (!ok)
                throw new Exception("CornerPeek: " + why);
        }

        var c = new CornerPeekConfig();
        c.Validate();
        Check(
            c.ExposedMin == .25 && c.ExposedMax == .45 && c.HiddenMin == .18 && c.HiddenMax == .32,
            "source tap timing"
        );
        var f = new CombatStepFrame
        {
            Now = 10,
            Target = "e",
            Position = new(20, 2, 30),
            Known = new(20, 2, 42),
            Distance = 12,
        };
        var p = new CornerPeek();
        Check(p.Begin(f, 1, c, 0, .99, 0, 0, true), "source peek start");
        var hidden = new ContactPoint(21, 2, 30);
        Check(p.Plan(hidden, "step", 10), "opening prepared");
        var view = new CornerPeekFrame { Combat = f, RouteValid = true, GeometryFresh = true, Open = true };
        f.Now = 10.61;
        Check(p.Observe(view, c, "") && p.WantsRoute, "initial source firing delay");
        Check((p.Goal - hidden).Length < .001, "native mover can read the retreat goal before accepting the request");
        Check(p.Request(10.61), "hide tap");
        f.Now = 11;
        Check(p.Observe(view, c, "") && p.Moving, "the bot keeps approaching until it reaches cover");
        view.AtGoal = true;
        Check(p.Observe(view, c, "") && p.Moving, "the near side of a corner remains exposed");
        view.Open = false;
        view.Hidden = true;
        f.Position = hidden;
        Check(p.Observe(view, c, "") && p.Holding, "the body reached the occluded side");
        f.Now = 11.4;
        Check(p.Observe(view, c, "") && p.WantsRoute, "next tap available");
        Check((p.Goal - p.Exposed).Length < .001, "next peek routes back to the exposed point before acknowledgement");
        Check(p.Deadline > 10000, "no added four second sequence limit");
        Check(p.Request(11.4), "return to the opening begins");
        view.AtGoal = false;
        f.Now = 13.1;
        Check(!p.Observe(view, c, "") && p.Trace.Reason == "corner-step-timeout" && p.Trace.Peeks == 0,
            "a blocked return cannot count as a peek");

        return n;
    }
}
