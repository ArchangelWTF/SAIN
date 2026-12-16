import json
import tempfile
import unittest
from pathlib import Path
from verify_network import verdicts


class ReplicationReview(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.path = Path(self.dir.name)
        self.rows = {role: [] for role in ["Headless","Observer"]}
        for role in self.rows:
            self.event(role,0,"status", dict(world="factory4_day",server=role=="Headless",group="group"))

    def event(self,role,second,kind,data):
        self.rows[role].append(dict(utc=f"2026-12-05T16:00:{second:06.3f}Z",kind=kind,data=data))

    def review(self):
        for role,rows in self.rows.items():
            (self.path/(role+".jsonl")).write_text("\n".join(map(json.dumps,rows)),encoding="utf-8")
        return verdicts(self.path)["features"]

    def test_receipt_requires_persistent_matching_physical_leaf(self):
        expected=dict(id="door",angle=-90,state="Open")
        self.event("Observer",1,"door",dict(id="door",angle=0,state="Shut"))
        self.event("Headless",2,"published-door",dict(**expected,scenario="reverse"))
        self.event("Observer",2.05,"received-door",dict(**expected,applied=True))
        self.assertFalse(self.review()["C04"]["verified"])
        self.event("Observer",2.2,"door",expected)
        self.event("Observer",2.7,"door",expected)
        self.assertTrue(self.review()["C04"]["verified"])
        self.rows["Observer"][-2]["data"]=dict(expected,id="different")
        self.assertFalse(self.review()["C04"]["verified"])

    def test_host_or_another_replica_cannot_validate_motion(self):
        self.event("Headless",3,"relocated",{"id":"bot","from":[0,0,0],"goal":[1.5,0,0],"actual":[1.5,0,0]})
        self.event("Observer",2.7,"body",dict(id="bot",alive=True,pos=[0,0,0]))
        self.event("Observer",3.1,"body",dict(id="other",alive=True,pos=[1.5,0,0]))
        self.assertFalse(self.review()["C06"]["verified"])
        self.rows["Observer"][-1]["data"]["id"]="bot"
        self.assertTrue(self.review()["C06"]["verified"])
        self.rows["Observer"][0]["data"]["group"]="another session"
        with self.assertRaises(ValueError):
            self.review()


if __name__=="__main__":
    unittest.main()
