import unittest

from door_step_evidence import step_returns


def action(t, name, x, grounded=True):
    return {"t": t, "data": {"door": 8, "position": [x, 0, 0], "action": name, "grounded": grounded}}


class PhysicalStepTests(unittest.TestCase):
    def test_requires_grounded_departure_turn_and_physical_return(self):
        rows = [action(1, "door.stepPeek.depart", .02), action(2, "step.StepPeekBack", .46),
                action(3, "door.stepPeek", .06)]
        audit = lambda: list(step_returns(rows, [], 0, 4))
        self.assertEqual(len(audit()), 1)
        for r in rows:
            r["data"]["grounded"] = False
            self.assertFalse(audit())
            r["data"]["grounded"] = True
        rows[-1]["data"]["position"][0] = .49
        self.assertFalse(audit())
        rows[-1]["data"]["position"][0] = .06
        rows[1]["data"]["position"][0] = .06
        self.assertFalse(audit())

    def test_late_event_cannot_complete_a_different_cycle(self):
        rows = [action(1, "step.StepPeekOut", 0), action(2, "step.StepPeekBack", .4),
                action(3, "step.Hold", .4), action(4, "door.stepPeek", 0)]
        self.assertFalse(list(step_returns(rows, [], 0, 5)))

    def test_older_trace_requires_ground_observations_and_ignores_vertical_jump(self):
        rows = [action(1, "step.StepPeekOut", 0), action(2, "step.StepPeekBack", 0),
                action(3, "door.stepPeek", 0)]
        for row in rows:
            del row["data"]["grounded"]
        rows[1]["data"]["position"][1] = .6
        samples = [{"t": t, "data": {"activeDoor": 8, "ground": True}} for t in (1, 2, 3)]
        self.assertFalse(list(step_returns(rows, samples, 0, 4)))
        rows[1]["data"]["position"][0] = .42
        self.assertTrue(list(step_returns(rows, samples, 0, 4)))
        samples[1]["data"]["ground"] = False
        self.assertFalse(list(step_returns(rows, samples, 0, 4)))
