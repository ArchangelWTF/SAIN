import unittest

from environment_observations import FEATURES, audit, close_card


def event(category, t, actor="pmc", episode=1, **data):
    return dict(kind=category, t=t, episode=episode, id=actor, data=data)


def door_event(feature, phase, t, **data):
    return event("door-maintenance", t, feature=feature, phase=phase, door="office", **data)


def action(t, name, **data):
    return event("env-input", t, type=name, door="office", **data)


def cases(feature, rows):
    return audit(rows)["features"][feature]["observations"].keys()


class PhysicalEvidence(unittest.TestCase):
    def test_confirm_closure_from_the_native_animation_after_a_route_change(self):
        def sample(t,state,angle):
            return event("env-door",t,door="office",native=state,angle=angle,closing=True)
        rows=[action(1,"enable-close"),sample(1.7,"Open",90),
              door_event("C05","clear-to-close",1.9),
              door_event("C05","requested",2,native="Interacting",angle=90,open=90,shut=0),
              sample(2.4,"Interacting",58),sample(2.7,"Interacting",23),
              sample(3,"Shut",0),sample(3.3,"Shut",0)]
        self.assertIn("cleared-route",cases("C05",rows))
        invalid = {
            "wrong leaf":[*rows[:-1],event("env-door",3.3,door="hall",native="Shut",angle=0,closing=True)],
            "wrong observer":[*rows[:-1],dict(rows[-1],id="second")],
            "wrong episode":[*rows[:-1],dict(rows[-1],episode=2)],
            "only one closed sample":rows[:-1],
            "no interpolated angle":rows[:4]+rows[-2:],
            "callback missing":rows[:3]+rows[4:],
            "reopens during swing":rows[:6]+[sample(2.9,"Interacting",80)]+rows[6:],
            "nonfinite":rows[:5]+[sample(2.7,"Interacting",float("nan"))]+rows[6:],
            "different client request":rows+[door_event("C02","started",2.5)],
            "other bot takes over":rows+[dict(door_event("C05","requested",2.5),id="second")],
            "gap in capture":rows[:-1]+[sample(7,"Shut",0)],
            "closed state with open angle":rows[:-1]+[sample(3.3,"Shut",90)],
        }
        for case,observations in invalid.items():
            with self.subTest(case=case):
                self.assertNotIn("cleared-route",cases("C05",observations))

    def test_scoped_completion_requires_every_named_case(self):
        full = {key: {"observations": {case: object() for case in cases}} for key, cases in FEATURES.items()}
        for variant, expected in {
            "frozen": ["C02:frozen"], "unjam": ["C04:unjam"], "push-away": ["C04:push-away"],
            "closing": ["C05:off", "C05:occupied-sweep", "C05:cleared-route"],
            "": [f"{key}:{case}" for key in ("C02", "C03", "C04", "C05") for case in FEATURES[key]],
        }.items():
            with self.subTest(variant=variant):
                self.assertEqual(expected, close_card(variant, full))
                for missing in expected:
                    key, case = missing.split(":")
                    limited = dict(full, **{key: {"observations": {c: True for c in FEATURES[key] if c != case}}})
                    self.assertEqual([], close_card(variant, limited))
        self.assertEqual([], close_card("unrecognized", full))

    def test_setup_without_movement_never_proves_recovery(self):
        setup = action(2, "freeze-current-interpolation", target="Shut")
        requested = door_event("C02", "correction-requested", 3)
        end = door_event("C02", "confirmed-recovery", 4, native="Shut", angle=0)
        self.assertNotIn("frozen", cases("C02", [setup, requested]))
        self.assertIn("frozen", cases("C02", [setup, requested, end]))
        end["episode"] = 2
        self.assertNotIn("frozen", cases("C02", [setup, requested, end]))

    def test_normal_door_finishes_on_engine_state(self):
        start = door_event("C02", "started", 1)
        end = door_event("C02", "native-completed", 2, native="Open", angle=88)
        self.assertIn("normal", cases("C02", [start, end]))
        end["data"]["native"] = "Interacting"
        self.assertNotIn("normal", cases("C02", [start, end]))

    def test_neighbor_requires_an_independent_physical_contact(self):
        obs = event("env-panel-case", 1, kind="neighbor", door="office", collider=1, neighbor="hall",
                    neighborCollider=2, sourceSeparation=2, neighborSeparation=0, blocked=True)
        self.assertIn("adjacent-leaf", cases("C03", [obs]))
        for edit in (dict(neighbor="office"), dict(neighborCollider=1), dict(collider=None),
                     dict(neighborSeparation=.9), dict(sourceSeparation=.2)):
            with self.subTest(edit=edit):
                bad = dict(obs, data=dict(obs["data"], **edit))
                self.assertNotIn("adjacent-leaf", cases("C03", [bad]))

    def test_normal_motion_on_another_card_requires_a_complete_physical_transition(self):
        body=lambda t,state: event("door-body",t,door="office",link=34,nativeState=state)
        watch=lambda t,state: event("maintenance",t,door="office",feature="C02",phase=state)
        rows=[body(.8,"Shut"),watch(1,"started"),body(1.3,"Interacting"),watch(2,"native-completed"),body(2.2,"Open")]
        self.assertIn("normal", cases("C02",rows))
        for i in range(len(rows)):
            self.assertNotIn("normal",cases("C02",rows[:i]+rows[i+1:]))
        for extra in [watch(1.7,"correction-requested"),watch(1.7,"started")]:
            self.assertNotIn("normal",cases("C02",rows+[extra]))
        for edit in [dict(link=35),dict(door="annex"),dict(nativeState="Shut")]:
            bad=dict(rows[-1],data=dict(rows[-1]["data"],**edit))
            self.assertNotIn("normal",cases("C02",rows[:-1]+[bad]))
        for edit in [dict(t=8),dict(id="other"),dict(episode=9)]:
            self.assertNotIn("normal",cases("C02",rows[:-1]+[dict(rows[-1],**edit)]))

    def test_threshold_needs_distinct_ground_and_panel_points(self):
        row = event("env-panel-case", 1, thresholdAllowed=True, panelBlocked=True, width=1,
                    collider=12, door="office", threshold=[1, 0, 0], panel=[2, 0, 0],
                    turn=45, intermediate=True, kind="angled-threshold")
        self.assertEqual({"true-threshold", "partly-open"}, set(cases("C03", [row])))
        row["data"]["threshold"] = None
        self.assertFalse(cases("C03", [row]))

    def test_push_and_unjam_end_on_opposite_sides(self):
        rows = [door_event("C04", "push-away-requested", 0, angle=0),
                door_event("C04", "push-away-confirmed", 1, angle=-90, open=90, shut=0),
                door_event("C04", "unjam-requested", 2, angle=-90),
                door_event("C04", "unjam-confirmed", 3, angle=90, open=90, shut=0)]
        self.assertEqual({"push-away", "unjam"}, set(cases("C04", rows)))
        rows[-1]["data"]["angle"] = -90
        self.assertNotIn("unjam", cases("C04", rows))

    def test_sweep_requires_occupancy_then_a_clearance_on_the_same_leaf(self):
        rows = [action(1, "occupy-sweep"), door_event("C05", "sweep-occupied", 2),
                action(3, "vacate-sweep"), door_event("C05", "clear-to-close", 4)]
        self.assertIn("occupied-sweep", cases("C05", rows))
        rows[1]["data"]["door"] = "hall"
        self.assertNotIn("occupied-sweep", cases("C05", rows))

    def test_projectile_reuse_requires_native_release_and_same_item(self):
        def arc(t, phase, identity):
            return event("engine-arc", t, target="hostile", phase=phase, item="item",
                         valid=True, arc=identity, angle="native-angle", arcTarget=[2,1,1])
        rows = [arc(0,"prepared",2), arc(1,"thrown",3),
                event("engine-projectile", 2, owner="pmc", phase="spawned", projectile=12, item="item")]
        self.assertIn("engine-reuses", cases("G02", rows))
        self.assertNotIn("engine-reuses", cases("G02", [*rows, action(1.5, "native-own-projectile-control")]))
        for change in (dict(item="spare"), dict(arc=2), dict(arc=None), dict(arcTarget=[2,1,2])):
            with self.subTest(change=change):
                bad = dict(rows[1], data=dict(rows[1]["data"], **change))
                self.assertNotIn("engine-reuses", cases("G02", [rows[0], bad, rows[2]]))

    def test_completed_close_needs_the_native_shut_state(self):
        rows = [action(0, "close-default", enabled=False), door_event("C05", "disabled", 1),
                action(2, "enable-close"), door_event("C05", "clear-to-close", 3),
                door_event("C05", "requested", 4), door_event("C05", "confirmed-shut", 5, native="Shut")]
        self.assertEqual({"off", "cleared-route"}, set(cases("C05", rows)))
        rows[-1]["data"]["native"] = "Open"
        self.assertEqual({"off"}, set(cases("C05", rows)))

    def test_alternative_points_need_an_accepted_native_calculation(self):
        corner = event("engine-arc-result", 1, target="hostile", accepted=True, aimSource="corner", force=1)
        door = event("engine-arc-result", 2, target="hostile", accepted=True, aimSource="door", door="office",
                     doorState="Open", force=1)
        self.assertEqual({"corner-arc", "open-door-arc"}, set(cases("G02", [corner, door])))
        corner["data"]["accepted"] = False
        door["data"]["doorState"] = "Shut"
        self.assertFalse(cases("G02", [corner, door]))

    def test_virtual_blocker_and_ally_are_identified_independently(self):
        blocked = event("engine-arc-result", 1, target="hostile", accepted=False, blocker=55, contact=55)
        mate = event("engine-arc", 3, target="hostile", phase="friendly-near-target", ally="mate", friendlyDistance=2)
        rows = [action(0, "block-arc", target="hostile"), blocked,
                action(2, "friendly-nearby", target="hostile", sameGroup=True, ally="mate"), mate]
        self.assertEqual({"engine-rejects", "friendly-nearby"}, set(cases("G02", rows)))
        blocked["data"]["contact"] = 99
        mate["data"]["ally"] = "another"
        self.assertFalse(cases("G02", rows))

    def test_owner_reaction_requires_the_same_physical_object_and_cleanup(self):
        rows = [event("engine-projectile", 0, owner="pmc", phase="spawned", projectile=12),
                event("projectile", .01, phase="tracking", projectile=12),
                event("own-projectile-reaction", 1, owner="pmc", reaction="Scatter", projectile=12),
                event("engine-projectile", 2, owner="pmc", phase="exploded", projectile=12),
                event("projectile", 2, phase="exploded", projectile=12)]
        self.assertIn("own-object-reaction", cases("G04", rows))
        for index in range(len(rows)):
            self.assertNotIn("own-object-reaction", cases("G04", rows[:index] + rows[index+1:]))
        rows[3]["data"]["projectile"] = 53
        self.assertFalse(cases("G04", rows))


if __name__ == "__main__":
    unittest.main()
