import unittest

from decision_completion import CASES, resolved


def row(t, kind, **data):
    return {"t": t, "kind": kind, "episode": 17, "id": "p", "data": {"target": "e", **data}}


def pair(card, variant):
    return row(0, "pair", card=card, variant=variant, hostile="e")


def tac(t, feature, stage, detail=None):
    return row(t, "tactic-stage", feature=feature, stage=stage, detail=detail)


def stim(t, action):
    return row(t, "tactic-stimulus", action=action)


class Completion(unittest.TestCase):
    def test_scenarios_wait_for_evidence_on_the_current_actual_pair(self):
        examples = {
            (1, "hidden-refusal"): [
                row(1,"tactic-candidate",frame=10,visible=False,tactic="Flank",result="unavailable"),
                row(1,"tactic-candidate",frame=10,visible=False,tactic="Search",result="accepted"),
                tac(1.02,"A01","accepted","Search"), tac(1.1,"A01","started","SearchAction")],
            (1, "visible-cover"): [
                row(1,"tactic-candidate",frame=7,visible=True,tactic="Cover",result="accepted"),
                tac(1.02,"A02","accepted","SeekCover"), tac(1.1,"A02","started","SeekCoverAction"),
                row(2,"visible-cover-choice",tactic="Cover",coverDistance=2,actual="SeekCoverAction",native="SeekCover"),
                row(5,"visible-cover-choice",tactic="Shoot",coverDistance=24,actual="StandAndShootAction",native="StandAndShoot")],
            (1, "contact-visibility"): [
                stim(1,"short-occlusion"),tac(1.2,"A03","accepted"),
                row(1.21,"tactic-contact",visible=False,physicalLos=False,aimAge=.2),stim(1.4,"reacquire"),
                row(1.7,"tactic-contact",visible=True),stim(4,"long-occlusion"),
                row(6,"tactic-contact",visible=False,physicalLos=False,aimAge=2),tac(6.1,"A01","requested","Search")],
            (4, "plan-progress"): [
                row(1,"tactic-progress",sample=dict(State="tracking",MovementSeconds=1,ProgressMeters=.6)),
                row(2,"tactic-progress",sample=dict(State="paused",Pause="path")),row(3,"tactic-progress",sample=dict(State="arrived"))],
            (4, "search-stall"): [stim(1,"first-locomotion-input-withheld"),row(46,"tactic-contact",visible=False,visited=False),
                                   row(46.1,"tactic-search",stage="search-stalled-before-first-move")],
            (4, "search-silence"): [
                stim(1,"single-loot-cue"),row(16,"tactic-contact",visible=False,observed=False,heard=True,contactAge=15),
                row(16.1,"tactic-search",stage="silent-search",running=False),
                row(16.2,"tactic-search",stage="quiet-search",speed=.65,pose=.7,running=False,action="SearchAction"),
                row(17,"tactic-contact",visible=False,visited=False,position=[0,0,0],mark=[3,0,0]),
                row(21,"tactic-contact",visible=False,visited=True,position=[2,0,0],mark=[3,0,0],contactAge=20),
                row(21.1,"tactic-search",stage="search-check-position-empty"),stim(23,"new-contact-after-release"),
                row(24,"tactic-contact",visible=True),row(24.1,"tactic-gait",stage="native-restored",quietSpeed=.65,speed=1,visible=True)],
        }
        stages = (("seeking-combat","combat",False,True),("seeking-orbit","orbit",False,False),
                  ("seeking-sleep","sleep",True,False),("seeking-wake","orbit",False,False),
                  ("seeking-resumption","combat",False,True))
        examples[8,""] = [row(i+1,"handoff-observation",stage=s,owner=o,asleep=a,sees=v,generation=1+(i==4))
                          for i,(s,o,a,v) in enumerate(stages)]
        self.assertEqual(set(CASES),set(examples))
        for (card, variant), actions in examples.items():
            with self.subTest(card=card,variant=variant):
                def check(events):
                    return resolved(card,variant,[pair(card,variant)]+events,"p","e")
                self.assertTrue(check(actions))
                self.assertFalse(check(actions[:-1]))
                self.assertFalse(check(actions[:-1]+[dict(actions[-1],id="bystander")]))
                self.assertFalse(check(actions[:-1]+[dict(actions[-1],episode=15)]))
                self.assertFalse(check(actions[:-1]+[dict(actions[-1],data=dict(actions[-1]["data"],target="other"))]))
                self.assertFalse(check(actions+[row(56,"card-error")]))
                self.assertFalse(check(actions+[row(56,"actors-retired")]))
                self.assertFalse(resolved(card,variant,[pair(card,"wrong")]+actions,"p","e"))
                self.assertFalse(resolved(card,variant,actions,"p","e"))


if __name__ == "__main__":
    unittest.main()
