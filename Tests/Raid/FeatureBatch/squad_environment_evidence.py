from collections import defaultdict
from itertools import combinations
from math import dist

GAS_VARIANTS = {"gas-cs": "CS", "gas-rda68": "RDA-68", "gas-rda78": "RDA-78"}

def squad_clip_context(rows, episode, actor, start, end):
    """Stages reached by the filmed actor during this clip, independently of the raid verdict."""
    events = [r for r in rows if r["episode"] == episode]
    ready = next((r for r in events if r["kind"] == "lot4-squad-ready"), None)
    if not ready or actor not in {ready["id"], ready["data"]["wing"]}:
        return []
    labels = {
        ("squad-approach","executing","ManeuverFlank"): ("S03","Le PMC filmé commence son contournement."),
        ("squad-approach","executing","ManeuverFire"): ("S03","Le PMC filmé prend le rôle d'appui."),
        ("squad-approach","executing","SecondaryEntrance"): ("S02","Le PMC filmé prend le chemin de l'entrée secondaire."),
        ("squad-throw","requested",None): ("S10","Le PMC filmé prépare son lancer coordonné."),
        ("squad-throw","holding",None): ("S10","Le PMC filmé tient l'angle pour le lanceur."),
        ("siege","watching",None): ("S11","Le PMC filmé prend son poste et surveille sa sortie."),
    }
    found = {}
    for r in events:
        if r["kind"] != "lot3-native-journal" or r["id"] != actor or not max(ready["t"], start) <= r["t"] <= end:
            continue
        d = r["data"]
        if d.get("Target") != ready["data"]["target"]:
            continue
        tag = labels.get((d["Kind"],d["Stage"],d["Detail"] if d["Kind"] == "squad-approach" else None))
        if tag:
            code, fact = tag
            found.setdefault(code, dict(code=code, t=r["t"], fact=fact))
    return list(found.values())

