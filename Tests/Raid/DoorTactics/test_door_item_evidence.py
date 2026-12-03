import unittest

from door_item_evidence import other_door_feints, other_door_interruptions


class ActiveDoorFeints(unittest.TestCase):
    def test_requires_matching_owned_item_sequence_on_the_actual_door(self):
        def body(t, item, ready):
            return dict(t=t, kind="door-body", data=dict(activeDoor=59, target="same", nativeDecision="DoorTactic",
                                                         item=item, ready=ready, grenade=not ready))
        def action(t, name):
            return dict(t=t, kind="door-action", data=dict(door=59, action=name))
        rows = [body(1, "gun", True), body(2, "grenade", False), action(2.2, "fakeNade.drawn"),
                action(2.21, "fakeNade.putAwayOnLand"), body(3.9, "gun", True)]
        audit = lambda: list(other_door_feints(rows, 2, "same"))
        self.assertEqual(len(audit()), 1)
        for field, value in (("target", "other"), ("activeDoor", 2), ("item", "other"), ("ready", False)):
            previous = rows[-1]["data"][field]
            rows[-1]["data"][field] = value
            self.assertFalse(audit())
            rows[-1]["data"][field] = previous
        rows.append(dict(t=3.1, kind="projectile", data={}))
        self.assertFalse(audit())

    def test_interruption_needs_the_actual_item_visibility_reaction_and_recovery(self):
        def body(t, link, ready, decision, x):
            return dict(t=t, kind="door-body", data=dict(activeDoor=link, target="same", ready=ready,
                        grenade=not ready, visible=True, nativeDecision=decision, position=[x,0,0]))
        def event(t, name):
            return dict(t=t, kind="door-action", data=dict(action=name,door=59))
        cue = dict(t=1,kind="door-input",data=dict(link=59,stagedLink=2,hostile="same",type="interrupt-visible"))
        rows = [body(.9,59,False,"DoorTactic",0),cue,event(1.2,"emergencyRetreat.start"),
                event(1.3,"emergencyRetreat.move"),body(1.4,-1,False,"Retreat",0),
                body(1.7,-1,False,"Retreat",.4),body(2,-1,True,"Shoot",.5)]
        audit = lambda: list(other_door_interruptions(rows, 2, "same"))
        self.assertEqual(len(audit()), 1)
        rows[-2]["data"]["position"] = [.03,0,0]
        self.assertFalse(audit())
        rows[-2]["data"]["position"] = [.4,0,0]
        cue["data"]["link"] = 20
        self.assertFalse(audit())
