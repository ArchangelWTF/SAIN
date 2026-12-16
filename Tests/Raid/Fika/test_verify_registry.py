"""Regression cases for evidence attribution in a two-peer Factory trial."""
import unittest
from verify_registry import confirmed_throws, concurrent_closes


class RegistryEvidence(unittest.TestCase):
    def setUp(self):
        item = dict(item="grenade", human="remote", holder="mate")
        self.host = [
            (1, "remote-contact", dict(human="remote", bot="lead", hit=True, nearShot=False, ai=False)),
            (2, "squad-throw-effect", dict(item, actor="lead", stage="requested")),
            (3, "squad-throw-effect", dict(item, actor="mate", stage="holding")),
            (4, "squad-throw-effect", dict(item, actor="lead", stage="released-with-holder")),
        ]
        self.observer = [(.5, "client-trigger", dict(human="remote", target="lead"))]

    def test_release_requires_all_witnesses(self):
        self.assertEqual(len(confirmed_throws(self.host, self.observer)), 1)
        for index in range(len(self.host)):
            self.assertFalse(confirmed_throws(self.host[:index]+self.host[index+1:], self.observer))
        self.assertFalse(confirmed_throws(self.host, []))

    def test_unrelated_actor_item_or_shooter_cannot_pass(self):
        for index, key in [(0, "bot"), (0, "human"), (1, "item"), (1, "actor"), (2, "actor")]:
            with self.subTest(index=index, key=key):
                rows = [(t, k, dict(d)) for t, k, d in self.host]
                rows[index][2][key] = "unrelated"
                self.assertFalse(confirmed_throws(rows, self.observer))

    def test_cancellation_requires_prior_revision_and_both_physical_leaves(self):
        close = dict(id="door", action="Close", human="guest")
        shut = dict(id="door", state="Shut", angle=0)
        host = [(3, "host-human-interaction", close), (5, "door", shut)]
        obs = [(2, "door-packet", dict(id="door", kind=2, revision=2)),
               (3, "client-interaction", close), (3.3, "door-packet", dict(id="door", kind=3, revision=3)),
               (5, "door", shut)]
        self.assertTrue(concurrent_closes(host, obs, "door"))
        for index in range(len(obs)):
            self.assertFalse(concurrent_closes(host, obs[:index]+obs[index+1:], "door"))
        self.assertFalse(concurrent_closes(host[:1], obs, "door"))


if __name__ == "__main__":
    unittest.main()