def squad_measurements(rows):
    results = []
    episodes = defaultdict(list)
    for row in rows:
        episodes[row["episode"]].append(row)
    for episode, events in episodes.items():
        ready = next((r for r in events if r["kind"] == "lot4-squad-ready"), None)
        if not ready:
            continue
        setup = ready["data"]
        members = {ready["id"], setup["wing"]}
        target = setup["target"]
        states = [r for r in events if r["kind"] == "lot4-squad-map-state" and r["id"] in members
                  and r["t"] >= ready["t"] and r["data"]["variant"] == setup["variant"]
                  and r["data"]["opponent"] == target and r["data"]["contact"] == target]
        journal = [r for r in events if r["kind"] == "lot3-native-journal" and r["id"] in members
                   and r["t"] >= ready["t"] and r["data"].get("Target") == target]
        def proof(code, row, fact, partner=None):
            if any(r["kind"]=="lot4-controlled-admission" and r["t"]<=row["t"] and
                   (r["data"]["solo"]!="None" or r["data"]["squad"]!="None") for r in events):
                fact="Entrée sollicitée auprès du planificateur natif sur le banc DEV. "+fact
            entry=dict(code=code, episode=episode, actor=row["id"], t=row["t"], observed=True, fact=fact)
            if partner is not None:
                entry["participants"] = sorted([row["id"],partner["id"]])
            results.append(entry)
        def poses(caption, action):
            return [r for r in states if r["data"]["caption"] == "SAIN:Action:"+caption and r["data"]["actual"] == action]
        # A participant can gain sight of the same opponent en route. The native
        # action hands over immediately in this case, even before reaching its endpoint.
        for start in (r for r in journal if r["data"]["Kind"] == "squad-approach" and
                      r["data"]["Stage"] == "executing" and r["data"]["Detail"] == "Crossfire"):
            end = next((r for r in journal if r["id"] == start["id"] and r["t"] >= start["t"]
                       and r["data"]["Kind"] == "squad-approach" and r["data"]["Stage"] == "finished"), None)
            if not end or end["data"]["Detail"] not in {"enemySpotted","goalEnemyChanged"}:
                continue
            moving = [r for r in poses("Crossfire:Moving","SquadCombatAction") if r["id"] == start["id"] and
                      start["t"] <= r["t"] <= end["t"] and r["data"]["moving"] and not r["data"]["visible"]]
            contact = next((r for r in states if r["id"] == start["id"] and
                           0 <= r["t"]-end["t"] <= .6 and r["data"]["visible"]),None)
            partner = any(r["id"] != start["id"] and abs(r["t"]-start["t"]) <= .5 and
                          r["data"]["visible"] for r in states)
            if len(moving) >= 2 and partner and contact:
                travel = dist(moving[0]["data"]["position"],moving[-1]["data"]["position"])
                if travel >= 1:
                    proof("S01", contact, f"Son équipier voyait déjà la cible. Le PMC a parcouru {travel:.1f} m en Crossfire avant de voir lui-même ce même adversaire et de rendre le contrôle au combat.")
                    break
        for code, label, departed, arrived in (("S01","Crossfire","Moving","In position"),
                                                ("S02","Secondary entrance","Approaching","Watching")):
            starts = poses(label+":"+departed,"SquadCombatAction")
            for finish in poses(label+":"+arrived,"SquadCombatAction"):
                begin = next((r for r in starts if r["id"] == finish["id"] and r["t"] < finish["t"]
                    and dist(r["data"]["position"],finish["data"]["position"]) > .5), None)
                room = any(r["kind"] == "lot4-native-room" and len(set(r["data"]["exits"])) >= 2 for r in events)
                if begin and (code != "S02" or room):
                    proof(code,finish,f"{label} : le même PMC a parcouru son trajet puis affiché {arrived}, avec la même cible.")
                    break
        starts = {}
        support = poses("Squad maneuver:Supporting","SquadCombatAction")
        for moving in poses("Squad maneuver:Moving","SquadCombatAction"):
            companion = next((r for r in support if r["id"] != moving["id"] and
                              r["data"]["group"] == moving["data"]["group"] and abs(r["t"]-moving["t"])<=.3),None)
            if not companion or not moving["data"]["moving"]:
                continue
            key=(moving["id"],companion["id"],moving["data"]["group"])
            begin,last=starts.get(key,(moving,moving))
            if moving["t"]-last["t"]>1:
                begin=moving
            starts[key]=(begin,moving)
            distance=dist(moving["data"]["position"],begin["data"]["position"])
            if distance>=.5:
                proof("S03",moving,f"Le même PMC a parcouru {distance:.1f} m pendant que son équipier exécutait le rôle de soutien, sur le même contact.",companion)
                break
        for signal in (r for r in journal if r["data"]["Kind"] == "maneuver" and
                       r["data"]["Detail"] == "S07" and r["data"]["Stage"] == "stepping clear"):
            before = next((r for r in reversed(states) if r["id"] == signal["id"] and 0 < signal["t"]-r["t"] <= .35),None)
            step = next((r for r in states if r["id"] == signal["id"] and 0 <= r["t"]-signal["t"] <= .45 and
                        r["data"]["caption"] == "SAIN:Action:Clearing firing lane:Stepping aside" and before and
                        dist(r["data"]["position"],before["data"]["position"]) > .15),None)
            if step:
                proof("S07",step,"La commande S07 du contrôleur de mouvement, son étiquette et le déplacement du même PMC sont enregistrés au passage d'un équipier qui tire.")
                break
        released_items = set()
        for release in (r for r in journal if r["data"]["Kind"] == "squad-throw" and r["data"]["Stage"] == "released-with-holder"):
            item = release["data"].get("Detail")
            if setup["targetIsAI"] is not False or not item or item in released_items:
                continue
            holder = next((r for r in journal if r["id"] != release["id"] and r["data"]["Kind"] == "squad-throw"
                           and r["data"]["Stage"] == "holding" and r["data"]["Detail"] == item
                           and 0 <= release["t"]-r["t"] <= 8), None)
            if holder:
                released_items.add(item)
                proof("S10",release,"Sur l'avatar DEV, le moteur a confirmé la libération de l'objet pendant que le second PMC tenait sa position.",holder)
        for a,b in combinations(poses("Squad siege:Watching exit","SiegeWatchAction"),2):
            if a["id"] == b["id"] or abs(a["t"]-b["t"]) > .3 or a["data"]["group"] != b["data"]["group"]:
                continue
            local = {}
            for record in journal:
                if record["data"]["Kind"] != "siege" or record["t"] > max(a["t"],b["t"]):
                    continue
                local[record["id"]] = record["data"]
            watching = [local.get(member["id"], {}) for member in (a,b)]
            if all(w.get("Stage") == "watching" and w.get("Detail") for w in watching) and watching[0]["Detail"] != watching[1]["Detail"]:
                proof("S11",a,"Les deux PMC surveillent simultanément deux sorties distinctes du même bâtiment pour le même contact.",b)
                break
    return results


