using System;
using System.Collections.Generic;
using System.Linq;
using SAIN.SAINComponent.Classes.Tactics.Contact;

// zzap fbb86b83 behavior; see SOURCE_BASELINE.md.
internal static class FirePauseTests
{
    public static int Run()
    {
        int n = 0;
        void Check(bool ok, string why)
        {
            n++;
            if (!ok)
                throw new Exception("FirePause: " + why);
        }

        var c = new FirePauseConfig();
        c.Validate();
        var p = new FirePause();
        p.Begin(1, "e", 10, 0, 0, c);
        var f = new FirePauseFrame
        {
            Now = 10,
            Target = "e",
            Weapon = "rifle",
            Mode = "automatic",
            Distance = 20,
            SinceHit = 10,
            CanFire = true,
            Shooting = true,
            RouteFree = true,
            SequenceDeadline = 100,
            CompletedSteps = 1,
        };
        Check(!p.TryStart(f, c), "plant requires two taps");
        f.CompletedSteps = 2;
        f.Shooting = false;
        Check(!p.TryStart(f, c), "a ready weapon alone cannot start a firing pause");
        f.Shooting = true;
        Check(p.TryStart(f, c), "source plant starts immediately");
        p.ConfirmRequest();
        f.Now = 10.01;
        f.Speed = 3;
        Check(p.Observe(f, c), "inertia does not require stop confirmation");
        f.Shooting = false;
        f.Now = 10.08;
        f.Speed = 0;
        Check(p.Observe(f, c), "releasing the trigger between rounds preserves the plant");
        p.Shot(10.09);
        Check(p.Trace.StationaryShots == 1, "a real shot at rest belongs to the same plant");
        f.Now = 11;
        Check(!p.Observe(f, c) && p.Waiting, "timer completes with the trigger released");
        f.Shooting = true;
        Check(!p.TryStart(f, c), "two more taps before next plant");
        f.CompletedSteps = 4;
        Check(p.TryStart(f, c), "second plant");
        f.SinceHit = 0;
        Check(!p.Observe(f, c), "source recent hit cancels plant");

        p.Begin(2, "e", 12, 0, 0, c);
        f.Now = 12;
        f.SinceHit = 10;
        Check(p.TryStart(f, c), "new contact starts an independent plant");
        f.CanFire = false;
        Check(!p.Observe(f, c), "an unavailable weapon cancels an active plant");
        p.Begin(3, "e", 13, 0, 0, c);
        f.Now = 13;
        f.CanFire = true;
        Check(p.TryStart(f, c), "third plant starts with an available weapon");
        f.Now = 13.5;
        Check(!p.Observe(f, c) && p.Trace.Reason == "pause-completed-without-shot",
            "a pause can end without forcing a shot");

        return n;
    }
}
