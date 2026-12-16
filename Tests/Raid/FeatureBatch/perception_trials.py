"""Read paired, native same-frame measurements from the Factory perception trial."""
import gzip
import json
import math
from pathlib import Path


def audit(rows):
    observations = {key: [] for key in ("A04", "A05", "A14", "A06", "A07", "A08", "A09", "A10", "P01", "P03", "P04", "P05", "L01", "L02", "L03", "C07", "E03", "M09", "M10")}
    pairs = {}
    self_actions = {}
    cover_samples = {}
    seen_weapons, retained_weapons, opportunity, departures = {}, set(), {}, {}
    played = {}
    lowered_at = {}
    last_travel = {}
    # Scope is emitted by each bot's update. A measurement can precede its target's first update.
    # Profile IDs identify a single actor in this archived raid.
    rows = list(rows)
    seen = {row["id"] for row in rows if row["kind"] == "scope" and
            row["data"].get("ai") is True and row["data"].get("role", "").lower() in {"pmcusec", "pmcbear"}}
    for row in rows:
        kind, actor, episode = row["kind"], row["id"], row["episode"]
        data = row.get("data") or {}
        if kind == "pair":
            lowered_at.pop((episode, actor, data["hostile"]), None)
            pairs[episode] = (actor, data["hostile"], data["variant"])
            continue
        if not kind.startswith("lot2-") or episode not in pairs or actor not in seen:
            continue
        subject, hostile, variant = pairs[episode]
        if actor != subject or hostile not in seen:
            continue
        def append(key, **extra):
            observations[key].append(dict(actor=actor, episode=episode, time=row["t"], **data, **extra))
        pair_key = (episode, actor, hostile)
        if variant == "self-action-choice" and data.get("target") == hostile and kind in ("lot2-medical-choice","lot2-reload-choice"):
            parts = self_actions.setdefault(pair_key, {})
            if kind == "lot2-medical-choice" and (data.get("hpBefore",0) > data.get("hpAfter",0) > 0
                    and data.get("carriesAid") is True and data.get("controlledTreatmentOffer") is True
                    and data.get("urgent") is False and data.get("baseline") == data.get("after") == "proceed"
                    and data.get("alternative") == "wait" and 1 <= data.get("seconds",0) < 5):
                parts["medical"] = dict(data)
                append("A05",phase="medical offer delayed then released")
            if kind == "lot2-reload-choice" and (data.get("spare") is True and data.get("nativeAccepted") is True
                    and data.get("weapon") and 0 < data.get("rounds",0) < data.get("capacity",0)
                    and .2 <= data.get("ratio",0) < .8 and data.get("alternative") == "hold"
                    and data.get("after") == "native reload"):
                parts["reload"] = dict(data)
                append("A05",phase="spare accepted after optional hold")
            if len(parts) == 2 and parts["medical"].get("nativeFirstAid") is True and parts["medical"].get("nativeBaseline") is True:
                append("A05",phase="medical and reload consumers verified",medical=parts["medical"],reload=parts["reload"])
            continue
        if variant == "escort-assault" and kind == "lot2-escort-assault" and data.get("target") == hostile:
            if (data.get("role") == "bossBully" and len({actor,hostile,data.get("boss"),data.get("ally")}) == 4
                    and data.get("boss") and data.get("ally") and data.get("sharedSquad") is True
                    and data.get("sawBoss") is True and 0 < data.get("direct",0) <= 1 and 0 < data.get("cue",0) <= 1
                    and .98 <= data.get("roll",0) <= 1 and data.get("baselineAccepted") is True
                    and data.get("directAccepted") is False and data.get("cueAccepted") is False
                    and data.get("lowAccepted") is True and data.get("controlledOpportunity") is True):
                append("A14",phase="squad commitment changed on recognized escort")
            continue
        if variant in ("repeated-opening", "maneuver-corner") and kind == "lot2-opening" and data.get("target") == hostile:
            if (data["goal"] == hostile and data["personal"] and data["near"] and not data["visible"] and not data["show"]
                    and data["phase"] >= 2 * data["required"] - 1 and 0 < data["bonus"] <= data["cap"]):
                append("E03")
            continue
        if variant == "third-contact" and kind == "lot2-threat" and data.get("paired") == hostile:
            third = data["third"]
            if (third and third not in (subject, hostile) and {third,hostile}.issubset(data["enemies"])
                    and data["selected"] in (hostile,third) and data["selected"] == data["goal"]
                    and data["active"] and data["known"] and data["source"]):
                append("A07")
            continue
        if variant == "footstep-pair" and data.get("target") == hostile:
            if kind == "lot2-step-playback":
                played[pair_key] = data["at"]
            if (kind == "lot2-step-heard" and pair_key in played and data["byGait"] is True
                    and data["type"] == "FootStep" and data["baseRange"] in (5,20) and data["volume"] > 0
                    and 0 < data["distance"] <= data["baseRange"] * data["volume"]
                    and abs(data["emitted"] - played[pair_key]) <= .001
                    and .18 <= data["received"] - data["emitted"] <= 1):
                append("P01", phase="personal-step")
                del played[pair_key]
            continue
        if kind == "lot2-controlled-input" or kind == "lot2-place":
            lowered_at.pop(pair_key, None)
        if kind == "lot2-travel" and data.get("goal") != hostile:
            lowered_at.pop(pair_key, None)
        if kind == "lot2-travel" and variant in ("travel-pair","heard-and-cover") and data.get("goal") == hostile:
            # ADS is handed back to SAIN. It can choose to take aim much later.
            # Require continuous observation from the lowering through the new native wish.
            if not 0 < row["t"] - last_travel.get(pair_key, -math.inf) <= 1:
                lowered_at.pop(pair_key, None)
            last_travel[pair_key] = row["t"]
            if (data["facing"] and data["cover"] and data["coverRange"] > 8 and
                    not data["sprint"] and data["speed"] > .5 and data["decision"] in ("SeekCover","Retreat")):
                append("M09", phase="facing")
            if (data["sightLowered"] and data["physicalAds"] is False and data["speed"] > .5
                    and not data["firing"] and data["route"] in ("SeekCoverAction","RushEnemyAction","AvoidGrenadeAction")):
                append("M10", phase="lowered")
                lowered_at[pair_key] = row["t"]
            elif (pair_key in lowered_at and row["t"] > lowered_at[pair_key]
                  and data["sightLowered"] is False and data["physicalAds"] is True and data.get("nativeAim") is True):
                append("M10", phase="native-aim-restored", loweredAt=lowered_at.pop(pair_key))
            continue
        if variant == "equipment-memory" and data.get("target") == hostile:
            if (kind == "lot2-opponent-seen" and data["actual"] and data["actual"] == data["clue"]
                    and data["source"] == "seen-hands" and 0 < data["confidence"] <= 1 and data["lifetime"] > 0):
                seen_weapons[pair_key] = row
                append("A09", phase="seen")
            elif kind == "lot2-opponent-hidden" and pair_key in seen_weapons:
                first = seen_weapons[pair_key]
                if data["clue"] == first["data"]["actual"] and 0 < data["confidence"] <= 1 and row["t"] > first["t"]:
                    if pair_key not in retained_weapons:
                        append("A09", phase="remembered")
                    retained_weapons.add(pair_key)
                elif (pair_key in retained_weapons and data["clue"] is None and data["confidence"] == 0
                      and row["t"] - first["t"] >= first["data"]["lifetime"]):
                    append("A09", phase="expired")
                    del seen_weapons[pair_key]
            continue
        if variant == "heard-and-cover" and data.get("target") == hostile:
            if kind in ("lot2-heard-rush","lot2-eligible-rush") and not data["visible"] and data["complete"] and data["length"] >= 0:
                mode = "natural" if kind == "lot2-heard-rush" else "eligibility-enabled"
                key = (*pair_key,mode)
                if (not data["afterSprint"] and data["on"] and data["reasonOn"] == "heardOpportunity"
                        and data["reasonOff"] != "heardOpportunity" and data["clue"] == "heard-heal" and data["confidence"] > 0):
                    if key not in opportunity:
                        append("A10", phase="heard", mode=mode)
                    opportunity[key] = row["t"]
                if (data["afterSprint"] and key in opportunity and row["t"] >= opportunity[key]
                        and data["reasonOn"] != "heardOpportunity"):
                    append("A10", phase="cancelled", mode=mode)
            if (kind == "lot2-cover-departure" and data["collider"] and data["published"] and data["valid"]
                    and data["complete"] and 2 < data["range"] < 20):
                departures[pair_key] = row
            if kind == "lot2-cover-progress" and pair_key in departures:
                start = departures[pair_key]
                if (data["collider"] == start["data"]["collider"] and 0 < data["elapsed"] <= 5
                        and 0 < row["t"] - start["t"] <= 6 and data["travelled"] >= .8 and data["gain"] >= .6):
                    append("C07", phase="movement", departure=start["t"])
            continue
        if variant in ("light-rest", "light-contact"):
            if data.get("target") != hostile:
                cover_samples.pop((episode, actor), None)
                continue
            if kind == "lot2-device":
                key = data["feature"]
                ids = data["ids"]
                if (not ids or len(set(ids)) != len(ids) or data["owner"] != actor or not data["weapon"]
                        or data["negative"] or not data["claimed"] or data["afterControl"] != [True]*len(ids)
                        or data["after"] != [False]*len(ids) or len(data["modes"]) != len(ids)
                        or data["modes"] != data["afterModes"]):
                    continue
                if key == "L01" and variant == "light-contact" and data["ambush"] and data["visible"] is False:
                    append(key)
                if key == "L02" and variant == "light-contact":
                    append(key)
                if key == "L03" and variant == "light-rest" and data["rest"] and data["stillFor"] > 2 and not data["currentLayer"]:
                    append(key)
            if kind == "lot2-cover-scan" and variant == "light-contact":
                previous = cover_samples.pop((episode,actor), None)
                if data["buffered"] and data["published"] and all(data["published"]):
                    cover_samples[episode,actor] = row
                    if (previous and previous["data"]["published"] == data["published"] and data["pending"] > 0
                            and data["searching"] == "SearchingColliders" and row["t"] > previous["t"]):
                        append("C07", previousTime=previous["t"])
            continue
        if variant == "third-contact" and kind == "lot2-third-sight":
            third = data["third"]
            if (not third or third in (subject,hostile) or {data["primary"],data["target"]} != {third,hostile}
                    or data["current"] or data["role"].lower() not in ("pmcusec","pmcbear")
                    or abs(data["physical"] - data["distance"]) > .5 or data["angle"] < 75):
                continue
            if data["distance"] >= 6 and 0 < data["off"] and math.isclose(data["on"],data["off"],abs_tol=1e-7):
                append("P05", control=True)
            if 0 < data["distance"] < 3 and 0 < data["on"] < data["off"]-1e-6:
                append("P05", control=False)
            continue
        if data.get("target") != hostile:
            continue
        if variant == "third-contact" and kind == "lot2-ranking":
            order = data["top"]
            picks = data["varied"]
            if data["visible"] or not 2 <= len(order) <= 3 or len(set(order)) != len(order):
                continue
            if (len(picks) == 16 and picks == data["replay"] and set(picks) <= set(order)
                    and len(set(picks)) > 1 and data["stable"] == [order[0]] * len(picks)):
                append("A04")
            mistakes = data["mistakes"]
            if len(mistakes) == 16 and set(mistakes) <= set(order[1:]) and len(set(mistakes)) == 1:
                append("A05")
            continue
        if variant not in {"contact-pair", "floor-pair"}:
            continue
        if kind == "lot2-contact":
            if data["fearOff"] == 0 and .5 <= data["fearCalibrated"] <= 1 and 0 <= data["fear"] <= 1:
                append("A06")
            neutral = (data["neutralClose"], data["neutralFar"], data["neutralRange"])
            actual = (data["close"], data["far"], data["range"])
            if data.get("weapon") and neutral == (.5, 0, 30) and actual != neutral:
                capacity = data.get("capacity")
                ammo_matches = False
                if capacity and not data.get("barrelOnly") and data.get("magRounds") is not None and data.get("chamber") is not None:
                    ammo_matches = math.isclose(data["ammo"], (data["magRounds"] + data["chamber"]) / capacity, abs_tol=1e-5)
                append("A08", ammoMatches=ammo_matches)
        if kind == "lot2-gunfire" and variant == "contact-pair":
            if data["distance"] > 4 and [data[k] for k in ("near", "far", "first", "repeat")] == [True, False, True, False]:
                append("P03")
        if kind == "lot2-floor" and variant == "floor-pair":
            if (data["height"] >= 5.5 and data["indoors"] and not data["los"] and
                    0 < data["off"] < data["on"] and math.isclose(data["off"] / data["on"], data["multiplier"], abs_tol=.005)):
                append("P04")
        if kind == "lot2-sight" and variant == "contact-pair":
            if 0 < data["distance"] < 3 and 0 < data["on"] < data["off"] - 1e-6:
                append("P05", control=False)
            elif data["distance"] >= 6 and data["off"] > 0 and math.isclose(data["on"], data["off"], abs_tol=1e-7):
                append("P05", control=True)
    return observations


def read(path):
    opener = gzip.open if path.suffix == ".gz" else open
    with opener(path, "rt", encoding="utf-8-sig") as file:
        return audit(json.loads(line) for line in file if line.strip())


if __name__ == "__main__":
    import argparse
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("journal", type=Path)
    args = cli.parse_args()
    print(json.dumps(read(args.journal), indent=2, allow_nan=False))
