"""Compile the production adapter's decision branches. Only EFT inputs and outputs are doubled."""
from pathlib import Path
src = Path(__file__).resolve().parents[3] / "SAIN"
def file(name):
    (source,) = src.rglob(name+".cs")
    return source.read_text(encoding="utf-8-sig")
def between(text,start,end):
    assert text.count(start)==1, start
    a=text.index(start)
    return text[a:text.index(end,a+len(start))]
observation=file("EnemyDecisionClass.Observation")
utility=file("EnemyDecisionClass.CombatUtility")
hearing=file("EnemyHearing")
care=file("SelfActionDecisionClass")
search=file("SearchPathFinder")
freeze=between(utility,"float held =","                var prior")
clock=between(utility,"if (!holding && Bot.Decision","                rankedHidden")
ranked=between(utility,"bool holdSkipped =","\n    }")
ready=between(utility,"c.GrenadeReady =","        if (!enemy.IsVisible && c.GrenadeReady")
stock=between(utility,"private bool HasMedicalRetreatStock","    private CombatContact CaptureCombatContact")
sound=between(hearing,"internal bool HeardNearbyFootstep","    private const float REPORT")
record=between(hearing,"lastFootstepAt = report.soundType","        EnemyPlace place")
medical=between(care,"if (e?.LastKnownPosition is not","            frame.Visible")
end=between(search,"private bool ReachedEndOfPartialPath","    private const float ARRIVE_DISTANCE")
def native_method(text,name):
    import re
    return re.search(r"(?ms)^    (?:private|internal) [^\n]+?\b"+name+r"\([^\n]*\)\n    \{.*?^    }",text).group(0)

observers="\n".join(native_method(observation,n) for n in ("NotifyAction","RequestTactic","ObserveNativeDecision","EndObservedRequest","ClearTacticalObservation"))
code="""
using System.Numerics;
partial class Probe {
    """+observers+"""
    """+between(utility,"private Action<string, CombatTactic, double, string> utilityReaders","    private bool TryCombatUtility")+"""
    public void Clock(bool same,bool holding,float now,float stamp) {
        """+freeze+clock+"""
    }
    public bool Select(Rank ranking, Enemy enemy,float now,bool visible,bool shotAt,
        out ECombatDecision result) {
        result=ECombatDecision.None;
        """+ranked+"""
    }
    public void Eligibility() { """+ready+""" }
    """+stock+"""
    public bool RetreatStock(bool visible, bool cover, double health) => HasMedicalRetreatStock(visible,cover,health);
}
class Hearing {
    private float lastFootstepAt=float.NegativeInfinity;
    private Vector3 lastFootstepPosition;
    """+sound.replace(".sqrMagnitude",".LengthSquared()")+"""
    public void Report(Report report, float currentTime) {
        """+record+"""
    }
}
partial class Care {
    public bool Threat(Enemy[] enemies) {
        frame.Footsteps=false;
        foreach(var e in enemies){
            """+medical+"""
        }
        return frame.Footsteps;
    }
}
partial class Route {
    const float ARRIVE_DISTANCE=2;
    """+end.replace(".sqrMagnitude",".LengthSquared()")+"""
    public bool Arrived(Enemy enemy) => ReachedEndOfPartialPath(enemy);
}
"""
out=Path("obj/Arbitration.generated.cs")
out.parent.mkdir(exist_ok=True)
out.write_text(code, encoding="utf-8")
