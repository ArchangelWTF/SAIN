import unittest
from maneuver_trials import observations


def event(kind, actor, time, **data):
    return dict(episode=0,kind=kind,id=actor,t=time,data=data)


class ContactEvidence(unittest.TestCase):
    def test_short_peek_requires_cover_opening_and_return_with_physical_travel(self):
        pair=event("pair","a",0,hostile="b")
        def reached(t,name,x,step=5):
            return event("lot2-maneuver","a",t,feature="M03",phase=name,position=[x,0,0],target="b",parentStep=step)
        def proves(*rows):
            return any(v["phase"]=="returned to same cover" for v in observations([pair,*rows])["M03"])
        cover=reached(1,"reached cover",0)
        opening=reached(2,"reached firing opening",.38)
        back=reached(3,"reached cover",.03)
        self.assertTrue(proves(cover,opening,back))
        self.assertFalse(proves(cover,opening))
        self.assertFalse(proves(cover,reached(2,"reached firing opening",.05),back))
        self.assertFalse(proves(cover,opening,reached(3,"reached cover",.8)))
        self.assertFalse(proves(cover,opening,reached(3,"reached cover",.03,6)))
        self.assertFalse(proves(cover,opening,event("lot2-place","a",2.5,target="b"),back))

    def test_peek_needs_movement_on_both_legs_and_no_setup_teleport(self):
        pair=event("pair","a",0,hostile="b")
        def leg(t,phase,x,step=5):
            return event("lot2-maneuver","a",t,feature="M03",phase=phase,position=[x,0,0],target="b",parentStep=step)
        def proves(rows):
            return any(v["phase"]=="returned to same cover" for v in observations([pair,*rows])["M03"])
        end=event("bot","a",3.7,position=[1.05,0,0],target="b")
        first,second,third=leg(1,"retreat",0),leg(2,"peek",1),leg(3,"retreat",.1)
        self.assertTrue(proves([first,second,third,end]))
        for sample in (first,second,third,end):
            position=sample["data"]["position"]
            position[0],position[1]=position[1],position[0]
        self.assertFalse(proves([first,second,third,end]))
        for sample in (first,second,third,end):
            position=sample["data"]["position"]
            position[0],position[1]=position[1],position[0]
        self.assertFalse(proves([first,leg(2,"peek",0),third,end]))
        self.assertFalse(proves([first,second,leg(3,"retreat",.1,6),end]))
        self.assertFalse(proves([first,second,third,event("lot2-place","a",3.3,target="a"),end]))
        self.assertFalse(proves([first,second,third,event("lot2-place","a",3.3,target="b"),end]))

    def test_loss_requires_observed_squadmate_and_native_cover_action(self):
        pair=event("pair","a",0,hostile="b")
        loss=event("lot2-controlled-input","a",1,input="witnessed-dev-squadmate-loss",target="b",victim="c")
        state=dict(victim="c",dead=True,goal="b",target="b",reason="last-squadmate-down",rolled="LastAlly",action="SeekCoverAction")
        def proof(prefix, **changes):
            sample=event("lot2-ally-loss","a",2,**(state|changes))
            return observations([pair,*prefix,sample,sample])["A14-CLIENT"]
        self.assertEqual(len(proof([loss])),1)
        self.assertFalse(proof([]))
        for change in (dict(victim="d"),dict(dead=False),dict(goal="c"),dict(action="FreezeAction"),dict(rolled="LowAmmo")):
            self.assertFalse(proof([loss],**change))

    def test_corner_requires_native_progress_on_the_same_route(self):
        pair=event("pair","a",0,hostile="b")
        for code,extra in (("M05",dict(action="RushEnemyAction",chaseTarget="b",chaseState="moving",owned=True,requests=1,chaseEpisode=4)),
                           ("M08",dict(action="FreezeAction",holdTarget="b",step=True,holdEpisode=4,holdGoal=[3,0,0]))):
            data=dict(target="b",seen=True,destination=[3,0,0],**extra)
            first=event("lot2-corner-action","a",1,position=[0,0,0],**data)
            last=event("lot2-corner-action","a",1.3,position=[.8,0,0],**data)
            self.assertEqual(len(observations([pair,first,last,last])[code]),1)
            self.assertFalse(observations([pair,first,first])[code])
            self.assertFalse(observations([pair,first,event("lot2-place","a",1.1,target="b"),last])[code])
            self.assertFalse(observations([pair,first,last | {"id":"b"}])[code])

    def test_fire_pause_resumes_the_same_step_after_a_shot(self):
        pair=event("pair","a",0,hostile="b")
        def action(t,code,phase,seq=9,speed=0):
            return event("lot2-maneuver","a",t,feature=code,phase=phase,parentStep=seq,target="b",position=[1,0,0],speed=speed)
        first=[pair,action(1,"M02","stopped"),action(1.2,"M02","shot")]
        move=event("bot","a",1.9,position=[2,0,0],target="b")
        def count(rows): return sum(d["phase"]=="resumed after shot" for d in observations(rows)["M02"])
        self.assertEqual(count(first+[action(1.5,"M01","walk"),move]),1)
        walking_shot=action(1.2,"M02","shot",speed=1.6)
        self.assertEqual(count([*first[:2],walking_shot,action(1.5,"M01","walk"),move]),0)
        del walking_shot["data"]["speed"]
        self.assertEqual(count([*first[:2],walking_shot,action(1.5,"M01","walk"),move]),0)
        hop=event("bot","a",1.9,position=[1,1,0],target="b")
        self.assertEqual(count(first+[action(1.5,"M01","walk"),hop]),0)
        self.assertEqual(count(first+[action(1.5,"M01","walk"),event("lot2-place","a",1.7,target="b"),move]),0)
        self.assertEqual(count(first+[action(1.5,"M01","walk",10),move]),0)
        self.assertEqual(count(first+[event("lot2-place","a",1.3,target="b"),action(1.5,"M01","walk"),move]),0)
        self.assertEqual(count([pair,action(1.2,"M02","shot"),action(1.5,"M01","walk"),move]),0)

    def test_weave_switch_preserves_target_destination_and_displacement(self):
        pair = event("pair","a",0,hostile="b")
        start = dict(target="b",context="1",sprinting=True,goal=[5,0,1],position=[0,0,0],yaw=30)
        end = start | dict(position=[1.2,0,.4],yaw=-30)
        def proof(**changes):
            return observations([pair,event("lot2-weave","a",1,**start),event("lot2-weave","a",1.4,**(end|changes))])["M11"]
        self.assertEqual(len(proof()),1)
        for changes in (dict(goal=[8,0,1]),dict(target="c"),dict(context="2"),dict(position=[0,0,0]),dict(position=[0,.8,0]),dict(yaw=30)):
            self.assertFalse(proof(**changes))

    def test_outcome_requires_score_change_emergency_veto_and_real_pair(self):
        pair = event("pair","a",0,hostile="b")
        sample = dict(target="b",controlledHistory=True,liveContact=True,history=2,noResult=50,oneResult=50,
                      urgent=50,twoResults=40,health=1,ammo=.55,before="Push",after="Hold",urgentChoice="Push")
        def proof(**changes):
            return observations([pair,event("lot2-outcome-scoring","a",1,**(sample | changes))])["E04"]
        self.assertEqual(len(proof()),1)
        for changes in (dict(target="c"),dict(liveContact=False),dict(urgent=40),dict(twoResults=50),dict(after="Push")):
            self.assertFalse(proof(**changes))

    def test_outdoor_completion_requires_the_same_native_sequence_and_uninterrupted_actor(self):
        pair = event("pair","a",0,hostile="b")
        moving = dict(relocationTarget="b",relocationEpisode=1,relocation="moving",orders=1,target="b")
        arrival = moving | dict(relocation="holding",arrived=True,moved=True,travel=4,holding=True)
        first = event("lot2-outdoor-contact","a",1,**moving)
        last = event("lot2-outdoor-contact","a",3,**arrival)
        self.assertEqual(len(observations([pair,first,last,last])["M13"]),1)
        self.assertFalse(observations([pair,first,event("lot2-place","b",2,target="a"),last])["M13"])
        self.assertFalse(observations([pair,first,last | {"data":arrival | {"relocationEpisode":2}}])["M13"])
        peek = dict(feintTarget="b",feintEpisode=7,target="b",returned=True,feintMoved=True,exposed=True)
        legs = [event("lot2-outdoor-contact","a",t,**peek,leg=leg,feint=phase,completedPeeks=count)
                for t,leg,phase,count in [(1,"out","out",0),(2,"back","back",0),(3,"back","pause",1)]]
        self.assertEqual(len(observations([pair,*legs])["M14"]),1)
        self.assertFalse(observations([pair,*legs[1:]])["M14"])
        self.assertFalse(observations([pair,*legs[:-1],legs[-1] | {"data":legs[-1]["data"] | {"returned":False}}])["M14"])

    def test_move_is_correlated_to_the_same_actor_contact_episode_and_second(self):
        rows=[event("pair","a",0,hostile="b"),
              event("lot2-maneuver","a",1,target="b",position=[1,0,0],feature="M01",phase="walk"),
              event("bot","b",1.3,position=[10,0,0],target="a"),
              event("bot","a",1.3,position=[10,0,0],target="third"),
              event("bot","a",1.4,position=[1.7,0,0],target="b"),
              event("bot","a",3,position=[20,0,0],target="b")]
        self.assertEqual(observations(rows)["M01"][0]["afterMovement"],.7)

    def test_rejected_and_foreign_events_do_not_count_as_accepted_choices(self):
        rows=[event("pair","a",0,hostile="b"),
              event("tactic-stage","a",1,target="b",feature="A14-CLIENT",stage="requested",detail="Freeze"),
              event("tactic-stage","a",2,target="b",feature="A14-CLIENT",stage="started",detail="FreezeAction"),
              event("lot2-exposure","a",3,target="third",ai=True,local=.2,factor=1.2)]
        result=observations(rows)
        self.assertEqual(len(result["A14-CLIENT"]),1)
        self.assertEqual(result["L05"],[])

    def test_setup_teleports_do_not_count_as_native_movement(self):
        begin=[event("pair","a",0,hostile="b"),
               event("lot2-maneuver","a",1,target="b",position=[1,0,0],feature="M01",phase="walk")]
        end=event("bot","a",1.3,position=[20,0,0],target="b")
        for placement in [event("lot2-place","b",1.1,target="a"),
                          event("lot2-controlled-input","a",1.1,target="b",input="placed-at-native-initial-cover")]:
            self.assertEqual(observations(begin+[placement,end])["M01"][0]["afterMovement"],0)
        other=event("lot2-controlled-input","b",1.1,target="a",input="placed-at-native-initial-cover")
        self.assertEqual(observations(begin+[other,end])["M01"][0]["afterMovement"],19)
