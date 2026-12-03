import json
import tempfile
import unittest
import uuid
from pathlib import Path

from observations import Observation, consecutive_cleanup


class InterruptedWorld(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.sha, self.mvid, self.session = "a" * 64, str(uuid.uuid4()), str(uuid.uuid4())
        common = dict(scenario="sain-lot35-factory", map="factory4_day", profileId="dev-profile")
        self.accepted = dict(common, runId=self.folder.name, sainSha256=self.sha,
                             cards=[dict(card=1,variant="first"),dict(card=4,variant="second")])
        self.result = dict(common, reason="raid changed", testTarget="sain-port", sainMvid=self.mvid,
                           cometMvid=None, session=self.session, endUtc="end")
        self.environment = dict(ok=True, profile_name="DEV", profile_id=common["profileId"],
                                artifacts={"SAIN":{"sha256":self.sha}})
        def row(t, ep, kind, actor=None, data=None):
            return dict(t=t, episode=ep, kind=kind, id=actor, data=data or {})
        self.rows = [
            row(0,0,"raid",data=dict(session=self.session,mvid=self.mvid,utc="start",world=7,natural=False)),
            row(1,0,"pair","one",dict(card=1,variant="first",hostile="two")),
            row(2,0,"proof","one"),
            row(3,0,"actors-retired",data="ready:retired previous actors subject=one hostile=two registered=0 alive=0 indexed=0 spawner=0 SAIN=0 HORIZON=0"),
            row(4,1,"pair","three",dict(card=4,variant="second",hostile="four")),
            row(5,1,"proof","three"),
        ]

    def load(self, **kwargs):
        for name, value in (("accepted",self.accepted),("result",self.result),("environment",self.environment),
                            ("return",dict(status="menu",utc="end",bots=None,sainWorld=None,manager=None))):
            (self.folder / (name+".json")).write_text(json.dumps(value),encoding="utf-8")
        (self.folder / "lot35.jsonl").write_text("\n".join(map(json.dumps,self.rows)),encoding="utf-8")
        return Observation(self.folder,self.sha,self.mvid,**kwargs)

    def test_closed_episode_survives_without_counting_a_finished_world(self):
        with self.assertRaises(ValueError):
            self.load()
        seen = self.load(allow_fixture_error=True)
        self.assertFalse(seen.finished)
        self.assertFalse(consecutive_cleanup(seen,seen))
        self.assertEqual(seen.excluded_episodes,[1])
        self.assertEqual([r["id"] for r in seen.of("proof")],["one"])
        self.assertEqual([r["episode"] for r in seen.rows],[0,0,0,0])
        self.assertEqual(self.result["reason"],"raid changed")

    def test_incomplete_retirement_and_wrong_identities_are_rejected(self):
        for record, key, wrong in ((self.rows[3],"data",self.rows[3]["data"].replace("SAIN=0","SAIN=1")),
                                    (self.rows[0]["data"],"mvid",str(uuid.uuid4())),
                                    (self.result,"session",str(uuid.uuid4())),
                                    (self.environment["artifacts"]["SAIN"],"sha256","b"*64),
                                    (self.accepted,"cards",[]),(self.environment,"profile_name","Live"),
                                    (self.result,"profileId","other")):
            with self.subTest(field=key):
                normal=record[key]
                record[key]=wrong
                with self.assertRaises(ValueError):
                    self.load(allow_fixture_error=True)
                record[key]=normal

    def test_first_unfinished_episode_yields_no_feature_observations(self):
        self.rows=self.rows[:3]
        seen=self.load(allow_fixture_error=True)
        self.assertEqual([r["kind"] for r in seen.rows],["raid"])
        self.assertEqual(seen.excluded_episodes,[0])


if __name__ == "__main__":
    unittest.main()
