import unittest
import uuid

from observations import Observation, consecutive_cleanup


def observation(index):
    seen = object.__new__(Observation)
    seen.sha = "a" * 64
    seen.mvid = uuid.UUID(int=42)
    seen.session = uuid.UUID(int=index)
    seen.raid = {"world": index, "sainWorld": 5 + index, "manager": 8 + index}
    seen.started, seen.ended = f"0{index}:00", f"0{index}:15"
    seen.returned = {"status": "menu", "utc": f"0{index}:16", "sainWorld": None, "manager": None, "bots": None}
    seen.rows = [{"kind": "scope", "id": "bot-A", "data": {"ai": True, "allowed": True}},
                 {"kind": "bot", "id": "bot-A", "data": {"active": "Combat", "action": "SearchAction"}}]
    return seen


class Proof(unittest.TestCase):
    def test_return_needs_both_registry_snapshots_and_new_world(self):
        first, second = observation(1), observation(2)
        self.assertTrue(consecutive_cleanup(first, second))
        del second.returned["bots"]
        self.assertFalse(consecutive_cleanup(first, second))
        second = observation(2)
        second.raid["sainWorld"] = first.raid["sainWorld"]
        self.assertFalse(consecutive_cleanup(first, second))
        second = observation(2)
        second.sha = "b" * 64
        self.assertFalse(consecutive_cleanup(first, second))

    def test_action_and_subject_are_joined(self):
        seen = observation(1)
        seen.rows[1]["id"] = "bot-B"
        self.assertFalse(seen.runtime())

    def test_handoff_requires_same_actor_resuming_with_new_generation(self):
        seen = observation(1)
        def append(actor, owner, generation):
            seen.rows.append({"kind": "owner", "id": actor, "data": {"owner": owner, "generation": generation}})
        append("A", "combat", 1)
        append("A", "orbit", 1)
        append("B", "combat", 2)
        self.assertFalse(seen.owners())
        append("A", "combat", 2)
        self.assertEqual(seen.owners(), [("A", "orbit", 2)])

    def test_floor_probe_requires_opposite_outcomes(self):
        seen = observation(1)
        row = {"kind": "door-panel-probe", "id": "A", "data": {"door": "x", "collider": 3,
               "inside": [0,0,0], "clear": [2,0,1], "insideAllowed": False, "clearAllowed": False}}
        seen.rows.append(row)
        self.assertFalse(seen.panels())
        row["data"]["clearAllowed"] = True
        self.assertEqual(len(seen.panels()), 1)
