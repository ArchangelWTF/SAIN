"""Verify that a failed DEV card released its scene and actors before another card ran."""


def execution_coverage(rows, cards, reason):
    """Report execution independently of feature verdicts or the successful return to menu."""
    completed, pairs, errors = set(), {}, set()
    waiting, retired_setup = {}, {}
    handoff = None
    if cards:
        _, failures = recoverable_cards(rows, cards, reason == "observed")
        errors = {failure["episode"] for failure in failures}
        for row in rows:
            ep, data, kind = row["episode"], row["data"], row["kind"]
            if kind not in ("pair", "setup-timeout", "actors-retired", "squad-scene-ended"):
                continue
            if type(ep) is not int or not 0 <= ep < len(cards):
                raise ValueError("Unexpected card in raid journal")
            if kind in ("pair", "setup-timeout"):
                if ep in pairs or ep in waiting or ep in completed or (ep > 0 and ep-1 not in completed):
                    raise ValueError("Card advanced before its previous actors retired")
                identity = (row["id"], data.get("hostile"))
                if handoff is not None:
                    prior, expected, wing = handoff
                    if (kind != "pair" or ep != prior+1 or identity != expected or
                        data.get("reused") is not True or data.get("wing") != wing):
                        raise ValueError("Squad handoff changed actors")
                    handoff = None
                elif data.get("reused"):
                    raise ValueError("Missing previous squad handoff")
                if (not all(identity) or identity[0] == identity[1] or
                    set(identity).intersection(retired_setup.get(ep, ())) or
                    (data.get("variant") or "") != (cards[ep].get("variant") or "")):
                    raise ValueError("Incorrect pair or variant")
                if kind == "pair":
                    if data.get("card") != cards[ep]["card"]:
                        raise ValueError("Incorrect card")
                    pairs[ep] = identity
                else:
                    if data.get("subject") != identity[0] or data.get("retry") is not (ep not in retired_setup):
                        raise ValueError("Invalid setup retry")
                    waiting[ep] = identity, data["retry"]
            elif kind == "squad-scene-ended":
                expected = pairs.get(ep)
                wing = data.get("wing")
                if (not expected or ep in completed or ep in waiting or ep in errors or ep+1 >= len(cards) or
                    row["id"] != expected[0] or not wing or wing in expected or
                    data.get("variant") != cards[ep].get("variant") or
                    any(not ((spec.get("variant") or "").startswith("squad-") or spec.get("variant") == "frag-escape")
                        for spec in cards[ep:ep+2])):
                    raise ValueError("Invalid squad scene handoff")
                completed.add(ep)
                handoff = (ep, expected, wing)
            else:
                counts = dict(token.split("=", 1) for token in data.split() if "=" in token)
                expected = waiting[ep][0] if ep in waiting else pairs.get(ep)
                if (not expected or ep in completed or not data.startswith("ready:retired previous actors ") or
                    (counts.get("subject"),counts.get("hostile")) != expected or
                    any(counts.get(k) != "0" for k in ("registered","alive","indexed","spawner","SAIN","HORIZON"))):
                    raise ValueError("Retirement does not match the scheduled pair")
                if ep in waiting:
                    retired_setup[ep], retry = waiting.pop(ep)
                    if retry:
                        continue
                    errors.add(ep)
                completed.add(ep)
    return {"complete": reason == "observed" and len(completed) == len(cards) and not errors,
            "completed": sorted(completed - errors), "failed": sorted(errors),
            "activeAtEnd": sorted(set(pairs) - completed - errors),
            "unstarted": sorted(set(range(len(cards))) - set(pairs) - errors)}


def recoverable_cards(rows, cards, finished):
    if not any(row["kind"] in {"card-error", "card-reset"} for row in rows):
        return rows, []
    raid = rows[0]["data"]
    pairs = {}
    errors = []
    retained = []
    pending = None
    retired = None
    failed_episodes = set()
    for row in rows:
        kind, data, episode = row["kind"], row["data"], row["episode"]
        if pending is not None and episode != pending["episode"]:
            raise ValueError("A different card ran before cleanup of the interrupted one")
        if kind == "pair":
            if pending is not None or episode in failed_episodes:
                raise ValueError("An interrupted card received another pair")
            pairs[episode] = row
        if kind == "card-error":
            if pending is not None or episode in failed_episodes or not (0 <= episode < len(cards)):
                raise ValueError("Invalid DEV card interruption")
            pair = pairs.get(episode)
            plan = cards[episode]
            if not isinstance(data, dict) or not pair:
                raise ValueError("The interrupted card had no accepted pair")
            subject, hostile = pair["id"], pair["data"].get("hostile")
            if (not subject or not hostile or hostile == subject or row["id"] != subject or
                data.get("hostile") != hostile or data.get("world") != raid["world"] or data.get("session") != raid["session"] or
                data.get("card") != plan["card"] or (data.get("variant") or "") != (plan.get("variant") or "") or
                data["card"] != pair["data"].get("card") or (data.get("variant") or "") != (pair["data"].get("variant") or "") or
                not all(data.get(field) for field in ("stage", "exceptionType", "error"))):
                raise ValueError("Mismatched actor, scene, plan or error details in interrupted card")
            failed_episodes.add(episode)
            pending = dict(data, episode=episode, t=row["t"], subject=subject)
            errors.append(pending)
            retired = None
        elif kind == "actors-retired" and pending is not None:
            if not isinstance(data, str) or not data.startswith("ready:retired previous actors "):
                raise ValueError("Missing DEV actor retirement witness")
            counts = dict(token.split("=", 1) for token in data.split() if "=" in token)
            if (counts.get("subject") != pending["subject"] or counts.get("hostile") != pending["hostile"] or
                any(counts.get(k) != "0" for k in ("registered","alive","indexed","spawner","SAIN","HORIZON"))):
                raise ValueError("Actors from the interrupted card remained registered")
            retired = data
        elif kind == "card-reset":
            if (pending is None or retired is None or data.get("registry") != retired or data.get("sceneReleased") is not True or
                any(pending[k] != data.get(k) for k in ("card","variant","session","world","subject","hostile"))):
                raise ValueError("Interrupted card cleanup was not independently confirmed")
            pending["resetAt"] = row["t"]
            pending = retired = None
        if episode not in failed_episodes or kind in {"card-error", "card-reset", "actors-retired", "clip-ended"}:
            retained.append(row)
    if pending is not None and finished:
        raise ValueError("A finished run still has an interrupted card awaiting cleanup")
    return retained, errors
