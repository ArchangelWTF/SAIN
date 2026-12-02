"""Verify the tactical role gate against original SPT profiles and four independent setting combinations."""
from collections import defaultdict


def audit(rows):
    matrices = defaultdict(dict)
    conflicts = set()
    sources = {}
    for r in rows:
        who = r.get("id")
        d = r.get("data")
        if not who or not isinstance(d,dict):
            continue
        key = (r.get("episode"),who)
        if r.get("kind") == "audience-source" and d.get("profile")==who:
            if key in sources and d!=sources[key]:
                conflicts.add(key)
            sources[key]=d
        if r.get("kind") != "scope-probe" or any(type(d.get(k))!=bool for k in ("pmcs","scavs","tagged","allowed")):
            continue
        pair = (d["pmcs"],d["scavs"])
        value = (d.get("role"),d["tagged"],d["allowed"])
        if pair in matrices[key] and matrices[key][pair]!=value:
            conflicts.add(key)
        matrices[key][pair]=value
    valid = defaultdict(list)
    for key, matrix in matrices.items():
        if key in conflicts or len(matrix)!=4:
            continue
        role, tagged, _ = next(iter(matrix.values()))
        if role=="assault":
            source=sources.get(key,{})
            if (source.get("role")!=role or source.get("sid")!="Savage" or source.get("expected") is not tagged or
                source.get("actualMainProfileNickname") is not tagged or source.get("sainFlag") is not tagged or
                source.get("sainActive") is not True or source.get("fromServer") is not True or source.get("nativeBotState")!="Active"):
                continue
            category = "spt-player-scav" if tagged else "ordinary-scav"
        elif role in ("pmcUSEC","pmcBEAR"):
            category = role
        else:
            continue
        if all(r==role and tag==tagged and allowed==(pmcs if role!="assault" else scavs and tagged)
               for (pmcs,scavs),(r,tag,allowed) in matrix.items()):
            valid[category].append({"episode":key[0],"actor":key[1]})
    required={"pmcUSEC","pmcBEAR","ordinary-scav","spt-player-scav"}
    missing=sorted(required-valid.keys())
    return {"result":"observed" if not missing else "partial" if valid else "not-demonstrated",
            "evidence":dict(valid), "missing":missing}
