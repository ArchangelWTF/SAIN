import unittest

from decision_observations import audit


def event(t,kind,*,bot="one",enemy="two",ep=1,**data):
    return {"t":t,"id":bot,"episode":ep,"kind":kind,"data":{"target":enemy,**data}}


class DecisionEvidenceTests(unittest.TestCase):
    def test_refusal_matches_submitted_decision_and_real_action(self):
        trial=[
            event(1,"tactic-candidate",frame=10,visible=False,tactic="Flank",result="unavailable"),
            event(1,"tactic-candidate",frame=10,visible=False,tactic="Search",result="accepted"),
            event(1.02,"tactic-stage",feature="A01",stage="accepted",detail="Search"),
            event(1.1,"tactic-stage",feature="A01",stage="started",detail="SearchAction")]
        def proof(r):return audit(r)["features"]["A01"]["contract"]["complete"]
        self.assertTrue(proof(trial))
        for field,value in (("t",7),("episode",2),("id","another")):
            with self.subTest(field=field):
                self.assertFalse(proof(trial[:3]+[dict(trial[3],**{field:value})]))
        self.assertFalse(proof(trial[:3]+[event(1.04,"tactic-stage",feature="A01",stage="started",detail="FreezeAction")]))
        self.assertFalse(proof([event(.99,"env-input",enemy=[2,3,4])]+trial[:2]))

    def test_refusal_cannot_be_credited_to_a_later_unrelated_submission(self):
        trial=[
            event(2,"tactic-candidate",frame=10,visible=False,tactic="Flank",result="unavailable"),
            event(2,"tactic-candidate",frame=10,visible=False,tactic="Push",result="accepted"),
            event(8,"tactic-stage",feature="A01",stage="accepted",detail="Freeze"),
            event(8.1,"tactic-stage",feature="A01",stage="started",detail="FreezeAction")]
        self.assertFalse(audit(trial)["features"]["A01"]["contract"]["complete"])

    def test_one_occlusion_must_contain_the_hold_and_reacquisition(self):
        trial = [event(1,"tactic-stimulus",action="short-occlusion"),
                 event(1.3,"tactic-stage",feature="A03",stage="accepted"),
                 event(1.31,"tactic-contact",visible=False,physicalLos=False,aimAge=.3),
                 event(1.5,"tactic-stimulus",action="reacquire"),
                 event(1.7,"tactic-contact",visible=True)]
        def held(rows):
            return audit(rows)["features"]["A03"]["contract"]["checks"]["short_occlusion_then_reacquisition"]
        self.assertTrue(held(trial))
        self.assertFalse(held(trial[:3]+[event(1.45,"tactic-stimulus",action="retry-presentation")]+trial[3:]))
        self.assertFalse(held(trial[:2]+[event(1.31,"tactic-contact",visible=False,physicalLos=False,aimAge=5)]+trial[3:]))

    def test_quiet_gait_requires_the_subject_to_resume_walking_or_running(self):
        rows=[
            event(3,"tactic-search",stage="quiet-search",speed=.65,pose=.7,running=False,action="SearchAction"),
            event(5,"tactic-gait",stage="native-restored",quietSpeed=.65,speed=1,running=True)]
        self.assertTrue(audit(rows)["features"]["P02"]["contract"]["complete"])
        self.assertFalse(audit([rows[0],dict(rows[1],id="other")])["features"]["P02"]["contract"]["complete"])
        self.assertEqual(audit(rows[:1])["features"]["P02"]["result"],"partial")
        self.assertFalse(audit([rows[0],event(5,"tactic-gait",stage="native-restored",quietSpeed=.65,speed=.65,running=True)])["features"]["P02"]["contract"]["complete"])

    def test_a_teleport_is_not_movement_progress(self):
        def contract(distance):
            return audit([event(3,"tactic-progress",sample={
                "State":"tracking","ProgressMeters":distance,"MovementSeconds":1})])["features"]["A12"]["contract"]["checks"]["physical_progress"]
        self.assertTrue(contract(.12))
        self.assertFalse(contract(22))

    def test_a_real_native_search_stall_is_distinct_from_setup(self):
        rows=[event(2,"tactic-stimulus",action="first-locomotion-input-withheld"),
              event(47,"tactic-contact",visible=False,visited=False),
              event(47.13,"tactic-search",stage="search-stalled-before-first-move")]
        def stalled(r):return audit(r)["features"]["P09"]["contract"]["checks"]["unstarted_search_released"]
        self.assertTrue(stalled(rows))
        self.assertFalse(stalled(rows[:2]))
        self.assertFalse(stalled([dict(rows[0],t=33)]+rows[1:]))

    def test_silent_search_follows_a_stable_sound_mark_with_real_body_motion(self):
        def proof(path):
            events = [event(1,"tactic-stimulus",action="single-loot-cue"),
                      event(16,"tactic-contact",visible=False,observed=False,heard=True,contactAge=15),
                      event(16.1,"tactic-search",stage="silent-search",running=False)]
            for i, (x, mark) in enumerate(path):
                events.append(event(17+i,"tactic-contact",visible=False,visited=i==len(path)-1,
                                    position=[x,0,0],mark=[mark,0,0]))
            events.extend([event(29,"tactic-stimulus",action="new-contact-after-release"),
                           event(30,"tactic-contact",visible=True)])
            return audit(events)["features"]["P08"]["contract"]["complete"]
        self.assertTrue(proof([(0,8),(2,8),(4,8),(6,8)]))
        self.assertFalse(proof([(0,8),(6,8)]))
        self.assertFalse(proof([(0,8),(0,8),(0,2)]))
        self.assertFalse(proof([(0,8),(0,8),(0,8)]))

    def test_natural_silent_search_checks_the_walk_and_the_reacquired_opponent(self):
        def contact(t, x, **changes):
            sample = dict(heard=True, visible=False, observed=False, visited=False, running=False,
                          contactAge=15.6, action="Search", position=[x,0,0], mark=[5,0,0])
            return event(t,"tactic-contact",**(sample | changes))
        rows = [event(16,"tactic-search",stage="silent-search",running=False,action="Search"),
                contact(16.1,0), contact(16.6,1.3), contact(17.1,2.4), contact(17.6,3.8),
                contact(18.1,4.2,visible=True,observed=True,visited=True,action="StandAndShootAction")]
        def proves(trace):return audit(trace)["features"]["P08"]["contract"]["complete"]
        self.assertTrue(proves(rows))
        for i, patch in [(1,dict(contactAge=14)), (1,dict(heard=False)), (2,dict(mark=[16,0,0])),
                         (2,dict(position=[5,0,0])), (3,dict(action="RushEnemyAction")),
                         (-1,dict(action="Search")), (-1,dict(visited=False)), (-1,dict(mark=[4,0,0]))]:
            with self.subTest(i=i, patch=patch):
                copy = list(rows)
                copy[i] = dict(copy[i],data=copy[i]["data"] | patch)
                self.assertFalse(proves(copy))
        self.assertFalse(proves(rows[:-1] + [dict(rows[-1],id="different")]))
        self.assertFalse(proves(rows[:-1] + [dict(rows[-1],t=23)]))

if __name__=="__main__":
    unittest.main()
