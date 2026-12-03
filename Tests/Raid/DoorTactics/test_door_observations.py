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
    def test_interrupted_approach_requires_the_same_door_and_native_restart(self):
        setup = row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1])
        third = row(1.05,"door-team","leader",thirdHostile=True,third="intruder",link=4)
        switched = row(2.4,"bot","leader",target="intruder")
        requested = event(8,"leader","door.resumeRequested")
        started = event(8.01,"leader","door.start.normal.Trap")
        accepted = event(8.08,"leader","door.resume")
        restored = state(8.1,"leader","Trap")
        rows = [setup,event(1,"leader","door.start.normal.Trap"),third,
                event(2,"leader","door.end.Trap.goalEnemyChanged"),switched,
                requested,started,accepted,restored]
        def proof(items):
            return bool(audit(items)["features"]["D12"]["evidence"])
        self.assertTrue(proof(rows))
        before_abort = [dict(r, t=1.75) if r is switched else r for r in rows]
        self.assertTrue(proof(before_abort))
        self.assertFalse(proof([*before_abort, row(1.95,"bot","leader",target="enemy")]))
        self.assertFalse(proof([dict(r, t=1.49) if r is switched else r for r in rows]))
        for missing in (third,switched,requested,started,accepted,restored):
            self.assertFalse(proof([r for r in rows if r is not missing]))
        self.assertFalse(proof([*rows[:-2],event(8.08,"leader","door.resume",door=9),restored]))
        # A later session cannot donate its accepted movement to the failed one.
        self.assertFalse(proof([*rows[:7],event(8.02,"leader","door.end.Trap.noPath"),
                                event(8.05,"leader","door.start.normal.Trap"),accepted,restored]))

    def test_signed_plane_crossing_does_not_count_as_arrival(self):
        door="factory-door"
        def transit(t,phase): return row(t,"transit","actor",door=door,phase=phase)
        def sample(t,x,z): return row(t,"bot","actor",position=[x,0,z])
        rows=[transit(1,"entry-selected"),row(1.001,"entry-geometry","actor",door=door,
              center=[0,0,0],axis=[1,0,0],halfWidth=.5,exit=[0,0,2.5]),
              sample(1.1,0,-1),transit(2,"entry-native-breach-observed"),
              transit(3,"entry-crossing"),sample(3.2,0,-.6),sample(3.7,0,.2),
              sample(4.2,0,1.9),transit(6.5,"entry-crossing-timeout")]
        report=audit(rows)
        self.assertFalse(report["features"]["D15"]["evidence"])
        trace=report["entryThresholds"][0]
        self.assertEqual((trace["before"]["signedMeters"],trace["after"]["signedMeters"]),(-.6,.2))
        self.assertEqual((trace["lastDistanceToExit"],trace["terminal"],trace["weaponReady"]),(.6,"entry-crossing-timeout",3))
        self.assertFalse(audit([*rows[:5],sample(3.2,2,-.6),sample(3.7,2,.2),*rows[7:]])["entryThresholds"])
        self.assertFalse(audit(rows[:3]+rows[4:])["entryThresholds"])

    def test_native_entry_refusal_requires_selection_and_continuous_observation(self):
        setup = row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1])
        def transit(t, phase):
            return row(t, "transit", "leader", door="worlddoor", phase=phase)
        history = [setup, transit(1, "entry-reservation-acquired"), transit(1.1, "entry-selected"),
                   transit(2, "entry-native-request-refused")]
        samples = [state(t, "leader", "None", movement="Idle") for t in (2.1, 2.4, 2.7, 3.0, 3.3)]
        def result(rows):
            return [e["variant"] for e in audit(rows)["features"]["D15"]["evidence"]]
        self.assertIn("native-refusal", result([*history,*samples]))
        self.assertFalse(result([*history[:2],history[-1],*samples]))
        self.assertFalse(result([*history,samples[0],samples[-1]]))
        samples[2]["data"]["movement"] = "BreachDoor"
        self.assertFalse(result([*history,*samples]))

    def test_setup_or_role_assignment_alone_proves_nothing(self):
        observations = [team(), event(1,"leader","door.role.overwatchAssigned")]
        self.assertTrue(all(v["result"]=="not-demonstrated" for v in audit(observations)["features"].values()))

    def test_missing_sensor_cannot_prove_absence_of_a_projectile(self):
        setup = row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1])
        rows = [setup,event(1,"leader","door.start.normal.Peek",plan="Peek"),
                event(2,"leader","fakeNade.drawn",plan="Peek"),
                state(2.1,"leader","Peek",grenade=True, ready=False),
                state(3,"leader","Peek",grenade=False, ready=True)]
        self.assertEqual(audit(rows)["features"]["D05"]["result"], "observed")
        unavailable = dict(t=0, episode=0, kind="missing-event", id="leader", data="OnOwnProjectile")
        self.assertEqual(audit([*rows, unavailable])["features"]["D05"]["result"], "not-demonstrated")
        self.assertEqual(audit([*rows, row(2.4,"projectile","leader",phase="registered")])["features"]["D05"]["result"],
                         "not-demonstrated")

    def test_interruption_can_finish_after_the_source_session_has_closed(self):
        setup = row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1])
        first = state(2.35,"leader","None", visible=True, ready=False); first["data"]["nativeDecision"]="Retreat"
        last = state(2.85,"leader","None", visible=True, ready=True); last["data"]["nativeDecision"]="Retreat"
        last["data"]["position"] = [2.4,0,0]
        move = event(2.34,"leader","emergencyRetreat.move")
        rows = [setup,event(1,"leader","door.start.normal.Peek",plan="Peek"),event(1.9,"leader","door.end.Peek.lost"),
                event(2.3,"leader","emergencyRetreat.start"),move,first,last]
        self.assertIn("visible-interruption", [e["variant"] for e in audit(rows)["features"]["D13"]["evidence"]])
        self.assertFalse(audit([r for r in rows if r is not move])["features"]["D13"]["evidence"])
        last["data"]["position"] = first["data"]["position"]
        self.assertFalse(audit(rows)["features"]["D13"]["evidence"])
        move["data"]["action"]="emergencyRetreat.hold"
        first["data"]["nativeDecision"]=last["data"]["nativeDecision"]="Freeze"
        self.assertTrue(audit(rows)["features"]["D13"]["evidence"])
        self.assertFalse(audit([r for r in rows if r is not last])["features"]["D13"]["evidence"])
        last["data"]["position"]=[2.5,0,0]
        self.assertFalse(audit(rows)["features"]["D13"]["evidence"])
        last["data"]["position"]=first["data"]["position"]
        rows[3]["data"]["door"] = 9
        self.assertFalse(audit(rows)["features"]["D13"]["evidence"])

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
        separate_group = [event(1.5,"enemy","reservation.acquired"),event(2.5,"enemy","reservation.released")]
        self.assertEqual(result([*events,*separate_group]),"observed")
        # A real actor can reserve the native link while its ally is still spawning.
        enrolled = dict(events[0],t=1.5)
        self.assertEqual(result([events[1],enrolled,*events[2:]]),"observed")
        self.assertEqual(result([events[1],event(1.3,"leader","reservation.released"),enrolled,*events[2:]]),"not-demonstrated")
        self.assertEqual(result([events[1],events[2],dict(enrolled,t=2.5),events[3]]),"not-demonstrated")

    def test_support_needs_independent_position_and_leader_release(self):
        events=[row(0,"door-setup","leader",link=4,door="worlddoor",hostile="enemy",center=[0,0,0],
                    axis=[0,0,1],normal=[1,0,0],start=[3,0,1]),team(),
                event(1,"leader","door.start.normal.Trap"),event(1.1,"leader","door.role.overwatchAssigned"),
                event(1.2,"mate","door.role.start.Overwatch",plan="Overwatch"),
                state(1.8,"leader","Trap"),state(1.8,"mate","Overwatch",sessionDoor=4,supportLeader="leader",supportPoint=[2,0,0]),
                state(3,"mate","Overwatch",sessionDoor=4,supportLeader="leader",supportPoint=[2,0,0]),
                event(4,"leader","reservation.released"),event(6.1,"mate","door.end.Overwatch.leaderDone",plan="Overwatch")]
        def result(rows): return audit(rows)["features"]["D11"]["result"]
        self.assertEqual(result(events),"partial")
        self.assertEqual(result(events[:-1]),"not-demonstrated")
        events[6]["data"]["position"]=[10,0,0]
        self.assertEqual(result(events),"not-demonstrated")


if __name__=="__main__":
    unittest.main()
