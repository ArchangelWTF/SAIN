import unittest
from audience_observations import audit

def one(who,role,tagged=False):
    rows=[dict(kind="scope-probe",episode=1,id=who,data=dict(pmcs=pmcs,scavs=scavs,role=role,tagged=tagged,
          allowed=pmcs if role!="assault" else scavs and tagged)) for pmcs in (False,True) for scavs in (False,True)]
    if role=="assault":
        rows.append(dict(kind="audience-source",episode=1,id=who,data=dict(profile=who,role=role,sid="Savage",expected=tagged,
            actualMainProfileNickname=tagged,sainFlag=tagged,sainActive=True,fromServer=True,nativeBotState="Active")))
    return rows

class AudienceEvidence(unittest.TestCase):
    def test_requires_both_scavs_and_both_pmcs(self):
        complete=one("u","pmcUSEC")+one("b","pmcBEAR")+one("s","assault")+one("p","assault",True)
        self.assertEqual(audit(complete)["result"],"observed")
        self.assertEqual(audit(complete[:-1])["missing"],["spt-player-scav"])

    def test_never_accepts_a_label_changed_after_generation_or_missing_setting(self):
        rows=one("p","assault",True)
        rows[-1]["data"]["actualMainProfileNickname"]=False
        self.assertEqual(audit(rows)["result"],"not-demonstrated")
        self.assertEqual(audit(one("p","assault",True)[1:])["result"],"not-demonstrated")

    def test_refuses_conflicting_records_for_one_actor_setting(self):
        rows=one("p","assault",True)
        duplicate=dict(rows[0],data=dict(rows[0]["data"],allowed=True))
        self.assertEqual(audit(rows+[duplicate])["result"],"not-demonstrated")
