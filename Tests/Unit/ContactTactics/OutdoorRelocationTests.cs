using System.Text.Json;
using SAIN.SAINComponent.Classes.Tactics.Contact;

internal static class OutdoorRelocationTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool ok, string why)
        {
            if (!ok)
                throw new Exception("M13: " + why);
            n++;
        }
        void Invalid(Action action)
        {
            try
            {
                action();
            }
            catch (ArgumentException)
            {
                n++;
                return;
            }
            throw new Exception("M13 accepted invalid input");
        }
        var c = new OutdoorRelocationConfig();
        c.Validate();
        RelocationFrame F(double now = 10) =>
            new()
            {
                Now = now,
                Target = "known-contact",
                Key = "known-contact:1",
                Source = "personal-vision",
                ContactAge = 2,
                SightAge = 2,
                Position = new(0, 0, 0),
                Known = new(0, 0, 30),
                Outdoor = true,
                InCover = true,
                HandsReady = true,
                NativeMoveStarted = true,
                Route = RelocationRoute.ToSelectedCover,
            };
        RelocationCandidate C() =>
            new()
            {
                Id = "west-cover",
                Position = new(10, 0, 0),
                Distance = 10,
                PathLength = 11,
                Angle = 30,
                Exposure = .1,
                Protection = 3,
                OriginalProtection = 3,
                Safe = true,
            };
        OutdoorRelocation P()
        {
            var p = new OutdoorRelocation();
            p.History.Observe("known-contact:1", true, false, 0);
            return p;
        }
        Check(
            c.Enabled
                && c.Grenade
                && c.Chance == 70
                && c.SightLoss == 1.5
                && c.MinDistance == 5
                && c.MaxDistance == 17
                && c.MaxPath == 26
                && c.PreferredAngle == 25
                && c.MoveTimeout == 12
                && c.SessionTimeout == 30
                && c.RetryDelay == 20,
            "approved defaults"
        );
        int rolls = 0;
        double Low()
        {
            rolls++;
            return .1;
        }
        var p = P();
        Check(
            p.Begin(F(), c, Low) && p.Active,
            "local incoming fire before own sight opens an opportunity"
        );
        Check(
            p.Trace!.Requested && !p.Trace.Accepted && !p.Trace.MovementObserved,
            "selection is not movement"
        );
        Check(p.Select(C(), c), "useful equally protective new angle selected");
        p.NativeAccepted(true);
        Check(p.CanMove(F()), "grenade not required");
        p.MoveRequested(10.1, p.Origin);
        var f = F(10.3);
        f.Position = new(1, 0, 0);
        f.Speed = 3;
        Check(p.Observe(f, c) && p.Trace.MovementObserved, "actual position change recorded");
        f = F(11);
        f.Position = new(9.29, 0, 0);
        Check(p.Observe(f, c) && !p.Trace.Arrived, "outside the source arrival radius");
        f.Position = new(9.31, .1, 0);
        Check(
            p.Observe(f, c)
                && p.Trace.Arrived
                && p.Holding && p.Trace.HoldSeconds == 5.5 && p.Trace.ValidFor == 5.5,
            "arrival starts the selected hold duration at the new position"
        );
        Check(!p.TryBeginMoveOrder(12, RelocationRoute.AwaitingPath), "hold never renews travel");
        p.MoveRequested(12, p.Goal);
        f.Now = 16.5;
        Check(p.Observe(f, c) && p.Holding && p.Trace.HoldElapsed == 5.5,
            "the exact hold deadline is still active and cannot be reset by a move request");
        f.Now += .001;
        Check(!p.Observe(f, c) && p.Trace.State == "arrived" && p.Trace.ValidFor == 0
            && p.Trace.Reason == "relocate-hold-complete", "first sample past deadline ends the hold");
        foreach (double draw in new[] { 0d, .5, 1d })
        {
            p = P();
            int draws = 0;
            p.Begin(F(), c, () => draws++ == 0 ? 0 : draw);
            var rejected = C();
            rejected.Safe = false;
            Check(!p.Select(rejected, c) && draws == 1, "an invalid cover never draws a hold time");
            Check(p.Select(C(), c) && !p.Select(C(), c) && draws == 2
                && p.Trace!.HoldSeconds == 5 + 5 * draw, "draw once per selected destination");
        }
        foreach (var interruption in new[] { "visible", "target", "relocate-other-immediate-threat",
            "relocate-under-immediate-fire", "relocate-ineligible", "relocate-native-priority", "timeout" })
        {
            p = P();
            p.Begin(F(), c, Low);
            p.Select(C(), c);
            p.MoveRequested(10, p.Origin);
            f = F(interruption == "timeout" ? 39 : 11);
            f.Position = p.Goal;
            Check(p.Observe(f, c) && p.Holding, "enter hold before " + interruption);
            f.Now += 1;
            if (interruption == "visible") { f.Visible = true; f.Distance = 60; }
            else if (interruption == "target") f.Target = "another";
            else if (interruption != "timeout") f.Block = interruption;
            string expected = interruption switch { "visible" => "relocate-visible-threat",
                "target" => "relocate-contact-changed", "timeout" => "relocate-session-timeout", _ => interruption };
            Check(!p.Observe(f, c) && !p.Active && p.Trace!.Reason == expected
                && p.Trace.Arrived && p.Trace.ValidFor == 0, "hold yields on " + interruption);
        }
        p = P();
        f = F();
        f.OtherTactic = true;
        Check(!p.Begin(f, c, Low), "door or squad tactic owns the initial decision");
        f.OtherTactic = false;
        Check(p.Begin(f, c, Low), "can enter once the competing tactic ends");
        f.OtherTactic = true;
        Check(p.Observe(f, c) && p.Active, "a later tactic flag cannot cancel an active relocation");
        p.Select(C(), c);
        p.NativeAccepted(true);
        p.MoveRequested(10.1, new(4, 0, 0));
        f = F(10.2);
        f.Position = new(4.1, 0, 0);
        Check(p.Observe(f,c) && !p.Trace!.MovementObserved && !p.Trace.Accepted, "planning displacement and Freeze acceptance cannot prove SeekCover");
        f.NativeMoveStarted = false;
        f.Position = new(5, 0, 0);
        Check(p.Observe(f,c) && !p.Trace!.MovementObserved, "unrelated motion cannot prove relocation");
        f.NativeMoveStarted = true;
        f.Visible = true;
        f.Distance = 12;
        Check(!p.Observe(f, c) && p.Trace!.MovementObserved && !p.Trace.Arrived,
            "nearby visible contact ends the move and preserves its final displacement");
        var history = p.History;
        Check(
            !history.Eligible("known-contact:1"),
            "elapsed delay alone cannot reroll"
        );
        history.Observe("known-contact:1", true, false, 0);
        Check(
            !history.Eligible("known-contact:1"),
            "source roll is once per enemy"
        );
        Check(
            !history.Eligible("known-contact:1"),
            "fresh fire cannot bypass cooldown"
        );
        p = P();
        Check(p.Begin(F(), c, Low), "new planning");
        p.End("relocate-no-better-cover");
        Check(!p.Begin(F(40), c, Low), "failed search does not spin identical opportunities");
        f = F(40);
        f.Known = new(4, 0, 30);
        Check(!p.Begin(f, c, Low), "moving contact cannot reroll source per-enemy chance");
        p = P();
        int before = rolls;
        Check(
            !p.Begin(F(), c, () => .7) && p.Trace!.Reason == "relocate-chose-to-stay",
            "70% boundary excluded"
        );
        Check(
            !p.Begin(F(50), c, Low) && rolls == before,
            "failed roll remains stable without a new cue"
        );
        foreach (double percent in new[] { 0d, 100d })
        {
            p = P();
            var cfg = new OutdoorRelocationConfig { Chance = percent };
            Check(p.Begin(F(), cfg, () => .999) == (percent == 100), "exact chance endpoint");
        }
        f = F();
        f.Hurt = true;
        Check(Math.Abs(OutdoorRelocation.Chance(f, c) - 91) < .001, "injury multiplier");
        f.LongWeapon = true;
        Check(OutdoorRelocation.Chance(f, c) == 100, "observed long weapon stacks and clamps");
        f = F();
        f.HealthyPusher = true;
        f.MatesEngaging = true;
        Check(
            Math.Abs(OutdoorRelocation.Chance(f, c) - 39.2) < .001,
            "healthy aggression and team support keep zzap adjustments"
        );
        foreach (
            var change in new Action<RelocationFrame>[]
            {
                f => f.Block = "ghost",
                f => f.Block = "remote-client",
                f => f.Block = "scav",
                f => f.Block = "medical",
                f => f.Outdoor = false,
                f => f.InCover = false,
                f => f.Visible = true,
                f => f.SightAge = 1.49,
                f => f.Source = "",
                f => f.Target = "",
                f => f.ContactAge = 30.1,
                f => f.Now = double.NaN,
                f => f.Position = new(double.PositiveInfinity, 0, 0),
                f => f.Known = new(0, 0, double.NaN),
                f => f.Speed = -1,
            }
        )
        {
            p = P();
            f = F();
            change(f);
            before = rolls;
            Check(
                !p.Begin(f, c, Low) && !p.Active && rolls == before,
                "ineligible frames do not consume chance"
            );
        }
        foreach (
            var change in new Action<RelocationCandidate>[]
            {
                v => v.Safe = false,
                v => v.PathLength = 26.1,
                v => v.Angle = double.NaN,
                v => v.PathLength = double.PositiveInfinity,
                v => v.Position = new(0, double.NaN, 0),
                v => v.Refusal = "other-known-threat",
                v => v.Protection = 4,
            }
        )
        {
            var v = C();
            change(v);
            Check(
                OutdoorRelocation.Reject(v, c).Length > 0,
                "unsafe or unhelpful destinations refused"
            );
        }
        var projected = C();
        projected.Distance = 4.9;
        Check(OutdoorRelocation.Reject(projected, c) == "", "a five-metre ring may snap slightly inward");
        var nearAngle = C();
        nearAngle.Angle = 15;
        nearAngle.Exposure = 0;
        Check(
            OutdoorRelocation.Reject(nearAngle, c) == "relocate-bearing-too-small",
            "source requires 25 degrees"
        );
        var pointless = C();
        pointless.Angle = 0;
        Check(
            OutdoorRelocation.Reject(pointless, c) == "relocate-bearing-too-small",
            "do not move just to move"
        );
        p = P();
        p.Begin(F(), c, Low);
        for (int i = 0; i < 80; i++)
            p.Candidate(new() { Id = "bad-" + i, Refusal = "blocked" }, c);
        Check(
            p.Trace!.Candidates == 80 && p.Trace.Rejected == 80 && p.Trace.Alternatives.Length == 8,
            "diagnostics bounded during candidate search"
        );
        p = P();
        p.Begin(F(), c, Low);
        p.Select(C(), c);
        p.Throw(true, 10.1, "native-accepted");
        Check(!p.CanMove(F(11)), "native throw acceptance is not release");
        p.Projectile(10.3);
        Check(!p.CanMove(F(10.49)), "minimum delay after observed release");
        f = F(10.6);
        f.HandsReady = false;
        Check(
            p.CanMove(f),
            "source release delay is sufficient without an additional hands-ready veto"
        );
        f.HandsReady = true;
        Check(
            p.CanMove(f),
            "move after real release and ready hands without waiting for explosion"
        );
        p = P();
        p.Begin(F(), c, Low);
        p.Select(C(), c);
        p.Throw(true, 10.1, "native-accepted");
        Check(
            p.Observe(F(16.2), c) && p.CanMove(F(16.2)),
            "source proceeds after four seconds even without projectile callback"
        );
        p = P();
        p.Begin(F(), c, Low);
        p.Select(C(), c);
        p.Throw(false, 10.1, "native-refused");
        Check(p.CanMove(F(10.2)), "refused grenade falls back to grenade-free movement");
        foreach (
            var scenario in new[]
            {
                "route",
                "contact",
                "visible",
                "clock",
                "stuck",
                "timeout",
                "floor",
                "origin",
                "session",
            }
        )
        {
            p = P();
            p.Begin(F(), c, Low);
            f = F(11);
            if (scenario != "origin" && scenario != "session")
            {
                p.Select(C(), c);
                p.MoveRequested(10.1, p.Origin);
            }
            switch (scenario)
            {
                case "route":
                    f.Route = RelocationRoute.Replaced;
                    break;
                case "contact":
                    f.Known = new(9, 0, 30);
                    break;
                case "visible":
                    f.Visible = true;
                    f.Distance = 30;
                    break;
                case "clock":
                    f.Now = 9;
                    break;
                case "stuck":
                    f.Now = 13.2;
                    break;
                case "timeout":
                    f.Now = 22.2;
                    f.Speed = 1;
                    f.Position = new(2, 0, 0);
                    break;
                case "origin":
                    f.Position = new(2, 0, 0);
                    break;
                case "session":
                    f.Now = 40.1;
                    break;
                case "floor":
                    f.Position = new(10, 2, 0);
                    f.NativeMoveStarted = false;
                    Check(p.Observe(f, c) && p.Holding && !p.Trace!.Arrived && !p.Trace.MovementObserved,
                        "already within horizontal range can hold without inventing observed travel");
                    continue;
            }
            if (scenario is "contact" or "visible" or "stuck" or "origin")
                Check(p.Observe(f, c) && p.Active, "source plan survives: " + scenario);
            else
                Check(
                    !p.Observe(f, c) && !p.Active && p.Trace!.ValidFor == 0,
                    "source interruption: " + scenario
                );
        }
        var h = new RelocationHistory();
        p = P();
        p.Begin(F(), c, Low);
        p.Select(C(), c);
        p.MoveRequested(10, p.Origin);
        var same = p.Goal + new ContactPoint(.3, .1, .2);
        var elsewhere = p.Goal + new ContactPoint(0, 3, 0);
        var waiting = p.ClassifyRoute(null, null, null, false);
        Check(waiting == RelocationRoute.AwaitingPath, "a gap between native paths is recoverable");
        Check(p.TryBeginMoveOrder(10, waiting) && !p.TryBeginMoveOrder(10, waiting),
            "the native action and sampler share the first order");
        f = F(10.4);
        f.Position = new(2, 0, 0);
        f.Route = waiting;
        Check(p.Observe(f, c) && !p.Trace!.MovementObserved, "a path gap cannot prove movement");
        Check(!p.TryBeginMoveOrder(10.599, waiting) && p.TryBeginMoveOrder(10.6, waiting)
            && !p.TryBeginMoveOrder(10.6, waiting), "reissue after 0.6 s only once");
        Check(p.Trace!.MoveOrders == 2 && p.Trace.OrdersAwaitingPath == 1,
            "diagnostics distinguish reissues during path gaps from the initial order");
        Check(p.ClassifyRoute(same, elsewhere, same, true) == waiting,
            "queued replacement to the goal is pending while the outgoing path retires");
        Check(p.ClassifyRoute(same, same, null, false) == waiting,
            "an incomplete mesh is not evidence of travel or a takeover");
        f.Route = p.ClassifyRoute(null, same, null, true);
        Check(f.Route == RelocationRoute.ToSelectedCover && p.Observe(f, c) && p.Trace.MovementObserved,
            "a new native path to the same goal can continue and prove movement without a cover object");
        Check(p.TryBeginMoveOrder(11.3, f.Route) && p.Trace.OrdersAwaitingPath == 1,
            "keep refreshing a live route without counting a recovery");
        var takeover = p.ClassifyRoute(same, same, elsewhere, true);
        Check(takeover == RelocationRoute.Replaced
            && p.ClassifyRoute(elsewhere, same, null, true) == takeover
            && p.ClassifyRoute(null, elsewhere, null, true) == takeover,
            "different queued destination, selected cover or active path all yield, including another floor");
        f.Now = 12;
        f.Route = takeover;
        Check(!p.TryBeginMoveOrder(f.Now, takeover) && !p.Observe(f, c)
            && p.Trace.Reason == "relocate-native-route-replaced" && !p.TryBeginMoveOrder(13, waiting),
            "a real takeover ends the episode before another order can be sent");
        h.Observe("bot-first", false, true, 0);
        h.Observe("bot-first", true, true, .1);
        Check(
            !h.Eligible("bot-first"),
            "own first sight does not trigger the tactic"
        );
        h.Observe("never-seen", true, false, 0);
        Check(h.Eligible("never-seen"), "heard personal fire can precede vision");
        h.Observe("same-moment", true, true, .5);
        h.Observe("late", true, true, .51);
        Check(h.Eligible("same-moment") && !h.Eligible("late"), "source first-contact half-second boundary");
        for (int i = 0; i < 100; i++)
            h.Observe("id-" + i, true, false, 0);
        Check(h.Eligible("id-99"), "a later contact gets its own roll");
        h.Clear();
        Check(h.Count == 0, "raid history cleanup");
        p = P();
        p.Begin(F(), c, Low);
        p.Clear("ghost");
        Check(!p.Active && p.History.Count == 0, "scope release clears history");
        foreach (
            var prop in typeof(OutdoorRelocationConfig)
                .GetProperties()
                .Where(x => x.PropertyType == typeof(double))
        )
        foreach (double value in new[] { double.NaN, double.PositiveInfinity, -1, 1000 })
        {
            var cfg = new OutdoorRelocationConfig();
            prop.SetValue(cfg, value);
            Invalid(cfg.Validate);
        }
        Invalid(() => new OutdoorRelocationConfig { MinDistance = 15, MaxDistance = 5 }.Validate());
        Invalid(() => new OutdoorRelocationConfig { MaxPath = 10 }.Validate());
        Invalid(() =>
            new OutdoorRelocationConfig { MoveTimeout = 20, SessionTimeout = 10 }.Validate()
        );
        return n;
    }
}
