import unittest
import uuid

from observations import Observation, consecutive_cleanup, ghost_handoffs, matching_map


def observation(index):
    seen = object.__new__(Observation)
    seen.sha = "a" * 64
    seen.finished = True
    seen.mvid = uuid.UUID(int=42)
    seen.session = uuid.UUID(int=index)
    seen.raid = {"world": index, "sainWorld": 5 + index, "manager": 8 + index}
    seen.started, seen.ended = f"0{index}:00", f"0{index}:15"
    seen.returned = {"status": "menu", "utc": f"0{index}:16", "sainWorld": None, "manager": None, "bots": None}
    seen.rows = [{"kind": "scope", "id": "bot-A", "data": {"ai": True, "allowed": True}},
                 {"kind": "bot", "id": "bot-A", "data": {"active": "Combat", "action": "SearchAction"}}]
    return seen


class Proof(unittest.TestCase):
    def test_sleep_cycle_uses_combat_generations(self):
        stages = (("seeking-combat", "combat", False, True), ("seeking-orbit", "orbit", False, False),
                  ("seeking-sleep", "sleep", True, False), ("seeking-wake", "orbit", False, False),
                  ("seeking-resumption", "combat", False, True))
        rows = [dict(kind="handoff-observation", episode=3, id="A", t=i,
                     data=dict(stage=s, owner=o, asleep=a, sees=v, target="B", generation=4 + (i == 4)))
                for i, (s, o, a, v) in enumerate(stages)]
        self.assertEqual(ghost_handoffs(rows), [rows])
        rows[-1]["data"]["generation"] = 4
        self.assertFalse(ghost_handoffs(rows))
        rows[-1]["data"]["generation"] = 5
        rows[2]["id"] = "C"
        self.assertFalse(ghost_handoffs(rows))

    def test_provider_and_native_death_need_independent_signals(self):
        seen = observation(1)
        self.assertFalse(seen.native_provider())
        seen.raid["provider"] = "native"
        self.assertTrue(seen.native_provider())
        death = dict(kind="native-death", id="bot-A", t=3, data=dict(body=9, healthAlive=False))
        release = dict(kind="dead-body-released", id="bot-A", t=4, data=dict(body=8, world=1))
        seen.rows.extend((death, release))
        self.assertFalse(seen.deaths())
        release["data"]["body"] = 9
        self.assertEqual(seen.deaths(), [death])

    def test_startup_receipt_requires_same_loaded_module_and_successful_native_boot(self):
        seen = observation(1)
        seen.raid["provider"] = "native"
        self.assertIsNone(seen.native_startup_receipt())
        report = {"Schema": 1, "Launch": str(uuid.UUID(int=12)), "Module": str(seen.mvid),
                  "Provider": "native", "Step": "complete"}
        seen.raid["startupReceipt"] = report
        self.assertEqual(seen.native_startup_receipt(), report)
        for field, values in {"Schema": [0], "Launch": [None, "bad", str(uuid.UUID(int=0))],
                              "Module": [str(uuid.UUID(int=9))], "Provider": ["standalone"],
                              "Step": ["presets"]}.items():
            for value in values:
                with self.subTest(field=field, value=value):
                    seen.raid["startupReceipt"] = {**report,field:value}
                    self.assertIsNone(seen.native_startup_receipt())
        seen.raid["startupReceipt"] = report
        seen.rows.clear()
        self.assertIsNone(seen.native_startup_receipt())

    def test_world_must_match_the_accepted_scenario(self):
        for scenario, area in (("normal", "woods"), ("normal", "bigmap"), ("environment", "woods"),
                               ("environment", "bigmap"), ("factory", "factory4_day")):
            request = {"scenario": "sain-lot35-" + scenario, "map": area}
            self.assertTrue(matching_map(request, request))
            self.assertFalse(matching_map(request, dict(request, map="different")))
        for scenario, area in (("factory", "bigmap"), ("environment", "factory4_day"), ("other", "woods")):
            request = {"scenario": "sain-lot35-" + scenario, "map": area}
            self.assertFalse(matching_map(request, request))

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
        second = observation(2)
        first.finished = False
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
