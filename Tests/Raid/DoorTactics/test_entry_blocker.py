import unittest

from entry_blocker import audit_entry_blocker


class BlockerTests(unittest.TestCase):
    def test_requires_an_observed_collider_and_a_production_refusal_on_the_same_link(self):
        setup = {"door": "native", "link": 10, "hostile": "enemy"}
        def ev(kind, phase, **extra):
            return {"kind": kind, "data": {"phase": phase, "door": "native", **extra}}
        team = ev("door-team", "", leader="subject", ally="friend", link=10, sameNativeGroup=True, sameSainGroup=True)
        occupied = ev("entry-blocker", "occupied", ally="friend", collider=-84)
        refusal = ev("transit", "entry-corridor-blocked")
        observed = ev("entry-blocker", "refusal", ally="friend", collider=-84)
        vacated = ev("entry-blocker", "vacated", ally="friend", collider=0, geometry="clear")
        rows = [team, ev("transit", "entry-selected"), occupied, refusal, observed, vacated]
        def accepted(data):
            return bool(list(audit_entry_blocker(data, "subject", setup)))
        self.assertTrue(accepted(rows))
        for i in range(len(rows)):
            self.assertFalse(accepted(rows[:i] + rows[i+1:]))
        for replacement in [ev("transit","entry-native-request-refused"), ev("transit","entry-exit-blocked", door="different")]:
            self.assertFalse(accepted(rows[:3] + [replacement] + rows[4:]))
        self.assertFalse(accepted(rows[:4] + [ev("entry-blocker", "refusal", ally="friend", collider=16), vacated]))
        self.assertFalse(accepted(rows[:4] + [ev("transit", "entry-native-breach-observed")] + rows[4:]))
