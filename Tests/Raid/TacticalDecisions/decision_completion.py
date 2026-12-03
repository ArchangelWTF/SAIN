"""Shorten a scheduled DEV episode only after its real decision, search or ownership evidence."""
from decision_observations import audit


# None means that the entire feature contract must pass in this episode.
CASES = {
    (1, "hidden-refusal"): {"A01": None},
    (1, "visible-cover"): {"A02": None},
    (1, "contact-visibility"): {"A03": None},
    (4, "plan-progress"): {"A12": None},
    (4, "search-silence"): {"P02": None, "P08": None, "P09": ("visited_empty_contact_released", "fresh_evidence_reacquired")},
    (4, "search-stall"): {"P09": ("unstarted_search_released",)},
    (8, ""): {"I02": None},
}


def resolved(card, variant, rows, subject, hostile):
    obligations = CASES.get((card, variant or ""))
    if not obligations or not subject or not hostile or subject == hostile:
        return []
    pair = next((r for r in reversed(rows) if r["kind"] == "pair"), None)
    if (not pair or pair.get("id") != subject or pair["data"].get("hostile") != hostile
            or pair["data"].get("card") != card or (pair["data"].get("variant") or "") != (variant or "")):
        return []
    scoped = []
    for row in rows:
        if row.get("episode") != pair["episode"] or row["t"] < pair["t"]:
            continue
        if row["kind"] in {"card-error", "actors-retired", "card-reset"}:
            return []
        data = row.get("data")
        if row.get("id") == subject and isinstance(data, dict) and data.get("target") == hostile:
            scoped.append(row)
    if not scoped:
        return []
    verdicts = audit(scoped)["features"]
    labels = []
    for feature, wanted in obligations.items():
        contract = verdicts[feature]["contract"]
        checks = contract["checks"]
        if wanted is None and not contract["complete"]:
            return []
        clauses = checks.keys() if wanted is None else wanted
        if any(not checks[clause] for clause in clauses):
            return []
        labels.extend(feature + ":" + clause for clause in clauses)
    return labels
