import unittest
from collections import defaultdict
from door_support_evidence import simultaneous_support


def event(t, actor, kind, **data):
    return {"t": t, "id": actor, "episode": 1, "kind": kind, "data": data}


class DoorSupportEvidenceTests(unittest.TestCase):
    def trace(self, second_offset=0, second_distance=0):
        lead = "leader"
        team = event(0,lead,"door-team",link=1,ally="first",secondAlly="second",hostile="target",sameNativeGroup=True,
                     sameSainGroup=True,secondSainGroup=True,secondNativeGroup=True)
        actions = [event(1,lead,"door-action",door=1,action="door.role.overwatchAssigned"),
                   event(1.05,lead,"door-action",door=1,action="door.role.rearGuardAssigned"),
                   event(9,lead,"door-action",door=1,action="reservation.released")]
        actors = defaultdict(list)
        actors[1,lead].append(event(5.5,lead,"door-body",activeDoor=1,nativeDecision="DoorTactic",target="target"))
        for actor,role,offset in (("first","Overwatch",0),("second","RearGuard",second_offset)):
            body = actors[1,actor]
            body.append(event(2,actor,"door-action",door=1,action="door.role.start."+role))
            for tick in range(6):
                body.append(event(5+.2*tick+offset,actor,"door-body",sessionDoor=1,supportLeader=lead,plan=role,
                                  step="Hold",nativeDecision="DoorTactic",target="target",
                                  position=[0,0,second_distance if actor=="second" else 0],supportPoint=[0,0,0]))
            body.append(event(10,actor,"door-action",door=1,action="door.end."+role+".leaderDone"))
        return actors, [team], actions

    def test_requires_two_live_squadmates_at_their_positions_and_both_released(self):
        def proof(args):
            actors,team,actions = args
            return simultaneous_support(actors,1,"leader",1,"target",team,actions)
        self.assertTrue(proof(self.trace()))
        self.assertFalse(proof(self.trace(second_offset=2)))
        self.assertFalse(proof(self.trace(second_distance=3)))
        trace = self.trace()
        trace[1][0]["data"]["secondSainGroup"] = False
        self.assertFalse(proof(trace))
        trace = self.trace()
        trace[0][1,"second"].pop()
        self.assertFalse(proof(trace))
        trace = self.trace()
        trace[0][1,"second"][3]["data"]["target"] = "another"
        self.assertFalse(proof(trace))

    def test_native_leader_can_be_a_squadmate_and_both_posts_can_linger_after_release(self):
        actors, team, actions = self.trace()
        team[0]["id"] = "first"
        team[0]["data"]["ally"] = "leader"
        actors[1,"leader"].extend(actions)
        actions[-1]["t"] = 5.85
        proof = simultaneous_support(actors, 1, "first", 1, "target", team, [])
        self.assertTrue(proof)
        self.assertEqual(proof[1]["id"], "leader")
        self.assertEqual(sorted(row["id"] for row in proof[3:5]), ["first", "second"])
        self.assertLess(proof[8]["t"], actions[-1]["t"])
        self.assertLess(proof[9]["t"], actions[-1]["t"])
        team[0]["data"]["ally"] = "unrelated"
        self.assertFalse(simultaneous_support(actors, 1, "first", 1, "target", team, []))