def measurements(rows):
    results = squad_measurements(rows)
    events = defaultdict(list)
    for row in rows:
        events[row["episode"], row["id"]].append(row)
    for request in (r for r in rows if r["kind"] == "lot4-hostile-throw-input"):
        recipients = {request["data"]["first"], request["data"]["second"]}
        releases = {r["data"]["item"] for r in events[request["episode"], request["id"]]
                    if r["kind"] == "engine-projectile" and r["data"].get("phase") == "spawned"
                    and r["data"].get("owner") == request["id"] and 0 <= r["t"] - request["t"] <= 8}
        movements = []
        seen = set()
        for actor in sorted(recipients):
            for row in events[request["episode"], actor]:
                if row["kind"] != "lot4-native-escape" or row["t"] < request["t"]:
                    continue
                d = row["data"]
                tracked_release = bool(request["data"].get("item") and d.get("owner") == request["id"]
                    and d["item"] == request["data"]["item"] and d["grenade"] and d["age"] >= 0)
                if (d["enemy"] != request["id"] or (d["item"] not in releases and not tracked_release) or not d["noticed"] or
                    d["action"] != "AvoidGrenadeAction" or d["mode"] == "None" or not d["moving"] or d["velocity"] <= .1):
                    continue
                controlled = request["data"].get("origin") == "registered-stimulus"
                if controlled and request["data"].get("projectile") != d["grenade"]:
                    continue
                if actor not in seen and not controlled:
                    seen.add(actor)
                    results.append(dict(code="G05", episode=row["episode"], actor=actor, t=row["t"], observed=True,
                        fact=f"Le {d['personality']} exécute AvoidGrenadeAction ({d['mode']}) après détection native du projectile {d['item']}, à {d['age']:.2f} s."))
                if (d["caption"] == "SAIN:Action:Grenade escape:Moving to squad escape point" and
                    dist(d["goal"], d["danger"]) > dist(d["pos"], d["danger"]) + .5):
                    movements.append(row)
        for a,b in combinations(movements,2):
            x,y=a["data"],b["data"]
            if (a["id"] != b["id"] and abs(a["t"]-b["t"]) <= .3 and x["item"] == y["item"] and
                x["group"] == y["group"] and x["grenade"] == y["grenade"] and dist(x["goal"],y["goal"]) >= 3):
                results.append(dict(code="G06",episode=a["episode"],actor=a["id"],participants=sorted([a["id"],b["id"]]),t=a["t"],observed=True,
                    fact=(("Stimulus EFT enregistré et détection imposée aux deux PMC. " if request["data"].get("origin") == "registered-stimulus" else "") +
                        f"Deux membres du même groupe exécutent leur action native sur le projectile {x['item']}. Leurs trajets s'éloignent du projectile et leurs destinations diffèrent de {dist(x['goal'],y['goal']):.1f} m.")))
                break
    for (episode, actor), group in events.items():
        for r in (r for r in group if r["kind"] == "lot4-live-tactical-profile"):
            p = r["data"]
            if (p.get("applied") and p.get("native") and p.get("name") == "DEV migration"
                    and p.get("difficulty") == "Hard" and p.get("grenadeChance") == 41.5):
                results.append(dict(code="U05",episode=episode,actor=actor,t=r["t"],observed=True,
                    fact=f"Le client en raid a chargé le profil personnel DEV migration, base Hard, valeur 41,5 %, avec le preset SAIN {p['native']}."))
        squad_proofs = set()
        for r in (r for r in group if r["kind"] == "lot4-squad-actions"):
            target = r["data"]["enemy"]
            members = [m for m in r["data"]["members"] if m["same"] and m["target"] == target]
            advancing = {m["id"] for m in members if m["action"] == "RushEnemyAction" and
                         m["caption"] == "SAIN:Action:Squad assault:Advancing"}
            holding = {m["id"] for m in members if m["action"] == "FreezeAction" and
                       m["caption"] == "SAIN:Action:Squad rearguard:Holding position"}
            if len(advancing) < 2:
                continue
            proofs = {"S06": "Deux membres de la même escouade exécutent simultanément leur action d'assaut sur le même adversaire."}
            if holding - advancing:
                proofs["S12"] = "Un troisième membre tient sa position pendant l'assaut des deux autres sur le même adversaire."
            for code, fact in proofs.items():
                if code not in squad_proofs:
                    squad_proofs.add(code)
                    results.append(dict(code=code, episode=episode, actor=actor, t=r["t"], observed=True, fact=fact))
        for request in (r for r in group if r["kind"] in {"lot4-gas-throw-request", "lot4-gas-world-input"}):
            setup = request["data"]
            release = None
            if request["kind"] == "lot4-gas-world-input":
                templates = {"gas-cs":"6a5d6a5f4ed8c025a0a2cff0","gas-rda68":"6a9854e0788619fe8502a6b7","gas-rda78":"6a9854955358fa10380b8509"}
                if setup["registered"] and setup["template"] == templates.get(setup["variant"]):
                    release = request
            else:
                thrower = events.get((episode, setup["thrower"]), [])
                release = next((r for r in thrower if r["kind"] == "engine-projectile"
                                and r["data"].get("phase") == "spawned" and r["data"].get("item") == setup["item"]
                                and r["data"].get("owner") == setup["thrower"] and r["t"] >= request["t"]), None)
            if not release:
                continue
            samples = [r for r in group if r["kind"] == "lot4-gas-sample" and r["t"] >= release["t"]
                       and r["data"]["variant"] == setup["variant"]]
            expected = GAS_VARIANTS[setup["variant"]]
            inside = [r for r in samples if r["data"]["gas"] == expected and not r["data"]["withdrawal"]]
            if len(inside) < 2 or not any(r["data"]["flash"] and r["data"]["intensity"] >= .35 for r in inside):
                continue
            recovery = next((r for r in samples if r["t"] > inside[-1]["t"] and r["data"]["withdrawal"]
                             and not r["data"]["gas"] and r["data"]["intensity"] == 0 and not r["data"]["flash"]), None)
            if recovery:
                results.append(dict(code="G08",episode=episode,actor=actor,t=recovery["t"],variant=expected,observed=True,
                    fact=f"Volume {expected} lié à la grenade {setup['item']}. Exposition, effet visuel et récupération après la sortie observés sur le même PMC."))
        timers = [r for r in group if r["kind"] == "lot4-timer"]
        tested = set()
        for r in timers:
            data = r["data"]
            stock = [i for i in data["inventory"] if i["kind"] == "frag_grenade" and i["contact"] < 0 and i["seconds"] >= 2.5]
            if len({i["seconds"] for i in stock}) < 2:
                continue
            short = data["roof"] or data["distance"] < 20
            choice = (min if short else max)(stock,key=lambda i:i["seconds"])
            if data["selected"] == choice["id"] and data["actualEnvironment"] == "Indoor":
                tested.add((data["distance"], data["roof"]))
        if tested >= {(12,False),(35,True),(35,False)}:
            results.append(dict(code="G03", episode=episode, actor=actor, t=timers[-1]["t"],
                fact="Sur Factory, deux grenades de délais différents dans l'inventaire du PMC. Trois entrées contrôlées ont sélectionné l'objet attendu. La condition extérieure est simulée et ce contrôle ne mesure pas un lancer."))
        crossings = [r for r in group if r["kind"] == "lot4-squad-line" and r["data"]["sameSquad"]]
        stages = []
        for stage in range(3):
            samples = [r for r in crossings if r["data"]["stage"] == stage and r["data"]["clear"] == (stage != 1)]
            if not samples: break
            stages.append(samples)
        if len(stages) == 3 and len({r["data"]["mate"] for stage in stages for r in stage}) == 1:
            passive = all("rounds" in row["data"] for stage in stages for row in stage)
            fired = lambda row: row["data"]["rounds"] > row["data"]["initialRounds"]
            stopped = lambda row: (row["data"]["sawBlock"] and not row["data"]["clear"] and row["data"].get("blockedShots", 0) == 0 and row["data"]["elapsedSinceBlock"] >= 1.5
                                    and row["data"]["rounds"] == row["data"]["initialRounds"])
            shots = [r for r in group if r["kind"] == "lot4-squad-shot"]
            if passive and shots and not any(r["data"]["blocked"] for r in shots) and any(map(fired, stages[0])) and any(map(stopped, stages[1])) and any(map(fired, stages[2])):
                results.append(dict(code="S08",episode=episode,actor=actor,t=stages[1][0]["t"],
                    fact="Le compteur des tirs réels du même PMC a progressé avant le passage, est resté stable pendant au moins 1,5 s de blocage et a repris après le dégagement. Le banc a seulement lu le contrôle de tir.", observed=True))
            elif not passive:
                results.append(dict(code="S08",episode=episode,actor=actor,t=stages[1][0]["t"],
                    fact="Le contrôle du tireur est passé de libre à bloqué au passage du même équipier, puis à libre. Les tirs réels avant et après doivent être vérifiés séparément."))
        for release in (r for r in group if r["kind"] == "engine-projectile" and r["data"].get("phase") == "spawned"):
            ack = [r for r in group if r["kind"] == "throw" and r["data"].get("phase") == "thrown"
                   and abs(r["t"] - release["t"]) <= 8]
            forced = any(r["kind"] == "env-input" and r["data"].get("type") == "native-own-projectile-control"
                         and abs(r["t"] - release["t"]) <= 8 for r in group)
            decision = any(r["kind"] == "engine-arc" and r["data"].get("phase") == "thrown"
                           and r["data"].get("personal") and r["data"].get("valid") and
                           r["data"].get("item") == release["data"].get("item") and 0 <= release["t"] - r["t"] <= 8
                           for r in group)
            if ack and decision and not forced and release["data"].get("owner") == actor and release["data"].get("item"):
                results.append(dict(code="G01",episode=episode,actor=actor,t=release["t"],
                    fact="SAIN a accepté un lancer tactique et le jeu a créé le projectile de ce PMC. Objet " +
                        release["data"]["item"] + ".", observed=True))
    return results
