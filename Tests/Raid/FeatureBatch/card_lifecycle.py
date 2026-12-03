"""Verify that a failed DEV card released its scene and actors before another card ran."""


def execution_coverage(rows, cards, reason):
    """Report execution independently of feature verdicts or the successful return to menu."""
    completed, pairs, errors = set(), {}, set()
    if cards:
        _, failures = recoverable_cards(rows, cards, reason == "observed")
        errors = {failure["episode"] for failure in failures}
        for row in rows:
            ep, data = row["episode"], row["data"]
            if row["kind"] not in ("pair","actors-retired"):
                continue
            if type(ep) is not int or not 0 <= ep < len(cards):
                raise ValueError("Unexpected card in raid journal")
            if row["kind"] == "pair":
                if (ep in pairs or (ep > 0 and ep-1 not in completed) or
                    data.get("card") != cards[ep]["card"] or (data.get("variant") or "") != (cards[ep].get("variant") or "") or
                    not row["id"] or not data.get("hostile") or row["id"] == data["hostile"]):
                    raise ValueError("Pair or variant does not match the requested raid plan")
                pairs[ep] = row["id"], data["hostile"]
            else:
                counts = dict(token.split("=", 1) for token in data.split() if "=" in token)
                if (ep not in pairs or ep in completed or not data.startswith("ready:retired previous actors ") or
                    (counts.get("subject"),counts.get("hostile")) != pairs[ep] or
                    any(counts.get(k) != "0" for k in ("registered","alive","indexed","spawner","SAIN","HORIZON"))):
                    raise ValueError("Retirement does not match the scheduled pair")
                completed.add(ep)
    return {"complete": reason == "observed" and len(completed) == len(cards) and not errors,
            "completed": sorted(completed - errors), "failed": sorted(errors),
            "activeAtEnd": sorted(set(pairs) - completed - errors),
            "unstarted": sorted(set(range(len(cards))) - set(pairs))}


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
