using System.Text.Json;
using SAIN.SAINComponent.Classes.Tactics.Contact;

internal static class TacticalJumpTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool v, string why)
        {
            if (!v)
                throw new Exception("M12: " + why);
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
            throw new Exception("M12 accepted invalid config");
        }
        var c = new TacticalJumpConfig();
        c.Validate();
        int rolls = 0;
        double Low()
        {
            rolls++;
            return .24;
        }
        double High()
        {
            rolls++;
            return .25;
        }
        TacticalJumpFrame F(double now = 10, string target = "known-contact") =>
            new()
            {
                Now = now,
                Feature = "M11",
                Kind = "retreat-switch",
                Target = target,
                Action = "Retreat",
                Speed = 5,
                ForwardSpeed = 4.8,
                MinSpeed = 3.8,
                Stamina = 60,
                MinStamina = 0,
                Grounded = true,
                CanJump = true,
                Clearance = true,
                Position = new(now, 0, 0),
                Landing = new(now + 3.5, 0, 0),
            };
        void Takeoff(TacticalJumpPolicy p, double now = 10.1) =>
            p.Observe(false, now, new(now, .2, 0), 4.8, 55, c);
        void Land(TacticalJumpPolicy p, double now = 10.8) =>
            p.Observe(true, now, new(now + 3, 0, 0), 4.7, 55, c);
        Check(
            c.Enabled
                && c.NativeRush
                && c.AirShotChance == 25
                && c.RushMinSpeed == 2
                && c.MinimumStamina == 0
                && c.TakeoffTimeout == .5,
            "approved defaults"
        );
        foreach (
            var detail in new[]
            {
                "geometry-budget-deferred",
                "lane-no-navmesh",
                "lane-height-change",
                "lane-no-ground",
                "lane-steep-ground",
                "blocked-volume",
            }
        )
        {
            var f = F();
            f.Clearance = false;
            f.ClearanceDetail = detail;
            f.GeometryAge = .03;
            var diagnostic = new TacticalJumpPolicy();
            int previousRolls = rolls;
            Check(
                !diagnostic.Request(f, c, Low)
                    && diagnostic.Trace!.Reason == "jump-clearance-unavailable",
                "clearance diagnostics never permit unsafe jumps"
            );
            Check(
                diagnostic.Trace!.ClearanceDetail == detail
                    && diagnostic.Trace.GeometryAge == .03
                    && rolls == previousRolls,
                "clearance refusal retains measured cause without drawing style"
            );
        }
        var p = new TacticalJumpPolicy();
        Check(p.Request(F(), c, Low), "authorize moving jump");
        Check(
            p.Trace!.Requested && !p.Trace.Accepted && !p.Trace.TakeoffObserved && !p.HoldFire,
            "request alone proves neither flight nor fire block"
        );
        p.Result(true, 10);
        Check(
            p.Trace.Accepted && !p.Trace.TakeoffObserved && !p.HoldFire,
            "native acceptance is not takeoff"
        );
        Takeoff(p);
        Check(
            p.Trace.TakeoffObserved
                && p.Trace.State == "airborne"
                && p.Trace.AirShotAllowed
                && !p.HoldFire,
            "24 percent roll permits native fire"
        );
        p.Shot(false, 10.2);
        Check(p.Trace.AirShots == 1 && p.Trace.GroundShots == 0, "actual air shot recorded");
        Land(p);
        Check(
            p.Trace.LandingObserved && !p.Active && !p.HoldFire && p.Trace.ValidFor == 0,
            "landing immediately releases"
        );
        p.Shot(true, 11);
        Check(p.Trace.GroundShots == 1, "post-landing shot distinct");
        p.Shot(false, 13);
        Check(p.Trace.AirShots == 1, "old attempts do not collect later shots");
        int before = rolls;
        p.Request(F(12, "other-contact"), c, High);
        p.Result(false, 12);
        p.Request(F(13), c, High);
        Check(
            rolls == before + 1 && p.Trace!.AirShotAllowed && p.Trace.StyleCached,
            "A B A target changes do not reroll A"
        );
        p.Result(false, 13);
        Check(!p.HoldFire && !p.Active, "failed native request never blocks fire");
        p = new();
        p.Request(F(), c, High);
        p.Result(true, 10);
        Takeoff(p);
        Check(p.HoldFire && p.Trace!.FireHeld && !p.Trace.AirShotAllowed, "25 boundary excluded");
        Check(
            !p.Request(F(10.2, "other"), c, Low)
                && p.Trace!.Target == "known-contact"
                && p.Trace.ConcurrentRefusals == 1,
            "concurrent request preserves original flight and style"
        );
        p.Observe(false, 11.2, new(14, .1, 0), 2, 50, c);
        Check(!p.HoldFire, "source fire hold expires after 0.55 seconds even in flight");
        Land(p, 11.21);
        Check(
            !p.HoldFire && p.Trace!.LandingObserved,
            "actual landing ends hold without an extra timer"
        );
        p = new();
        p.Request(F(), c, High);
        p.Result(true, 10);
        p.Observe(true, 10.56, new(10, 0, 0), 4, 50, c);
        Check(
            !p.Active
                && !p.HoldFire
                && !p.Trace!.TakeoffObserved
                && p.Trace.Reason == "jump-takeoff-not-observed",
            "accepted input with no flight expires harmlessly"
        );
        p = new();
        p.Request(F(), c, High);
        p.Result(true, 10);
        Takeoff(p);
        Land(p, 10.3);
        Check(
            !p.Request(F(10.4), c, Low) && p.Trace!.Reason == "jump-native-retry-delay",
            "minimum native retry interval"
        );
        var stationary = F(11);
        stationary.Position = new(10.1, 0, 0);
        Check(
            p.Request(stationary, c, Low),
            "source native clearance decides a repeated jump without a COMET progress veto"
        );
        p.Result(false, 11);
        Check(p.Request(F(12), c, Low), "multiple meaningful jumps remain possible");
        foreach (
            var mutate in new Action<TacticalJumpFrame>[]
            {
                f => f.Block = "ghost",
                f => f.Block = "non-pmc",
                f => f.Block = "remote",
                f => f.Block = "dead",
                f => f.Block = "medical",
                f => f.Feature = "unstuck",
                f => f.Target = "",
                f => f.Kind = "",
                f => f.Grounded = false,
                f => f.CanJump = false,
                f => f.Speed = 3.7,
                f => f.ForwardSpeed = -5,
                f => f.ForwardSpeed = 3.7,
                f => f.Stamina = 101,
                f => f.Clearance = false,
                f => f.GeometryAge = -1,
                f => f.Now = double.NaN,
                f => f.Speed = double.PositiveInfinity,
                f => f.Position = new(double.NaN, 0, 0),
                f => f.Landing = new(0, 0, double.PositiveInfinity),
            }
        )
        {
            p = new();
            var f = F();
            mutate(f);
            before = rolls;
            Check(
                !p.Request(f, c, Low) && !p.HoldFire && !p.Active,
                "unsafe input refuses with no fire ownership"
            );
            Check(rolls == before, "refusal does not draw style");
        }
        foreach (
            var source in new[]
            {
                ("D02", 1.2, 35d),
                ("M03", 1.1, 30d),
                ("M05", 2.2, 35d),
                ("M11", 3.8, 0d),
                ("SAIN", 2d, 0d),
            }
        )
        {
            var f = F();
            f.Feature = source.Item1;
            f.MinSpeed = source.Item2;
            f.MinStamina = source.Item3;
            f.Stamina = source.Item3;
            f.Speed = f.ForwardSpeed = source.Item2;
            Check(
                TacticalJumpPolicy.Gate(f, c) == "",
                "per-feature thresholds retained: " + source.Item1
            );
            f.ForwardSpeed -= .01;
            Check(
                TacticalJumpPolicy.Gate(f, c) == "jump-insufficient-directional-speed",
                "directional threshold: " + source.Item1
            );
        }
        var floor = new TacticalJumpConfig { MinimumStamina = 65 };
        Check(
            TacticalJumpPolicy.Gate(F(), floor) == "",
            "retired COMET stamina floor has no effect"
        );
        var native = F();
        native.Feature = "SAIN";
        Check(
            TacticalJumpPolicy.Gate(native, new() { NativeRush = false })
                == "jump-native-rush-disabled",
            "native controller opt out"
        );
        Check(
            TacticalJumpPolicy.Gate(F(), new() { Enabled = false }) == "jump-control-disabled",
            "module opt out"
        );
        foreach (var chance in new[] { 0d, 100d })
        {
            p = new();
            var special = new TacticalJumpConfig { AirShotChance = chance };
            p.Request(F(), special, Low);
            p.Result(true, 10);
            Takeoff(p);
            Check(
                p.HoldFire == (chance == 0) && p.Trace!.AirShotAllowed == (chance == 100),
                "0 and 100 chance exact"
            );
        }
        p = new();
        for (int i = 0; i < 70; i++)
        {
            p.Request(F(10 + i, "target-" + i), c, Low);
            p.Result(false, 10 + i);
        }
        Check(
            p.StyleCount == 70 && p.Trace!.AirShotAllowed,
            "source enemy styles are not capped at 64"
        );
        p.Request(F(90, "target-0"), c, High);
        Check(p.Trace!.AirShotAllowed && p.Trace.StyleCached, "oldest style remains stable");
        p.Clear("raid-ended");
        Check(p.StyleCount == 0 && !p.Active && !p.HoldFire, "raid cleanup");
        foreach (
            var reason in new[]
            {
                "ghost",
                "authority-lost",
                "bot-ended",
                "raid-ended",
                "adapter-error",
            }
        )
        {
            p = new();
            p.Request(F(), c, High);
            p.Result(true, 10);
            Takeoff(p);
            p.Clear(reason);
            Check(
                !p.HoldFire && !p.Active && p.StyleCount == 0 && p.Trace!.ValidFor == 0,
                "scope release " + reason
            );
        }
        p = new();
        p.Request(F(), c, High);
        p.Result(true, 10);
        Takeoff(p);
        p.Observe(false, 9, new(0, 0, 0), 1, 50, c);
        Check(!p.Active && !p.HoldFire, "clock reset releases");
        foreach (var value in new[] { -1d, double.NaN, double.PositiveInfinity, 1d })
        {
            p = new();
            Check(!p.Request(F(), c, () => value) && !p.Active, "bad random source refuses");
        }
        foreach (
            var prop in typeof(TacticalJumpConfig)
                .GetProperties()
                .Where(x => x.PropertyType == typeof(double))
        )
        foreach (double v in new[] { double.NaN, double.PositiveInfinity, -1, 999 })
        {
            var cfg = new TacticalJumpConfig();
            prop.SetValue(cfg, v);
            Invalid(cfg.Validate);
        }
        return n;
    }
}
