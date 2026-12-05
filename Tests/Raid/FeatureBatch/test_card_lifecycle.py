import unittest
from copy import deepcopy

from card_lifecycle import execution_coverage, recoverable_cards


class CardErrors(unittest.TestCase):
    def setUp(self):
        self.plan = [dict(card=7,variant="lane"),dict(card=6)]
        self.scope = dict(card=7,variant="lane",session="raid",world=-4,hostile="bear")
        self.registry = "ready:retired previous actors subject=pmc hostile=bear ally=- registered=0 alive=0 indexed=0 spawner=0 SAIN=0 HORIZON=0"
        def row(t,kind,episode=0,id=None,**data):
            return dict(t=t,kind=kind,episode=episode,id=id,data=data)
        self.rows = [
            row(0,"raid",session="raid",world=-4), row(1,"pair",id="pmc",hostile="bear",card=7,variant="lane"),
            row(2,"bot",id="pmc"), row(3,"card-error",id="pmc",stage="scenario",error="stack",exceptionType="System.Exception",**self.scope),
            row(4,"engine-projectile",id="pmc"), row(5,"actors-retired"), row(6,"card-reset",subject="pmc",sceneReleased=True,registry=self.registry,**self.scope),
            row(7,"pair",episode=1,id="pmc2",card=6,variant="",hostile="bear2"), row(8,"bot",episode=1,id="pmc2"),
        ]
        self.rows[5]["data"]=self.registry

    def test_squad_can_continue_only_with_the_same_pair_and_wing(self):
        plan = [dict(card=4, variant=v) for v in ("squad-mixed", "squad-position")]
        first = dict(self.rows[1], data=dict(hostile="bear", **plan[0]))
        ended = dict(first, kind="squad-scene-ended", data=dict(wing="ally", variant="squad-mixed"))
        reused = dict(first, episode=1, data=dict(hostile="bear", wing="ally", reused=True, **plan[1]))
        retired = dict(self.rows[5], episode=1)
        rows = [self.rows[0], first, ended, reused, retired]
        self.assertTrue(execution_coverage(rows, plan, "observed")["complete"])
        for invalid in (rows[:2]+rows[3:], rows[:3]+[dict(reused,id="another"),retired],
                        rows[:3]+[dict(reused,data=dict(reused["data"],wing="another")),retired]):
            with self.assertRaises(ValueError):
                execution_coverage(invalid, plan, "observed")

    def test_completed_restart_keeps_observed_prefix_and_independent_card(self):
        rows, errors = recoverable_cards(self.rows,self.plan,True)
        self.assertEqual([0,1,2,3,5,6,7,8], [r["t"] for r in rows])
        self.assertEqual(6,errors[0]["resetAt"])
        self.assertEqual("pmc",errors[0]["subject"])

    def test_dangling_failure_is_permitted_only_as_a_prefix(self):
        rows,errors = recoverable_cards(self.rows[:5],self.plan,False)
        self.assertEqual([0,1,2,3],[r["t"] for r in rows])
        self.assertNotIn("resetAt",errors[0])
        with self.assertRaises(ValueError):
            recoverable_cards(self.rows[:5],self.plan,True)
        with self.assertRaises(ValueError):
            recoverable_cards(self.rows[:5]+self.rows[7:],self.plan,False)

    def test_signed_actor_world_and_plan_are_required(self):
        for key in ("hostile","world","session","variant","card","error","stage","exceptionType"):
            with self.subTest(key=key):
                rows=deepcopy(self.rows)
                rows[3]["data"][key]=None
                with self.assertRaises(ValueError):
                    recoverable_cards(rows,self.plan,False)
        rows=deepcopy(self.rows)
        rows[3]["id"]="other"
        with self.assertRaises(ValueError):
            recoverable_cards(rows,self.plan,True)

    def test_failed_or_wrong_cleanup_cannot_credit_another_episode(self):
        for field in ("registered","alive","indexed","spawner","SAIN","HORIZON","subject","hostile"):
            with self.subTest(field=field):
                rows=deepcopy(self.rows)
                rows[5]["data"]=self.registry.replace(field+"=",field+"=wrong")
                rows[6]["data"]["registry"]=rows[5]["data"]
                with self.assertRaises(ValueError):
                    recoverable_cards(rows,self.plan,True)
        for key in ("sceneReleased","subject","hostile","world","session","card","registry"):
            with self.subTest(key=key):
                rows=deepcopy(self.rows)
                rows[6]["data"][key]=None
                with self.assertRaises(ValueError):
                    recoverable_cards(rows,self.plan,True)

    def test_repeated_error_or_scope_change_inside_the_failed_episode_is_rejected(self):
        for duplicate in (self.rows[1],self.rows[3],self.rows[6]):
            with self.subTest(duplicate=duplicate["kind"]):
                rows=self.rows[:4]+[duplicate]+self.rows[4:]
                with self.assertRaises(ValueError):
                    recoverable_cards(rows,self.plan,False)

    def test_existing_uninterrupted_journals_are_unchanged(self):
        rows=self.rows[:3]
        self.assertEqual((rows,[]),recoverable_cards(rows,[],True))

    def test_execution_is_independent_of_menu_return_and_observed_prefix(self):
        prefix = execution_coverage(self.rows[:3],self.plan,"raid changed")
        self.assertFalse(prefix["complete"])
        self.assertEqual([0],prefix["activeAtEnd"])
        self.assertEqual([1],prefix["unstarted"])
        partial = execution_coverage(self.rows,self.plan,"observed")
        self.assertFalse(partial["complete"])
        self.assertEqual([0],partial["failed"])
        self.assertEqual([1],partial["activeAtEnd"])
        self.assertFalse(execution_coverage([],[],"timeout")["complete"])
        self.assertTrue(execution_coverage([],[],"observed")["complete"])

    def test_completed_cards_require_the_matching_retirement_and_clean_registries(self):
        rows = [self.rows[i] for i in (0,1,2,5)]
        self.assertTrue(execution_coverage(rows,self.plan[:1],"observed")["complete"])
        self.assertFalse(execution_coverage(rows,self.plan[:1],"raid changed")["complete"])
        for change in (self.registry.replace("subject=pmc","subject=other"),self.registry.replace("SAIN=0","SAIN=1")):
            with self.assertRaises(ValueError):
                execution_coverage(rows[:-1]+[dict(rows[-1],data=change)],self.plan[:1],"observed")
        with self.assertRaises(ValueError):
            execution_coverage(rows[:2]+[self.rows[7]],self.plan,"observed")
        with self.assertRaises(ValueError):
            execution_coverage(rows,[dict(card=4)],"observed")

    def test_setup_retry_requires_verified_retirement_and_two_fresh_actors(self):
        timeout = dict(self.rows[1], kind="setup-timeout", id="a", data=dict(subject="a",hostile="b",variant="lane",retry=True))
        cleanup = dict(self.rows[5], data=self.registry.replace("subject=pmc hostile=bear","subject=a hostile=b"))
        sequence = [self.rows[0], timeout, cleanup, self.rows[1], self.rows[5]]
        self.assertTrue(execution_coverage(sequence, self.plan[:1], "observed")["complete"])
        for bad in (sequence[:2]+sequence[3:], sequence[:3]+[dict(self.rows[1],id="a"),self.rows[5]]):
            with self.assertRaises(ValueError):
                execution_coverage(bad, self.plan[:1], "observed")
        expired = dict(timeout, id="c", data=dict(subject="c",hostile="d",variant="lane",retry=False))
        clean_again = dict(cleanup, data=cleanup["data"].replace("subject=a hostile=b","subject=c hostile=d"))
        following = [self.rows[7], dict(self.rows[5],episode=1,data=self.registry.replace("subject=pmc hostile=bear","subject=pmc2 hostile=bear2"))]
        result = execution_coverage(sequence[:3]+[expired,clean_again]+following,self.plan,"observed")
        self.assertEqual([0],result["failed"])
        self.assertEqual([1],result["completed"])
        self.assertFalse(result["complete"])
