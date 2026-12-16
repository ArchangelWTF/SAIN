using System.Text.Json;
using SAIN.SAINComponent.Classes.Tactics.Contact;

internal static class RetreatWeaveTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool v, string why)
        {
            if (!v)
                throw new Exception("M11: " + why);
            n++;
        }
        void Invalid(Action a)
        {
            try
            {
                a();
            }
            catch (ArgumentException)
            {
                n++;
                return;
            }
            throw new Exception("M11 accepted invalid config");
        }
        var c = new RetreatWeaveConfig();
        var routes = new RetreatWeavePolicy();
        string first = routes.RouteContext("contact", new(1,0,1));
        Check(first == routes.RouteContext("contact", new(2,0,1)), "minor route update keeps the same cover roll");
        Check(first == routes.RouteContext("contact", new(3,0,1)), "two metres still belong to the same destination");
        string second = routes.RouteContext("contact", new(3.1,0,1));
        Check(first != second, "destination displacement is measured from the original cover");
        Check(second != routes.RouteContext("other contact", new(3.1,0,1)), "new contact starts a fresh context");
        c.Validate();
        RetreatWeaveFrame F(double now = 10, double goal = 20) =>
            new()
            {
                Now = now,
                VisionAge = .1,
                FireAge = 1000,
                Distance = 30,
                RearAngle = 150,
                Speed = 5,
                ForwardDot = 1,
                GoalDistance = goal,
                GeometryAge = 0,
                Action = "Retreat",
                Target = "seen-enemy",
                Context = "cover-A",
                Source = "personal-vision",
                Position = new(now, 0, 0),
                Known = new(-20, 0, 0),
                Goal = new(40, 0, 0),
                Sprinting = true,
                Grounded = true,
                CanJump = true,
                Left = true,
                Right = true,
                Straight = true,
                JumpSafe = true,
                LandingSafe = true,
            };
        double Zero() => 0;
        double High() => .999;
        Check(
            c.Enabled
                && c.Weave
                && c.HeadDown
                && c.Jumps
                && c.Angle == 30
                && c.Pitch == 55
                && c.SwitchMin == .45
                && c.SwitchMax == .8,
            "zzap movement defaults"
        );
        Check(
            c.SwitchJumpChance == 20
                && c.LandingJumpChance == 60
                && c.JumpMinSpeed == 3.8
                && c.Distance == 80,
            "zzap jumping defaults"
        );
        var measured = new RetreatWeavePolicy();
        var run = new RetreatWeaveConfig { Jumps = false, HeadDown = false };
        bool Advance(int tick, double x, string context = "track")
        {
            var f = F(10 + tick * .1);
            f.Position = new(x,0,tick * .4);
            f.Context = context;
            bool valid = measured.Tick(f,run,Zero);
            measured.Requested(valid,false,run);
            return measured.ObserveMovement(new(0,0,1));
        }
        for (int i=0; i<=10; ++i) Check(!Advance(i,0), "steering changes alone are not zigzags");
        Check(measured.Trace!.Switches >= 2 && measured.Trace.ObservedSwitches == 0, "straight movement with requested turns");
        for (int i=11; i<=15; ++i) Check(!Advance(i,-.18*(i-10)), "a single measured leg is insufficient");
        Check(!Advance(16,-.72) && Advance(17,-.54), "two measured opposite legs");
        Check(!Advance(18,-.36) && measured.Trace!.ObservedSwitches == 1, "one receipt per crossing");
        Check(measured.Trace!.BotX == -.36 && measured.Trace.X == 40, "position and goal remain distinct");
        Check(measured.Fresh(11.9) && !measured.Fresh(12.1) && !measured.Fresh(10), "sample expires even without another callback");
        Check(!Advance(19,-.18,"another") && measured.Trace!.ObservedSwitches == 0, "do not mix routes");
        measured.End("test");
        Check(!measured.Fresh(11.9), "an ended action cannot be published again");
        var motion = new RetreatMotion();
        var axis = new ContactPoint(0,0,1);
        motion.Record(10,new(0,0,0),axis,1,out _);
        motion.Record(10.1,new(.4,0,.4),axis,-1,out _);
        Check(!motion.Record(10.2,new(-10,0,.8),axis,-1,out _), "teleport cannot confirm a turn");
        Check(!motion.Record(10.3,new(-10.4,0,1.2),axis,-1,out _), "a discontinuity resets both sides");
        Check(!motion.Record(11,new(-10,0,2),axis,1,out _), "do not combine stale samples");
        // Streets replay, 01:04-01:08. Lateral offset from the line joining the
        // endpoints, resampled at 8 Hz with reconstructed steering requests.
        double[] offsets = [0,.25,.51,.97,1.01,1.11,1.28,1.30,1.23,1.08,.92,.52,.38,.38,.51,
            .73,.96,1.12,1.13,.89,.63,.42,.26,.24,.43,.71,.99,1.33,1.28,1.08,.82,.50,0];
        motion = default;
        int turns = 0;
        for (int i=0; i<offsets.Length; ++i)
        {
            int request = i < 7 || i is >= 13 and < 18 || i is >= 23 and < 27 ? 1 : -1;
            if (motion.Record(i*.125,new(offsets[i],0,i*.45),axis,request,out _)) turns++;
        }
        Check(turns == 5, "five physical reversals in the resampled Streets track");
        var switched = new RetreatWeavePolicy();
        var original=F();
        original.Context=switched.RouteContext(original.Target,original.Goal);
        Check(switched.Tick(original,c,Zero), "first contact runs toward native cover");
        switched.End("native retreat ended");
        var replacement=F(12);
        replacement.Target="replacement";
        replacement.Context=switched.RouteContext(replacement.Target,replacement.Goal);
        Check(replacement.Context!=original.Context && switched.Tick(replacement,c,Zero) && switched.Active,
            "a contactless interruption cannot block the next enemy on the very same route");
        var idle = new RetreatWeavePolicy();
        var blocked = F();
        blocked.Left = blocked.Right = blocked.Straight = false;
        idle.Tick(blocked, c, High);
        idle.Requested(false, false, c);
        Check(
            idle.Trace!.State == "ready" && idle.Trace.ValidFor == 0,
            "safe native sprint without an intervention is not evading"
        );
        idle.Requested(true, false, c);
        Check(idle.Trace.State == "evading", "actual movement intervention marked");
        idle.Requested(false, false, c);
        Check(idle.Trace.State == "ready", "no stale applied indication");
        var p = new RetreatWeavePolicy();
        Check(p.Tick(F(), c, Zero), "start running away");
        Check(
            p.Trace!.Pitch == 55
                && Math.Abs(p.Trace.Yaw) == 30
                && p.Trace.Jump == ""
                && p.Trace.Switches == 0,
            "first switch delayed, independent head and weave"
        );
        p.Tick(F(10.44, 18), c, Zero);
        Check(p.Trace!.JumpRequests == 0, "no immediate startup jump");
        p.Tick(F(10.46, 17), c, Zero);
        Check(
            p.Trace!.Jump == "switch" && p.Trace.Yaw == 0 && p.Trace.JumpRequests == 1,
            "20 percent switch opportunity"
        );
        p.JumpResult(true, 10.46);
        Check(
            p.Trace.AcceptedJumps == 1 && p.Trace.Takeoffs == 0,
            "native acceptance is not takeoff"
        );
        var air = F(10.55, 16);
        air.Grounded = false;
        p.Tick(air, c, Zero);
        Check(p.Trace!.Yaw == 0 && p.Trace.Takeoffs == 1, "straight flight and observed takeoff");
        Check(
            p.ObserveFlight(true, 11.1) && p.Trace.Landings == 1,
            "landing observed outside movement callback"
        );
        p.Tick(F(11.4, 12), c, Zero);
        Check(
            p.Trace!.Jump == "switch" && p.Trace.JumpRequests == 2,
            "multiple switch jumps retained"
        );
        p = new();
        p.Tick(F(10, 3.4), c, Zero);
        Check(
            p.Trace!.Jump == "landing" && p.Trace.LandingRollSpent,
            "arrival jump uses one roll at 3-5 m"
        );
        p.JumpResult(false, 10);
        p.End("interrupted");
        p.Tick(F(11, 3.2), c, Zero);
        Check(
            p.Trace!.JumpRequests == 1 && p.Trace.Jump == "",
            "same cover does not reroll after refusal or interruption"
        );
        var other = F(12, 3.2);
        other.Context = "cover-B";
        p.Tick(other, c, Zero);
        Check(p.Trace!.Jump == "landing", "new destination permits a new landing roll");
        p = new();
        p.Tick(F(10, 3.4), c, High);
        Check(
            p.Trace!.LandingRollSpent && p.Trace.JumpRequests == 0,
            "failed 60 percent roll consumed"
        );
        p.Tick(F(11, 3.2), c, Zero);
        Check(p.Trace!.JumpRequests == 0, "no second arrival roll");
        p = new();
        p.Tick(F(), c, Zero);
        p.Tick(F(10.5, 5.5), c, Zero);
        Check(p.Trace!.Jump == "", "no intermediate hop within 6m");
        p = new();
        p.Tick(F(), c, High);
        p.Tick(F(10.81, 18), c, High);
        Check(p.Trace!.Switches == 1 && p.Trace.JumpRequests == 0, "switch random rejection");
        p = new();
        var slow = F();
        slow.Speed = 3;
        p.Tick(slow, c, Zero);
        slow.Now = 10.46;
        slow.GoalDistance = 19;
        p.Tick(slow, c, Zero);
        Check(p.Trace!.Jump == "", "hop waits for real speed");
        slow.Now = 10.6;
        slow.Speed = 4;
        p.Tick(slow, c, Zero);
        Check(p.Trace!.Jump == "switch", "pending hop uses 0.5s speed window");
        foreach (
            var mutate in new Action<RetreatWeaveFrame>[]
            {
                f => f.Block = "ghost",
                f => f.Block = "non-pmc",
                f => f.Block = "remote",
                f => f.Block = "firing",
                f => f.Block = "medical",
                f => f.Block = "door",
                f => f.AtCover = true,
                f => f.GoalDistance = .9,
                f => f.Sprinting = false,
                f => f.RearAngle = 60,
                f => f.Distance = 81,
                f => f.Action = "RushEnemy",
                f => f.Target = "",
                f => f.Now = double.NaN,
                f => f.Speed = double.PositiveInfinity,
                f => f.GeometryAge = -1,
                f => f.ForwardDot = 2,
                f => f.Known = new(double.NaN, 0, 0),
            }
        )
        {
            p = new();
            p.Tick(F(), c, Zero);
            var f = F(10.5);
            mutate(f);
            Check(!p.Tick(f, c, Zero), "safety release overrides head minimum");
            Check(
                p.Trace!.Yaw == 0 && p.Trace.Pitch == 0 && p.Trace.ValidFor == 0,
                "release has no lingering request"
            );
        }
        p = new();
        p.Tick(F(), c, Zero);
        var gap = F(10.1, 19);
        gap.Sprinting = false;
        Check(p.Tick(gap, c, Zero), "brief sprint gap retained");
        gap.Now = 10.31;
        Check(!p.Tick(gap, c, Zero), "gap expires at 0.3s");
        p = new();
        var low = F();
        low.VisionAge = 2.1;
        Check(!p.Tick(low, c, Zero), "old sight does not start retreat");
        low.Source = "personal-fire";
        low.FireAge = 2.9;
        Check(p.Tick(low, c, Zero), "personally located incoming fire starts it");
        low.Now = 11;
        low.GoalDistance = 17;
        low.VisionAge = 8;
        low.FireAge = 8;
        Check(p.Tick(low, c, Zero), "sustain to cover using ten-second memory");
        low.FireAge = low.VisionAge = 10;
        Check(!p.Tick(low, c, Zero), "stale personal evidence ends it");
        p = new();
        for (int i = 0; i < 10; i++)
            Check(p.Tick(F(10 + i * .5, 30 - i), c, High), "no artificial three second cap");
        p = new();
        p.Tick(F(), c, High);
        Check(p.Tick(F(11.3), c, High), "source has no COMET progress watchdog");
        Check(p.Tick(F(12, 18), c, High), "unchanged destination remains eligible");
        p = new();
        var left = F();
        left.Left = false;
        p.Tick(left, c, Zero);
        Check(p.Trace!.Yaw == 30, "flip to clear side");
        left.Now = 10.1;
        left.Right = false;
        p.Tick(left, c, Zero);
        Check(p.Trace!.Yaw == 0, "both sides blocked use native route");
        left.GeometryAge = 1;
        left.Now = 10.2;
        p.Tick(left, c, Zero);
        Check(
            p.Trace!.Yaw == 0 && p.Trace.Pitch == 55,
            "stale side clearance stops weaving without cancelling source head-down"
        );
        p = new();
        var noJump = F(10, 3.4);
        noJump.JumpSafe = noJump.LandingSafe = false;
        p.Tick(noJump, c, Zero);
        Check(
            p.Trace!.Jump == "" && !p.Trace.LandingRollSpent,
            "unsafe landing never consumes a safe opportunity"
        );
        noJump.LandingSafe = true;
        p.Tick(noJump, c, Zero);
        Check(
            p.Trace!.Jump == "",
            "clear destination with blocked predicted flight cannot authorize a landing jump"
        );
        noJump.JumpSafe = true;
        p.Tick(noJump, c, Zero);
        p.JumpResult(true, noJump.Now);
        p.Requested(false, false, c);
        var json = JsonSerializer.Serialize(
            p.Trace,
            new JsonSerializerOptions { IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
        );
        using (var wire = JsonDocument.Parse(json))
        {
            Check(
                wire.RootElement.GetProperty("jumpRequests").GetInt32() == 1
                    && wire.RootElement.GetProperty("acceptedJumps").GetInt32() == 1,
                "wire counters"
            );
            Check(
                wire.RootElement.GetProperty("takeoffs").GetInt32() == 0
                    && wire.RootElement.GetProperty("jumpOutcome").GetString()
                        == "accepted-awaiting-takeoff",
                "wire distinguishes native acceptance from observation"
            );
            Check(
                wire.RootElement.GetProperty("validFor").GetDouble() <= .25
                    && wire.RootElement.GetProperty("source").GetString() == "personal-vision",
                "wire lease and evidence"
            );
        }
        var cfg = new RetreatWeaveConfig { HeadDown = false, Jumps = false };
        p = new();
        p.Tick(F(), cfg, Zero);
        Check(p.Trace!.Pitch == 0 && p.Trace.Yaw != 0, "independent head toggle");
        cfg = new() { Weave = false, Jumps = false };
        p = new();
        p.Tick(F(), cfg, Zero);
        Check(p.Trace!.Pitch == 55 && p.Trace.Yaw == 0, "head without zigzag");
        p.Requested(false, true, c);
        Check(
            p.Trace.ValidFor > 0 && p.Trace.GazeRequested && !p.Trace.MoveRequested,
            "gaze request distinct"
        );
        p.End("raid-ended");
        Check(
            p.Trace.State == "ended" && p.Trace.ValidFor == 0 && !p.Trace.GazeRequested,
            "cleanup expires overlay"
        );
        p = new();
        p.Tick(F(10, 3.4), c, Zero);
        p.JumpResult(true, 10);
        p.ObserveFlight(true, 10.51);
        Check(
            p.Trace!.Takeoffs == 0 && p.Trace.JumpOutcome == "takeoff-not-observed",
            "failed actual takeoff stays distinct"
        );
        foreach (
            var prop in typeof(RetreatWeaveConfig)
                .GetProperties()
                .Where(x => x.PropertyType == typeof(double))
        )
        foreach (double v in new[] { double.NaN, double.PositiveInfinity, -1, 999 })
        {
            cfg = new();
            prop.SetValue(cfg, v);
            Invalid(cfg.Validate);
        }
        Invalid(() => new RetreatWeaveConfig { SwitchMin = 1, SwitchMax = .5 }.Validate());
        return n;
    }
}
