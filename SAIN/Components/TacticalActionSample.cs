namespace SAIN.Components;

// A confirmed event remains readable between marker samples. Ownership changes clear it immediately.
internal sealed class TacticalActionSample
{
    private string _label;
    private float _until;

    internal string Read(float now)
    {
        return now < _until ? _label : null;
    }

    internal void Clear()
    {
        _label = null;
    }

    internal void Observe(string feature, string stage, float now)
    {
        if (string.IsNullOrEmpty(stage))
        {
            return;
        }

        var next = (feature, stage) switch
        {
            ("G01", "projectile released") => "SAIN:Action:Grenade throw:Left hand",
            ("S07", "waiting on squad shot") => "SAIN:Action:Firing lane:Waiting for squadmate",
            ("S07", "stepping clear") => "SAIN:Action:Clearing firing lane:Stepping aside",
            ("M01", "walk") => "SAIN:Action:Combat step:Started moving",
            ("M01", "displaced on owned route") => "SAIN:Action:Combat step:Moved",
            ("M02", "stopped") => "SAIN:Action:Pause to fire:Stopped",
            ("M02", "shot") => "SAIN:Action:Pause to fire:Shot fired",
            ("M03", "peek") => "SAIN:Action:Corner peek:Stepping out",
            ("M03", "retreat") => "SAIN:Action:Corner peek:Returning to cover",
            ("M03", "crossing") => "SAIN:Action:Corner peek:Crossing",
            ("M03", "reached cover") => "SAIN:Action:Corner peek:Reached cover",
            ("M03", "reached firing opening") => "SAIN:Action:Corner peek:Reached firing opening",
            ("M04", "tilt observed") => "SAIN:Action:Combat lean:Moved head",
            ("M05", "pie") => "SAIN:Action:Corner pursuit:Clearing the angle",
            ("M05", "lean-in") => "SAIN:Action:Corner pursuit:Leaning in",
            ("M05", "jump") => "SAIN:Action:Corner pursuit:Jump approach",
            ("M05", "prefire") => "SAIN:Action:Corner pursuit:Prefire approach",
            ("M06", "burst accepted") => "SAIN:Action:Prefire:Starting burst",
            ("M06", "shot") => "SAIN:Action:Prefire:Shot fired",
            ("M07", "corner") => "SAIN:Action:Watching approach:Corner",
            ("M07", "pitch") => "SAIN:Action:Watching approach:Last known direction",
            ("M08", "stand") => "SAIN:Action:Opening an angle:Standing up",
            ("M08", "step") => "SAIN:Action:Opening an angle:Stepping out",
            ("M11", "weave") => "SAIN:Action:Retreat:Zigzag",
            ("M12", "jump accepted") => "SAIN:Action:Tactical jump:Jump started",
            ("M12", "air shot") => "SAIN:Action:Tactical jump:Shot in midair",
            ("M13", "moving to new cover") => "SAIN:Action:Relocation:Moving to cover",
            ("M13", "holding new cover") => "SAIN:Action:Relocation:Holding new cover",
            ("M14", "magazine check") => "SAIN:Action:Cover feint:Checking magazine",
            ("M14", "out") => "SAIN:Action:Cover feint:Stepping out",
            ("M14", "back") => "SAIN:Action:Cover feint:Returning to cover",
            ("C06", "teleport requested") => "SAIN:Action:Movement recovery:Repositioned",
            ("C06", "stop requested") => "SAIN:Action:Movement recovery:Stopped",
            ("C06", "repath requested") => "SAIN:Action:Movement recovery:Requesting new path",
            ("C06", "early-vault requested" or "vault-or-jump requested") => "SAIN:Action:Movement recovery:Requested traversal",
            ("C16", "spotted cover released") => "SAIN:Action:Exposed cover:Released cover",
            ("C16", "escape route started") => "SAIN:Action:Exposed cover:Escaping",
            ("S05", "witnessed identified attacker") => "SAIN:Action:Squadmate down:Attacker identified",
            ("S05", "witnessed loss, known sector only") => "SAIN:Action:Squadmate down:Watching the sector",
            ("H02", "interrupted unsafe surgery") => "SAIN:Action:Surgery:Procedure interrupted",
            ("X-OPEN", "opening shot fired") => "SAIN:Action:Opening shot:Shot fired",
            ("W07", "suppression burst paused") => "SAIN:Action:Suppression:Paused between bursts",
            ("W02", _) when stage.StartsWith("ready ") => "SAIN:Action:Sidearm:Pistol ready",
            ("W03", _) when stage.StartsWith("ready ") => "SAIN:Action:Weapon switch:Primary ready",
            ("W05", _) when stage.StartsWith("ready ") => "SAIN:Action:Weapon switch:New weapon ready",
            ("W04", _) when stage.StartsWith("dropped ") => "SAIN:Action:Quick reload:Magazine dropped",
            ("W11", _) when stage.StartsWith("started ") => "SAIN:Action:Magazine recovery:Returning for magazine",
            ("W11", _) when stage.StartsWith("arrived ") => "SAIN:Action:Magazine recovery:Reached magazine",
            ("W11", _) when stage.StartsWith("pickup-started ") => "SAIN:Action:Magazine recovery:Picking up magazine",
            ("W11", _) when stage.StartsWith("completed ") => "SAIN:Action:Magazine recovery:Magazine recovered",
            _ => null,
        };
        if (next != null)
        {
            _label = next;
            _until = now + 1.5f;
        }
    }
}
