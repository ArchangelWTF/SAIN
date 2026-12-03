"""Verify that one grounded step returned to its departure point within the same cycle."""
import math


def step_returns(actions, samples, begin, end):
    departure = None
    turning = None

    def grounded(row):
        explicit = row["data"].get("grounded")
        if explicit is not None:
            return explicit is True
        nearby = [s for s in samples if abs(s["t"] - row["t"]) <= .18
                  and s["data"].get("activeDoor") == row["data"]["door"]]
        return bool(nearby) and all(s["data"].get("ground") is True for s in nearby)

    def flat(row):
        x, _, z = row["data"]["position"]
        return x, z

    for row in actions:
        if not begin <= row["t"] < end:
            continue
        action = row["data"]["action"]
        if action in ("step.StepPeekOut", "door.stepPeek.depart"):
            departure = row if grounded(row) else None
            turning = None
        elif action == "step.StepPeekBack":
            turning = row if departure and grounded(row) else None
        elif action == "door.stepPeek":
            if departure and turning and grounded(row):
                length = math.dist(flat(departure), flat(turning))
                remaining = math.dist(flat(departure), flat(row))
                if length >= .15 and remaining <= .25 and remaining <= length * .5:
                    yield departure, turning, row
            departure = turning = None
        elif action.startswith(("step.", "door.end.")):
            departure = turning = None
