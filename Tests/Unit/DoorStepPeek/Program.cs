using System;
using System.Collections.Generic;
using SAIN.SAINComponent.Classes.Tactics;

DoorTacticClass.Verify();

namespace UnityEngine
{
    public static class Time { public static float time; }
    public static class Random { public static float Range(float min, float max) => min; }
}

namespace SAIN.SAINComponent.Classes.Tactics
{
    public partial class DoorTacticClass
    {
        private enum EStep { StepPeekOut, StepPeekBack, Hold }
        private sealed class Session
        {
            public EStep Step = EStep.StepPeekOut;
            public float Stack = 0, StepPoint = .5f, StepHoldTime = .2f;
            public float StepObservedAt = -1;
            public float LookTarget, StepStartTime, NextMoveOrderTime, InsidePoint = 2;
            public bool StepDeparted, StepCrouch;
            public int StepPeeksLeft = 2;
        }
        private sealed class MoveContext { public bool IsGrounded; }
        private sealed class Actor { public readonly MoveContext MovementContext = new(); }
        private sealed class MoverDouble { public void SetTargetPose(float pose) { } }
        private sealed class BotDouble { public readonly MoverDouble Mover = new(); }
        private readonly Actor Player = new();
        private readonly BotDouble Bot = new();
        private readonly List<string> events = new();
        private float position, destination;
        private EStep FakeOrHold(Session s) => EStep.Hold;
        private float geoAxisOffset(Session s) => 0;
        private void SetStep(EStep step, string reason) => active.Step = step;
        private void End(string reason) => events.Add(reason);
        private void Record(string action) => events.Add(action);
        private bool MoveStep(Session s, float target, bool sprint, float stepTime, float arrivalDistance)
        {
            destination = target;
            return Math.Abs(position - target) < arrivalDistance;
        }
        private readonly Session active = new();
        public static void Verify()
        {
            var bot = new DoorTacticClass();
            var s = bot.active;
            int checks = 0;
            void Expect(bool ok, string detail) { if (!ok) throw new Exception(detail); checks++; }
            void Tick(float pos, bool grounded, float elapsed)
            {
                bot.position = pos;
                UnityEngine.Time.time += .1f;
                bot.Player.MovementContext.IsGrounded = grounded;
                bot.TickStepPeek(s, elapsed);
            }
            Tick(0, false, .6f);
            Expect(!s.StepDeparted && s.Step == EStep.StepPeekOut, "A jump over the point never starts a ground step");
            Tick(.55f, true, .7f);
            Expect(!s.StepDeparted && bot.destination == s.Stack, "Recover the frame position before departing");
            Tick(.02f, true, 1f);
            Expect(s.StepDeparted && bot.destination == s.StepPoint && s.Step == EStep.StepPeekOut, "Grounded departure");
            Tick(.04f, true, .7f);
            Expect(s.Step == EStep.StepPeekOut, "An old 0.45 second timeout cannot fake arrival");
            Tick(.5f, true, .8f);
            Expect(s.Step == EStep.StepPeekOut, "Time spent walking does not count as observation");
            Tick(.5f, true, .9f);
            Expect(s.Step == EStep.StepPeekOut, "Stay at the point during observation");
            Tick(.5f, true, 1f); Tick(.5f,true,1.1f);
            Expect(s.Step == EStep.StepPeekBack, "Outward step measured");
            Tick(.53f, true, .6f);
            Expect(!bot.events.Contains("door.stepPeek"), "Drifting further away cannot finish the return");
            Tick(.05f, false, .8f);
            Expect(s.Step == EStep.StepPeekBack, "Airborne arrival cannot finish either");
            Tick(.01f, true, .9f);
            Expect(s.Step == EStep.StepPeekOut && !s.StepDeparted && s.StepPeeksLeft == 1, "Next loop starts at the frame");
            Tick(.03f, true, .01f); Tick(.5f, true, .4f); Tick(.5f,true,.5f); Tick(.5f,true,.6f); Tick(.02f, true, .7f);
            Expect(s.Step == EStep.Hold && s.StepPeeksLeft == 0, "Both physical returns completed");
            bot = new(); s = bot.active;
            Tick(0, false, 2.6f);
            Expect(bot.events.Count == 1 && bot.events[0] == "stepPeekBlocked", "Unreachable or airborne step releases without success");
            Console.WriteLine($"{checks} grounded D04 movement checks passed");
        }
    }
}
