using System;
using System.Diagnostics;
using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Memory;

public partial class LocationTracker
{
    private static readonly EnvironmentProbeBudget _environmentBudget = new();
    private static readonly RaycastHit[] _environmentHits = new RaycastHit[16];
    private static readonly Stopwatch _environmentClock = new();
    private readonly EnvironmentContext _environment = new();
    private bool _environmentSampled;
    private bool _environmentFault;
    private bool _observerWarned;

    public static event Action<BotComponent, EnvironmentTrace> TacticalEnvironmentObserved;

    public EnvironmentTrace CurrentTacticalEnvironment(string consumer)
    {
        ObserveTacticalEnvironment();
        var p = Bot.Position;
        return _environment.Read(Time.time, p.x, p.y, p.z, GlobalSettings.General.TacticalEnvironment, consumer);
    }

    internal void ObserveTacticalEnvironment(bool ceiling = false)
    {
        var c = GlobalSettings.General.TacticalEnvironment;
        if (
            _environmentFault
            || !c.Enabled
            || Bot.GoalEnemy == null
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
        )
        {
            if (_environmentSampled)
            {
                _environment.Clear();
            }
            _environmentSampled = false;
            return;
        }

        try
        {
            var p = Bot.Position;
            var now = Time.time;
            bool changed = _environment.NeedsSample(now, p.x, p.y, p.z, c);
            if (changed)
            {
                var data = Player.AIData;
                bool? zone = data == null ? null : data.EnvironmentId != 0;
                bool? eft =
                    Player.Environment == EnvironmentType.Indoor ? true
                    : Player.Environment == EnvironmentType.Outdoor ? false
                    : null;
                _environment.Observe(now, p.x, p.y, p.z, zone, eft);
                _environmentSampled = true;
            }
            if (ceiling && _environment.NeedsCeiling(now, p.x, p.y, p.z, c))
            {
                _environment.ObserveCeiling(now, p.x, p.y, p.z, c, ProbeCeiling(c));
                changed = true;
            }
            var observers = TacticalEnvironmentObserved;
            var journal = Bot.DiagnosticJournal;
            if (changed && (journal != null || observers != null))
            {
                var trace = _environment.Read(now, p.x, p.y, p.z, c, ceiling ? "grenade-preparation" : "combat-context");
                journal?.Detail(Bot, "P10", "evaluated", trace);
                if (observers == null)
                {
                    return;
                }
                foreach (Action<BotComponent, EnvironmentTrace> observer in observers.GetInvocationList())
                {
                    try
                    {
                        observer(Bot, trace);
                    }
                    catch (Exception ex)
                    {
                        if (!_observerWarned)
                        {
                            Logger.LogWarning($"Tactical environment observer failed for {Bot.ProfileId}: {ex.Message}");
                        }
                        _observerWarned = true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _environment.Clear();
            _environmentFault = true;
            Logger.LogWarning($"Tactical environment unavailable for {Bot.ProfileId}: {ex.Message}");
        }
    }

    private CeilingResult ProbeCeiling(SAIN.Preset.Shared.GlobalSettings.Categories.General.TacticalEnvironmentSettings c)
    {
        var eye = Bot.Transform.EyePosition;
        CeilingResult result;
        if (!double.IsFinite(eye.x) || !double.IsFinite(eye.y) || !double.IsFinite(eye.z))
        {
            result = new("uncertain", "invalid-probe-origin");
        }
        else if (!_environmentBudget.TryBegin(Time.frameCount))
        {
            result = new("deferred", "probe-budget-deferred");
        }
        else
        {
            _environmentClock.Restart();
            try
            {
                int n = Physics.RaycastNonAlloc(
                    eye,
                    Vector3.up,
                    _environmentHits,
                    (float)c.CeilingDistance,
                    LayersMaskController.HighPolyWithTerrainMask,
                    QueryTriggerInteraction.Ignore
                );
                int nearest = -1;
                float distance = float.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    if (_environmentHits[i].distance < distance)
                    {
                        nearest = i;
                        distance = _environmentHits[i].distance;
                    }
                }
                var h = nearest < 0 ? default : _environmentHits[nearest];
                var col = h.collider;
                bool structural = col != null && col.attachedRigidbody == null && (col is MeshCollider || col is BoxCollider);
                result = CeilingClassifier.Classify(
                    n >= _environmentHits.Length,
                    nearest >= 0,
                    structural,
                    h.distance,
                    h.normal.y,
                    c.CeilingDistance
                );
            }
            finally
            {
                Array.Clear(_environmentHits, 0, _environmentHits.Length);
                _environmentClock.Stop();
                _environmentBudget.Charge(_environmentClock.Elapsed.TotalMilliseconds);
            }
        }
        return result;
    }
}
