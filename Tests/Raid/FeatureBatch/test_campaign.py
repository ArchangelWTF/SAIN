import unittest
from pathlib import Path
from types import SimpleNamespace
from uuid import UUID

from campaign import adjacent_in_suite, summarize


def verdict(run, feature, grade, **overrides):
    return dict({"run": run, "candidate": "A", "sainMvid": "M", "completed": True,
                 "features": {feature: grade}}, **overrides)


class CampaignTests(unittest.TestCase):
    def test_an_old_approach_verdict_does_not_cover_blocked_and_occupied_doors(self):
        old = verdict("first", "D01", {"evidence": [{"variant": "reached-frame-side"}],
                                      "missingVariants": [], "result": "observed"})
        grade = summarize([old], [])["features"]["D01"]
        self.assertEqual(grade["solo"], "partial")
        self.assertEqual(grade["missing"], ["declined-claimed-door", "declined-unusable-frame"])

    def test_independent_door_variants_have_separate_run_references(self):
        def part(run, happy, missing):
            return verdict(run, "D15", {"evidence": [{"variant": happy}], "missingVariants": [missing], "result": "partial"})
        a = part("first", "breach", "refused")
        b = part("second", "refused", "breach")
        grade = summarize([a, b], [False])["features"]["D15"]
        self.assertEqual(grade, {"solo": "partial", "missing": ["blocked-and-restored"], "observedIn": {"breach": ["first"], "refused": ["second"]}})
        occupied = part("third", "blocked-and-restored", "breach")
        self.assertEqual(summarize([a, b, occupied], [False,False])["features"]["D15"]["solo"], "observed")
        with self.assertRaises(ValueError):
            summarize([a, dict(b, candidate="B")], [True])
        with self.assertRaises(ValueError):
            summarize([a, a], [True])

    def test_never_splice_a_single_actors_search_across_worlds(self):
        def world(run, a, b):
            return verdict(run, "P08", {"result": "partial", "contract": {"complete": False, "checks": {"heard": a, "walked": b}}})
        result = summarize([world("1", [1], []), world("2", [], [1])], [True])
        self.assertEqual(result["features"]["P08"]["missing"], ["same-pair-sequence"])

    def test_solo_death_is_separate_from_fika_and_a_plain_despawn(self):
        a = verdict("1", "C09", {"result": "partial", "deadBodiesReleased": [], "retiredEpisodes": [1]})
        b = verdict("2", "C09", {"result": "partial", "deadBodiesReleased": [{"id":"PMC"}]})
        self.assertEqual(summarize([a], [])["features"]["C09"]["solo"], "partial")
        self.assertEqual(summarize([a, b], [True])["features"]["C09"]["fika"], "deferred")
        self.assertEqual(summarize([a, b], [True])["features"]["C09"]["solo"], "observed")

    def test_cleanup_rejects_nonadjacent_worlds_and_different_sessions(self):
        def world(n):
            return SimpleNamespace(path=Path(str(n)), sha="a", session=UUID(int=n))
        def row(n):
            return {"run": str(n), "return": {"status": "menu"}, "session": UUID(int=n).hex}
        suite = {"runs": [row(i) for i in [1,2,3]], "testTarget": "sain-port", "sainSha256":"a"}
        self.assertTrue(adjacent_in_suite(suite, world(1), world(2)))
        self.assertFalse(adjacent_in_suite(suite, world(1), world(3)))
        suite["runs"][1]["session"] = UUID(int=4).hex
        self.assertFalse(adjacent_in_suite(suite, world(1), world(2)))
