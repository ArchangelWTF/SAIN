import unittest

from door_observations import audit


def row(t, kind, actor, **data):
    return {"t": t, "episode": 0, "kind": kind, "id": actor, "data": data}


def team():
    return row(.1, "door-team", "leader", leader="leader", ally="mate", hostile="enemy", link=4,
               sameNativeGroup=True, sameSainGroup=True)


def event(t, actor, action, plan="Trap", step="Hold", door=4):
    return row(t, "door-action", actor, door=door, action=action, plan=plan, step=step, position=[2, 0, 0])


def state(t,actor,plan,**extra):
    return row(t,"door-body",actor,link=4, target="enemy", nativeDecision="DoorTactic", step="Hold", plan=plan,
               position=[2,0,0],activeDoor=4 if actor=="leader" else -1, facing=[-1,0,0],**extra)


class ProofTests(unittest.TestCase):
    def test_setup_or_role_assignment_alone_proves_nothing(self):
        observations = [team(), event(1,"leader","door.role.overwatchAssigned")]
        self.assertTrue(all(v["result"]=="not-demonstrated" for v in audit(observations)["features"].values()))

    def test_lease_needs_two_real_allies_and_release_from_its_owner(self):
        events=[team(),event(1,"leader","reservation.acquired"),event(2,"mate","reservation.refused"),
                event(3,"leader","reservation.released")]
        def result(rows): return audit(rows)["features"]["D14"]["result"]
        self.assertEqual(result(events),"observed")
        for missing in range(len(events)):
            self.assertEqual(result(events[:missing]+events[missing+1:]),"not-demonstrated")
        self.assertEqual(result([*events[:3],event(3,"mate","reservation.released")]),"not-demonstrated")
        self.assertEqual(result([*events[:2],event(2,"enemy","reservation.refused"),events[-1]]),"not-demonstrated")
        self.assertEqual(result([*events[:2],event(2,"mate","reservation.refused",door=9),events[-1]]),"not-demonstrated")

    def test_support_needs_independent_position_and_leader_release(self):
        events=[row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1]),team(),
                event(1,"leader","door.start.normal.Trap"),event(1.1,"leader","door.role.overwatchAssigned"),
                event(1.2,"mate","door.role.start.Overwatch",plan="Overwatch"),
                state(1.8,"leader","Trap"),state(1.8,"mate","Overwatch",sessionDoor=4,supportLeader="leader",supportPoint=[2,0,0]),
                state(3,"mate","Overwatch",sessionDoor=4,supportLeader="leader",supportPoint=[2,0,0]),
                event(4,"leader","reservation.released"),event(6.1,"mate","door.end.Overwatch.leaderDone",plan="Overwatch")]
        def result(rows): return audit(rows)["features"]["D11"]["result"]
        self.assertEqual(result(events),"observed")
        self.assertEqual(result(events[:-1]),"not-demonstrated")
        events[6]["data"]["position"]=[10,0,0]
        self.assertEqual(result(events),"not-demonstrated")


if __name__=="__main__":
    unittest.main()
