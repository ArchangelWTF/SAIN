import unittest
from door_observations import audit


class ApproachRejection(unittest.TestCase):
    def test_only_the_same_actor_door_and_contact_can_establish_a_refusal(self):
        def row(t, kind, actor="PMC", **data):
            return dict(t=t, kind=kind, id=actor, episode=1, data=data)

        setup = row(0, "door-setup", door="office", link=4, hostile="enemy")
        for trigger, reason, expected in (("reservation.refused", "doorClaimedBy", "declined-claimed-door"),
                                          ("door.planFailed.noStackPointOnNavmesh", "noStackPointOnNavmesh", "declined-unusable-frame")):
            first = row(1, "door-action", door=4, action=trigger)
            reject = row(1.001, "door-action", door=-1, action="door.reject." + reason)
            fallback = row(1.2, "door-body", link=4, activeDoor=-1, target="enemy", nativeDecision="SeekCover", plan="None")

            def cases(*rest):
                return [e["variant"] for e in audit([setup, first, *rest])["features"]["D01"]["evidence"]]

            self.assertIn(expected, cases(reject, fallback))
            self.assertFalse(cases(fallback))
            self.assertFalse(cases(reject, dict(fallback, id="other")))
            self.assertFalse(cases(reject, dict(fallback, data=dict(fallback["data"], target="different"))))
            self.assertFalse(cases(reject, dict(fallback, data=dict(fallback["data"], link=9))))
            self.assertFalse(cases(reject, row(1.1, "door-action", door=4, action="reservation.acquired"), fallback))
            self.assertFalse(cases(dict(reject,data=dict(reject["data"],door=63)),fallback))

    def test_teammate_uses_its_own_observations_after_independent_group_confirmation(self):
        def row(t,kind,actor,**data): return dict(t=t,kind=kind,id=actor,episode=9,data=data)
        leader="lead"
        mate="friend"
        setup=row(0,"door-setup",leader,door="real",link=4,hostile="enemy")
        team=row(.8,"door-team",leader,leader=leader,ally=mate,hostile="enemy",link=4,sameNativeGroup=True,sameSainGroup=True)
        refused=row(1,"door-action",mate,action="reservation.refused",door=4)
        reject=row(1.004,"door-action",mate,action="door.holdReject.doorClaimedBy",door=-1)
        resumed=row(1.2,"door-body",mate,target="enemy",activeDoor=-1,link=4,nativeDecision="SeekCover",plan="None")
        def accepted(group, last=resumed):
            return [(e["actor"],e["variant"]) for e in audit([setup,group,refused,reject,last])["features"]["D01"]["evidence"]]
        self.assertEqual(accepted(team),[(mate,"declined-claimed-door")])
        for changed in ({"ally":"another"}, {"sameNativeGroup":False}, {"sameSainGroup":False},
                        {"leader":"another"}, {"hostile":"another"}, {"link":8}):
            self.assertFalse(accepted(dict(team,data=dict(team["data"],**changed))))
        self.assertFalse(accepted(dict(team,t=1.1)))
        self.assertFalse(accepted(team,dict(resumed,id="other")))
        reject.update(kind="door-contender",data=dict(link=4,leader=leader,accepted=False,reason="doorClaimedBy(lead)"))
        self.assertEqual(accepted(team),[(mate,"declined-claimed-door")])
        reject["data"]["reason"]="doorClaimedBy(different)"
        self.assertFalse(accepted(team))
