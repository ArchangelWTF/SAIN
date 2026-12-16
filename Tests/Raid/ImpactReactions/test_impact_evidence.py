import json
import unittest
from pathlib import Path

import impact_evidence as reader


FIXTURES = Path(__file__).parent / "fixtures"


def fixture(scenario, name):
    return json.loads((FIXTURES / scenario / name).read_text(encoding="utf-8"))


class NativeImpacts(unittest.TestCase):
    def test_portable_directories(self):
        positive = reader.replay(FIXTURES / "sain-a15")
        self.assertEqual(positive["status"], "decision-observed")
        self.assertTrue(positive["movement"]["newSeekCoverFromPreHitDecision"])
        self.assertEqual(positive["movement"]["maxHorizontalDisplacementM"], 1)
        self.assertFalse(positive["movement"]["inCoverObservedAfter"])
        self.assertEqual(reader.replay(FIXTURES / "sain-p07")["counterDeltas"], [0, 1, 2])

    def test_p07_requires_exact_attribution_and_exclusion(self):
        scenario = "sain-p07"
        result = fixture(scenario, "result.json")
        pair = fixture(scenario, "setup.json")
        role = fixture(scenario, "p07.json")

        def status():
            return reader.evaluate(result, pair, role)["status"]

        self.assertEqual(status(), "pass")
        role["registered"]["underFireSource"] = "stranger"
        self.assertEqual(status(), "fail")
        role["registered"]["underFireSource"] = "two"
        role["standard"]["injuries"] = 1
        self.assertEqual(status(), "fail")
        role["restored"] = False
        self.assertEqual(status(), "inconclusive")

    def test_remembered_hit_and_stale_or_unrelated_selection(self):
        scenario = "sain-a15"
        result = fixture(scenario, "result.json")
        pair = fixture(scenario, "setup.json")
        before, after = [row["value"]["nativeImpact"] for row in result["samples"]]
        result["samples"].reverse()
        self.assertEqual(reader.evaluate(result, pair)["status"], "decision-observed")
        after["accepted"] = 10
        self.assertEqual(reader.evaluate(result, pair)["status"], "selected-only")
        after["selected"] = before["selected"]
        observed = reader.evaluate(result, pair)
        self.assertTrue(observed["hitRemembered"])
        self.assertFalse(observed["selected"])
        after["source"] = "other"
        self.assertFalse(reader.evaluate(result, pair)["hitRemembered"])
        result["stimulus"] = "skip synthetic-impact shooter=two distanceM=99"
        self.assertEqual(reader.evaluate(result, pair)["status"], "inconclusive")

    def test_wrong_window_and_identity(self):
        scenario = "sain-a15"
        result = fixture(scenario, "result.json")
        setup = fixture(scenario, "setup.json")
        request = fixture(scenario, "accepted.json")
        for changed in (dict(session="other"), dict(cometMvid="loaded"), dict(sainMvid=None),
                        dict(profileId="other"), dict(testTarget="comet-reference")):
            with self.subTest(changed=changed), self.assertRaises(ValueError):
                reader.verify_identity({**result, **changed}, setup, request)
        with self.assertRaises(ValueError):
            reader.evaluate({**result, "endUtc": result["triggerUtc"]}, setup)
        with self.assertRaises(ValueError):
            reader.evaluate(result, {**setup, "subject":"other"})
        with self.assertRaises(ValueError):
            reader.as_utc("2000-01-01T00:00:02")

    def test_a15_film_can_start_in_seek_cover(self):
        scenario = "sain-a15"
        result = fixture(scenario, "result.json")
        result["samples"][0]["value"]["decision"] = "SeekCover"
        motion = reader.evaluate(result, fixture(scenario, "setup.json"))["movement"]
        self.assertTrue(motion["seekCoverObservedAfter"])
        self.assertFalse(motion["newSeekCoverFromPreHitDecision"])


if __name__ == "__main__":
    unittest.main()
