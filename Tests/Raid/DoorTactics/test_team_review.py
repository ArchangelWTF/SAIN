import unittest

from door_team_review import physical_clear_variants


class PhysicalClearTests(unittest.TestCase):
    crossing = [dict(variant="selected-clear-and-physically-entered", actor="PMC", episode=2, link=37, times=[10, 25])]

    def action(self, at, name, actor="PMC", link=37):
        return dict(t=at, id=actor, episode=2, kind="door-action", data=dict(action=name, plan="Clear", door=link))

    def body(self, at, step, ready=False, grenade=False):
        return dict(t=at, id="PMC", episode=2, kind="door-body",
                    data=dict(plan="Clear", activeDoor=37, nativeDecision="DoorTactic", step=step, ready=ready, grenade=grenade))

    def variants(self, events):
        return [r["variant"] for r in physical_clear_variants(events, self.crossing)]

    def test_requires_matching_game_object_and_explosion_before_dash(self):
        start = self.action(13, "step.ClearThrow")
        wait = self.action(13.1, "step.ClearWait")
        spawn = self.action(14, "door.clear.projectileObserved")
        blast = self.action(17, "door.clear.explosionObserved")
        dash = self.action(18, "step.ClearDash")
        self.assertEqual(self.variants([start, wait, spawn, blast, dash]), ["own-blast-before-entry"])
        self.assertEqual(self.variants([start, wait, spawn, dash]), [])
        self.assertEqual(self.variants([start, wait, spawn, self.action(19, "door.clear.explosionObserved"), dash]), [])
        self.assertEqual(self.variants([start, wait, self.action(14, "door.clear.projectileObserved", actor="other"), blast, dash]), [])
        self.assertEqual(self.variants([start, wait, spawn, self.action(17, "door.clear.explosionObserved", link=38), dash]), [])

    def test_fake_requires_inventory_in_hands_and_ready_gun(self):
        draw = self.action(12, "step.ClearFakeDraw")
        item = self.body(12.5, "ClearFakeDraw", grenade=True)
        holster = self.action(13, "step.ClearFakeHolster")
        done = self.action(15, "door.clear.fake")
        gun = self.body(15.1, "ClearFakeHolster", ready=True)
        dash = self.action(16, "step.ClearDash")
        self.assertEqual(self.variants([draw, item, holster, done, gun, dash]), ["fake-holstered-and-entered"])
        self.assertEqual(self.variants([draw, holster, done, gun, dash]), [])
        self.assertEqual(self.variants([draw, item, holster, done, dash]), [])
        self.assertEqual(self.variants([draw, item, holster, done, gun, self.action(27, "step.ClearDash")]), [])

    def test_selection_only_gives_no_physical_variant(self):
        self.assertEqual(self.variants([self.action(12, "door.start.GigaChad.Clear")]), [])
        self.assertEqual(list(physical_clear_variants([], [])), [])
