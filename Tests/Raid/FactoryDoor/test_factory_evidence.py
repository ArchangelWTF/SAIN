import unittest
from datetime import datetime, timedelta, timezone

from factory_evidence import evaluate, interaction_cap, observed_approach, prepared_approach


class FactoryEvidenceTests(unittest.TestCase):
    start = datetime(2026, 12, 2, tzinfo=timezone.utc)

    def sensor(self, t, side, door_state, *, own=False, lateral=0, y=0, profile="pmc"):
        return {"utc": self.start + timedelta(seconds=t), "profileId": profile, "doorId": "door",
                "side": side, "lateral": lateral, "y": y, "halfWidth": .6,
                "doorState": door_state, "ownInteraction": own}

    def approach(self):
        return dict(bothPlanes=True, subjectReleased=True, hostileHeld=True, panelMeasured=True,
                    routesCheckedFromSubject=True, side=4.5, lateral=.04, halfWidth=.6)

    def path(self):
        return dict(profileId="pmc", targetId="bear", doorId="door", sainActive=True, manual=True, moving=True,
                    grounded=True, sameLink=True, paused=False, cancelled=False, corner=0, corners=3,
                    voxelLinkCount=2, nativePlaneM=1.1, panelPlaneM=.85)

    def test_setup_needs_actual_staging_and_an_aligned_origin(self):
        for edit in ({"bothPlanes": False}, {"hostileHeld": False}, {"subjectReleased": False},
                     {"panelMeasured": False}, {"routesCheckedFromSubject": False}, {"side": 0.1},
                     {"side": 18}, {"lateral": 4.2}, {"halfWidth": float("nan")}):
            with self.subTest(edit=edit):
                self.assertFalse(prepared_approach(dict(self.approach(), **edit)))

    def test_route_needs_current_actor_owner_voxel_and_both_planes(self):
        sensor = self.sensor(0, 1, "Shut")
        for edit in ({"profileId": "bear"}, {"targetId": "other"}, {"doorId": "other"}, {"sainActive":False},
                     {"manual":False}, {"moving":False}, {"grounded":False}, {"sameLink":False},
                     {"paused":True}, {"cancelled":True}, {"corner":3}, {"corners":129}, {"voxelLinkCount":0},
                     {"voxelLinkCount":49}, {"nativePlaneM":None}, {"panelPlaneM":None}, {"panelPlaneM":-1}):
            with self.subTest(edit=edit):
                row = dict(sensor, activeDoorPath=dict(self.path(), **edit))
                self.assertFalse(observed_approach(row, "pmc", "bear", "door"))
        row = dict(sensor, activeDoorPath=self.path())
        self.assertFalse(observed_approach(dict(row, side=-.7), "pmc", "bear", "door"))
        self.assertFalse(observed_approach(dict(row, doorState="Open"), "pmc", "bear", "door"))

    def test_interaction_speed_needs_a_physically_blocked_eligible_command(self):
        command = dict(ownInteraction=True, blocked=True, state="Interacting", slowRadius=1.5, routeDistanceM=1.0,
                       configuredCap=.25, requested=.8, limit=.25, after=.24, sprint=False)
        self.assertEqual(interaction_cap([command], 1.5)["status"], "observed")
        for edit in ({"blocked": False}, {"ownInteraction": False}, {"routeDistanceM": 2.4},
                     {"requested": .12}, {"slowRadius": 3.0}, {"routeDistanceM": None}):
            with self.subTest(edit=edit):
                self.assertEqual(interaction_cap([dict(command, **edit)], 1.5)["status"], "not-exercised")
        self.assertEqual(interaction_cap([command, dict(command, limit=1.0)], 1.5)["status"], "mismatch")
        self.assertEqual(interaction_cap([dict(command, sprint=True)], 1.5)["status"], "mismatch")

    def test_native_attribution_requires_concrete_action_during_same_physical_pass(self):
        trial = dict(scenario="sain-factory-door", map="factory4_day", profileId="dev", testTarget="sain-port")
        request = dict(trial, featureIds=["F-C01"])
        setup = dict(trial, subject="pmc", hostile="bear", session="raid")
        samples = [self.sensor(0, 1, "Shut"), self.sensor(.2, .5, "Interacting", own=True),
                   self.sensor(.4, .1, "Open"), self.sensor(.6, -.35, "Open")]
        action = dict(profileId="pmc", doorId="door", reason="slowing", utc=self.start + timedelta(seconds=.1))
        result = dict(trial, sainMvid="module", session="raid", doorId="door", botId="pmc", triggerUtc=self.start,
                      endUtc=self.start + timedelta(seconds=2),
                      samples=[{"value": dict(r, geometry="closed-leaf-collider", activeDoorPath=self.path())} for r in samples],
                      nativeDoorSetup=self.approach(),
                      nativeDoorEvents=[action], doorSettingsProof=dict(before=1.5, applied=3., during=3., after=1.5, restored=True))
        self.assertEqual(evaluate(result, setup, request)["status"], "pass")
        self.assertEqual(evaluate(dict(result, nativeDoorSetup=None), setup, request)["status"], "inconclusive")
        bad_path = [{"value": dict(item["value"], activeDoorPath=dict(self.path(), sameLink=False))}
                    for item in result["samples"]]
        self.assertEqual(evaluate(dict(result, samples=bad_path), setup, request)["status"], "inconclusive")
        # A synchronous movement callback can precede the next sensor frame.
        bad_path[1] = result["samples"][1]
        self.assertEqual(evaluate(dict(result, samples=bad_path), setup, request)["status"], "pass")
        for edit in ({"reason":"crossed"}, {"profileId":"somebody"}, {"doorId":"other"},
                     {"utc":self.start - timedelta(seconds=.01)}, {"utc":self.start + timedelta(seconds=1)}):
            with self.subTest(edit=edit):
                verdict = evaluate(dict(result, nativeDoorEvents=[dict(action, **edit)]), setup, request)
                self.assertTrue(verdict["physicalPass"])
                self.assertEqual(verdict["status"], "inconclusive")
        self.assertEqual(evaluate(dict(result, nativeDoorEvents=[]), setup, request)["status"], "inconclusive")
        self.assertEqual(evaluate(dict(result, samples=[]), setup, request)["status"], "inconclusive")
        self.assertEqual(evaluate(dict(result, doorSettingsProof={}), setup, request)["status"], "inconclusive")
        with self.assertRaises(ValueError):
            evaluate(dict(result, cometMvid="standalone"), setup, request)
        with self.assertRaises(ValueError):
            evaluate(result, dict(setup, subject="not-the-subject"), request)
