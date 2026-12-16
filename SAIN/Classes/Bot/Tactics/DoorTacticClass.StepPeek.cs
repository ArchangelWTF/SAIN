using UnityEngine;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private const float StepArrival = .12f;

    private void TickStepPeek(Session s, float stepTime)
    {
        bool outward = s.Step == EStep.StepPeekOut;
        s.LookTarget = outward ? s.InsidePoint + geoAxisOffset(s) : s.InsidePoint;
        if (stepTime > 2.5f && s.StepObservedAt < 0f)
        {
            End("stepPeekBlocked");
            return;
        }

        // The previous jump can enter this phase before the character has landed.
        if (!Player.MovementContext.IsGrounded)
        {
            return;
        }

        if (!s.StepDeparted)
        {
            if (!MoveStep(s, s.Stack, false, stepTime, arrivalDistance: StepArrival))
            {
                return;
            }

            s.StepDeparted = true;
            s.NextMoveOrderTime = 0;
            s.StepStartTime = Time.time;
            stepTime = 0;
            Record("door.stepPeek.depart");
        }

        Bot.Mover.SetTargetPose(s.StepCrouch ? .6f : 1f);
        if (!MoveStep(s, outward ? s.StepPoint : s.Stack, false, stepTime, arrivalDistance: StepArrival))
        {
            s.StepObservedAt = -1f;
            return;
        }

        if (outward)
        {
            if (s.StepObservedAt < 0f)
            {
                s.StepObservedAt = Time.time;
            }

            if (Time.time - s.StepObservedAt >= s.StepHoldTime)
            {
                s.StepObservedAt = -1f;
                SetStep(EStep.StepPeekBack, "stepOut");
            }

            return;
        }

        Record("door.stepPeek");
        s.StepDeparted = false;
        if (--s.StepPeeksLeft > 0)
        {
            s.StepCrouch = !s.StepCrouch;
            s.StepHoldTime = Random.Range(.15f, .3f);
            SetStep(EStep.StepPeekOut, "stepAgain");
        }
        else
        {
            Bot.Mover.SetTargetPose(1f);
            SetStep(FakeOrHold(s), "stepPeeksDone");
        }
    }
}
