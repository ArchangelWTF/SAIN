import unittest
from squad_environment_evidence import squad_measurements, squad_clip_context


def event(kind,t,actor,**data):
    return {"episode":0,"kind":kind,"id":actor,"t":t,"data":data}


def state(t,actor,x,visible=False,caption="SAIN:Action:Crossfire:Moving",action="SquadCombatAction",target="target"):
    return event("lot4-squad-map-state",t,actor,variant="mixed",group="group",contact=target,
                 opponent="target",visible=visible,position=[x,0,0],actual=action,caption=caption,moving=True)


def journal(t,stage,detail,kind="squad-approach",actor="wing"):
    return event("lot3-native-journal",t,actor,Kind=kind,Stage=stage,Detail=detail,Target="target")


class ObservationTests(unittest.TestCase):
    def setUp(self):
        self.ready=event("lot4-squad-ready",1,"lead",variant="mixed",wing="wing",target="target",targetIsAI=True)
        self.departure=[self.ready,journal(2,"executing","Crossfire"),state(2,"lead",4,True,caption=None),
                        state(2,"wing",0),state(2.5,"wing",1.3),journal(2.6,"finished","goalEnemyChanged")]

    def test_link_either_participant_to_each_real_projectile(self):
        self.ready["data"]["targetIsAI"]=False
        def held(t,item): return journal(t,"holding",item,"squad-throw","lead")
        def released(t,item): return journal(t,"released-with-holder",item,"squad-throw","wing")
        rows=[self.ready,held(2,"a"),released(4,"a"),released(4.1,"a"),released(7,"b"),
              held(12,"c"),released(16,"c"),held(18,"d"),released(28,"d")]
        proofs=squad_measurements(rows)
        self.assertEqual([(4,["lead","wing"]),(16,["lead","wing"])],
                         [(r["t"],r["participants"]) for r in proofs])
        self.ready["data"]["targetIsAI"]=True
        self.assertFalse(squad_measurements(rows))

    def test_partial_clip_identifies_only_the_actor_and_stage_in_frame(self):
        wrong=journal(4,"executing","ManeuverFlank")
        wrong["data"]["Target"]="previous"
        rows=[self.ready,journal(2,"executing","SecondaryEntrance","squad-approach","lead"),
              journal(3,"requested","item","squad-throw"),wrong,journal(6,"watching","exit","siege")]
        self.assertEqual(["S10"],[r["code"] for r in squad_clip_context(rows,0,"wing",2,4)])
        self.assertEqual([],squad_clip_context(rows,0,"wing",4,5))
        self.assertEqual([],squad_clip_context(rows,1,"wing",1,9))
        self.assertEqual([],squad_measurements(rows))

    def test_sighting_requires_same_target_and_partner(self):
        end=state(2.7,"wing",1.4,True,caption=None)
        self.assertEqual(["S01"],[r["code"] for r in squad_measurements(self.departure+[end])])
        self.departure[-1]["data"]["Detail"]="enemySpotted"
        self.assertEqual(["S01"],[r["code"] for r in squad_measurements(self.departure+[end])])
        end["data"]["contact"]="another target"
        self.assertFalse(squad_measurements(self.departure+[end]))
        end["data"]["contact"]="target"
        self.assertFalse(squad_measurements([r for r in self.departure if r["kind"]!="lot4-squad-map-state" or r["id"]!="lead"]+[end]))

    def test_yield_requires_live_command_and_displacement(self):
        before=state(2,"wing",0)
        signal=journal(2.2,"stepping clear","S07","maneuver")
        after=state(2.3,"wing",.25,caption="SAIN:Action:Clearing firing lane:Stepping aside")
        self.assertFalse(squad_measurements([self.ready,before,after]))
        self.assertEqual(["S07"],[r["code"] for r in squad_measurements([self.ready,before,signal,after])])
        after["data"]["position"]=[0,0,0]
        self.assertFalse(squad_measurements([self.ready,before,signal,after]))

    def test_maneuver_requires_travel_during_overlapping_support(self):
        flank=lambda t,x:state(t,"lead",x,caption="SAIN:Action:Squad maneuver:Moving")
        cover=lambda t:state(t,"wing",8,caption="SAIN:Action:Squad maneuver:Supporting")
        rows=[self.ready,flank(2,0),cover(2),flank(2.4,.15),cover(2.4)]
        self.assertFalse(squad_measurements(rows))
        proof,=squad_measurements(rows+[flank(2.8,.72),cover(2.8)])
        self.assertEqual(("S03",["lead","wing"]),(proof["code"],proof["participants"]))
        self.assertFalse(squad_measurements(rows+[flank(4.5,2),cover(4.5)]))

    def test_siege_assignment_alone_is_insufficient(self):
        rows=[self.ready,journal(2,"assigned","doorA","siege"),journal(2,"assigned","doorB","siege","lead")]
        self.assertFalse(squad_measurements(rows))
        watch="SAIN:Action:Squad siege:Watching exit"
        rows += [journal(3,"watching","doorA","siege"),journal(3,"watching","doorB","siege","lead"),
                 state(3.1,"wing",0,caption=watch,action="SiegeWatchAction"),
                 state(3.1,"lead",1,caption=watch,action="SiegeWatchAction")]
        self.assertEqual(["S11"],[r["code"] for r in squad_measurements(rows)])
        ended=journal(3.05,"coverage-lost","doorB","siege","lead")
        self.assertFalse(squad_measurements(rows[:5]+[ended]+rows[5:]))
        rows[-1]["t"]=4
        self.assertFalse(squad_measurements(rows))


if __name__=="__main__":
    unittest.main()
