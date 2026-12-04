import unittest

from perception_trials import audit


def event(kind, actor, **data):
    return {"episode": 1, "id": actor, "t": 12, "kind": kind, "data": data}


def setup_pair(variant):
    return [
        event("scope", "a", role="pmcUSEC", ai=True),
        event("scope", "b", role="pmcBEAR", ai=True),
        event("pair", "a", hostile="b", variant=variant),
    ]


class PerceptionTrialTests(unittest.TestCase):
    def test_medical_and_reload_need_the_same_pmc_episode_and_native_eligibility(self):
        pair=setup_pair("self-action-choice")
        med=dict(target="b",hpBefore=60,hpAfter=32,carriesAid=True,controlledTreatmentOffer=True,urgent=False,
                 baseline="proceed",alternative="wait",after="proceed",seconds=1.2,nativeFirstAid=True,nativeBaseline=True)
        mag=dict(target="b",weapon="weapon",rounds=15,capacity=30,spare=True,ratio=.5,
                 alternative="hold",after="native reload",nativeAccepted=True)
        def verified(m,r):
            rows=pair+[event("lot2-medical-choice","a",**m),event("lot2-reload-choice","a",**r)]
            return any(x["phase"]=="medical and reload consumers verified" for x in audit(rows)["A05"])
        self.assertTrue(verified(med,mag))
        for change in ({"nativeFirstAid":False},{"nativeBaseline":False},{"urgent":True},{"target":"third"},{"seconds":.5}):
            self.assertFalse(verified(med|change,mag))
        for change in ({"spare":False},{"ratio":0},{"nativeAccepted":False}):
            self.assertFalse(verified(med,mag|change))

    def test_assault_needs_identification_real_ally_and_both_verdicts(self):
        data=dict(target="b",role="bossBully",boss="boss",ally="ally",sharedSquad=True,sawBoss=True,
                  direct=.8,cue=.7,roll=.99,baselineAccepted=True,directAccepted=False,cueAccepted=False,
                  lowAccepted=True,controlledOpportunity=True)
        def result(change):
            return audit(setup_pair("escort-assault")+[event("lot2-escort-assault","a",**(data|change))])["A14"]
        self.assertEqual(len(result({})),1)
        for change in ({"ally":"boss"},{"boss":"b"},{"sawBoss":False},{"cue":0},{"baselineAccepted":False},{"lowAccepted":False}):
            self.assertFalse(result(change))

    def test_opening_requires_concealment_after_distinct_peeks_by_the_observed_opponent(self):
        data = dict(target="b",goal="b",personal=True,near=True,visible=False,show=False,phase=5,required=3,bonus=15,cap=15)
        rows = [event("lot2-opening","a",**(data | change)) for change in
                [{},{"goal":"c"},{"show":True},{"visible":True},{"personal":False},{"phase":3},{"bonus":0},{"bonus":16}]]
        self.assertEqual(len(audit(setup_pair("repeated-opening")+rows)["E03"]),1)
        self.assertEqual(len(audit(setup_pair("maneuver-corner")+rows)["E03"]),1)
        self.assertFalse(audit(setup_pair("travel-pair")+rows)["E03"])

    def test_only_independent_aim_can_complete_a_lowered_sight_sequence(self):
        setup = setup_pair("travel-pair")
        sample = dict(target="b", goal="b", facing=False, cover=None, sightLowered=True,
                      physicalAds=False, speed=1, firing=False, route="SeekCoverAction")
        lower = event("lot2-travel","a",**sample)
        restore = event("lot2-travel","a",**(sample | dict(sightLowered=False, physicalAds=True, nativeAim=True))) | {"t":13}
        self.assertEqual([x["phase"] for x in audit(setup+[lower,restore])["M10"]], ["lowered","native-aim-restored"])
        idle = [event("lot2-travel","a",**(sample | dict(sightLowered=False,nativeAim=False))) | {"t":t}
                for t in range(13,31)]
        late = restore | {"t":31}
        self.assertEqual(audit(setup+[lower,*idle,late])["M10"][-1]["phase"],"native-aim-restored")
        self.assertEqual(len(audit(setup+[lower,*idle[:-2],late])["M10"]),1)
        self.assertEqual(len(audit(setup+[lower,*idle,late | {"data":late["data"] | {"nativeAim":False}}])["M10"]),1)
        for interruption in (event("lot2-controlled-input","a",target="b",input="ads-raised-on-native-route"),
                             event("lot2-travel","a",goal="third")):
            self.assertEqual([x["phase"] for x in audit(setup+[lower,interruption,restore])["M10"]], ["lowered"])

    def test_threat_requires_the_actual_goal_and_two_known_opponents(self):
        data = dict(third="c",paired="b",enemies=["b","c"],selected="c",goal="c",active=True,known=True,source="Vision")
        rows = [event("lot2-threat","a",**(data | change)) for change in
                [{},{"third":"b"},{"enemies":["c"]},{"goal":"b"},{"active":False},{"source":None}]]
        self.assertEqual(len(audit(setup_pair("third-contact")+rows)["A07"]),1)

    def test_only_the_played_step_received_by_its_listener_is_counted(self):
        setup = setup_pair("footstep-pair") + [event("lot2-step-playback","a",target="b",at=65)]
        args = dict(target="b",type="FootStep",byGait=True,baseRange=20,volume=1,distance=2,emitted=65,received=65.25)
        self.assertEqual(len(audit(setup+[event("lot2-step-heard","a",**args)] )["P01"]),1)
        for change in ({"emitted":64.8}, {"received":66.5}, {"target":"c"}, {"byGait":False}, {"distance":25}):
            self.assertFalse(audit(setup+[event("lot2-step-heard","a",**(args|change))])["P01"])

    def test_controlled_rush_cannot_complete_a_natural_pair(self):
        args = dict(target="b",age=.4,afterSprint=False,off=False,on=True,reasonOff="cantRush",
                    reasonOn="heardOpportunity",clue="heard-heal",confidence=.3,visible=False,complete=True,length=8)
        rows = setup_pair("heard-and-cover")+[event("lot2-eligible-rush","a",**args),
                  event("lot2-heard-rush","a",**(args|{"afterSprint":True,"reasonOn":"cantRush"}))]
        self.assertEqual([(x["phase"],x["mode"]) for x in audit(rows)["A10"]], [("heard","eligibility-enabled")])

    def test_expiry_requires_both_personal_sight_and_memory_while_hidden(self):
        seen = event("lot2-opponent-seen","a",target="b",actual="smg",clue="smg",source="seen-hands",confidence=.8,lifetime=5)
        memory = event("lot2-opponent-hidden","a",target="b",clue="smg",confidence=.5) | {"t":14}
        expired = event("lot2-opponent-hidden","a",target="b",clue=None,confidence=0) | {"t":18}
        setup = setup_pair("equipment-memory") + [seen]
        self.assertEqual([x["phase"] for x in audit(setup+[memory,expired])["A09"]], ["seen","remembered","expired"])
        self.assertEqual([x["phase"] for x in audit(setup+[expired])["A09"]], ["seen"])

    def test_heard_rush_requires_specific_reason_and_personal_heal(self):
        heard = dict(target="b",age=.4,afterSprint=False,off=True,on=True,reasonOff="enemyVulnerable",
                     reasonOn="heardOpportunity",clue="heard-heal",confidence=.3,visible=False,complete=True,length=8)
        cancel = event("lot2-heard-rush","a",**(heard | {"afterSprint":True,"reasonOn":"cantRush"})) | {"t":13}
        setup = setup_pair("heard-and-cover")
        self.assertEqual([x["phase"] for x in audit(setup+[event("lot2-heard-rush","a",**heard),cancel])["A10"]], ["heard","cancelled"])
        self.assertFalse(audit(setup+[event("lot2-heard-rush","a",**(heard | {"complete":False})),cancel])["A10"])

    def test_cover_displacement_must_follow_the_same_accepted_destination(self):
        depart = event("lot2-cover-departure","a",target="b",collider=543,published=True,valid=True,complete=True,range=3)
        def progress(collider):
            return event("lot2-cover-progress","a",target="b",collider=collider,elapsed=1.5,travelled=1,gain=.7) | {"t":13.5}
        setup = setup_pair("heard-and-cover") + [depart]
        self.assertEqual(len(audit(setup+[progress(543)])["C07"]),1)
        self.assertFalse(audit(setup+[progress(333)])["C07"])

    def test_device_requires_an_unchanged_control_and_preserved_modes(self):
        data = dict(feature="L03",target="b",owner="a",weapon="weapon",ids=["laser","lamp"],modes=[2,1],
                    afterModes=[2,1],afterControl=[True,True],after=[False,False],claimed=True,negative=False,
                    rest=True,stillFor=3,currentLayer=False)
        alterations = [{}, {"afterModes":[0,1]}, {"stillFor":2}, {"ids":["laser","laser"]}, {"afterControl":[False,True]}]
        rows = [event("lot2-device","a",**(data | update)) for update in alterations]
        self.assertEqual(len(audit(setup_pair("light-rest") + rows)["L03"]),1)
        self.assertFalse(audit(setup_pair("light-contact") + rows)["L03"])

    def test_cover_requires_an_unchanged_nonempty_published_snapshot_during_another_scan(self):
        data = dict(target="b",buffered=True,published=[12,34],pending=0,searching="None")
        previous = event("lot2-cover-scan","a",**data)
        current = event("lot2-cover-scan","a",**(data | dict(pending=1,searching="SearchingColliders"))) | {"t":13}
        setup = setup_pair("light-contact") + [previous]
        self.assertEqual(len(audit(setup + [current])["C07"]),1)
        self.assertFalse(audit(setup + [current | {"data":current["data"] | dict(published=[98])}])["C07"])

    def test_requires_distinct_third_pmc_at_matching_physical_distance(self):
        data = dict(third="c",primary="b",target="c",off=.6,on=.2,current=False,role="pmcBEAR",angle=91,distance=2,physical=2.1)
        changes = [{}, {"current":True}, {"third":"a"}, {"physical":4}, {"angle":30}, {"target":"b"}]
        rows = [event("lot2-third-sight","a",**(data | update)) for update in changes]
        result = audit(setup_pair("third-contact") + rows)
        self.assertEqual(len(result["P05"]),1)
        self.assertFalse(result["P05"][0]["control"])

    def test_variety_requires_same_seed_replay_and_disabled_control(self):
        picks = ["Hold","Search"] * 8
        sample = dict(target="b",visible=False,top=["Hold","Search","Cover"],varied=picks,
                      replay=picks,stable=["Hold"]*16,mistakes=["Search"]*16)
        changes = [{}, {"replay":picks[::-1]}, {"stable":picks}, {"visible":True}, {"varied":["Fallback"] * 16}]
        rows = [event("lot2-ranking","a",**(sample | update)) for update in changes]
        result = audit(setup_pair("third-contact") + rows)
        self.assertEqual(len(result["A04"]),1)
        self.assertEqual(len(result["A05"]),4)

    def test_requires_assigned_pmc_enemy_and_matching_scenario(self):
        readings = [event("lot2-gunfire", who, target=target, distance=9, near=True,
                          far=False, first=True, repeat=False) for who, target in [("a","b"), ("b","a"), ("a","x")]]
        self.assertEqual(len(audit(setup_pair("contact-pair") + readings)["P03"]), 1)
        self.assertFalse(audit(setup_pair("floor-pair") + readings)["P03"])
        self.assertFalse(audit(setup_pair("contact-pair")[1:] + readings)["P03"])

    def test_floor_requires_occlusion_indoors_and_expected_native_ratio(self):
        sample = dict(target="b", height=6, off=85, on=100, indoors=True, los=False, multiplier=.85)
        alternatives = [{}, {"on":90}, {"height":1}, {"los":True}, {"indoors":False}, {"on":-1}]
        rows = [event("lot2-floor", "a", **(sample | changes)) for changes in alternatives]
        self.assertEqual(len(audit(setup_pair("floor-pair") + rows)["P04"]), 1)

    def test_measurement_can_precede_target_scope(self):
        setup = setup_pair("contact-pair")
        sample = event("lot2-gunfire","a",target="b",distance=9,near=True,far=False,first=True,repeat=False)
        late = [r for r in setup if r["kind"] == "scope" and r["id"] == "b"]
        rows = [r for r in setup if r not in late] + [sample]
        self.assertFalse(audit(rows)["P03"])
        self.assertEqual(len(audit(iter(rows + late))["P03"]),1)

    def test_sight_control_is_separate_from_close_effect(self):
        rows = [event("lot2-sight","a",target="b",distance=d,on=on,off=.4)
                for d,on in [(7,.4), (2,.1), (2,.4), (10,.1)]]
        proof = audit(setup_pair("contact-pair") + rows)["P05"]
        self.assertEqual([x["control"] for x in proof], [True,False])

    def test_weapon_and_fear_readings_keep_independent_controls(self):
        data = dict(target="b", weapon="ak", fearOff=0, fear=.1, fearCalibrated=.5,
                    neutralClose=.5, neutralFar=0, neutralRange=30, close=.9, far=.25, range=20,
                    capacity=20, chamber=1, magRounds=20, ammo=1.05, barrelOnly=False)
        rows = [event("lot2-contact","a", **(data | changes)) for changes in
                [{}, {"fearOff":.1, "ammo":1}, {"neutralRange":20, "fearCalibrated":.2}]]
        result = audit(setup_pair("contact-pair") + rows)
        self.assertEqual(len(result["A06"]), 1)
        self.assertEqual([x["ammoMatches"] for x in result["A08"]], [True,False])
