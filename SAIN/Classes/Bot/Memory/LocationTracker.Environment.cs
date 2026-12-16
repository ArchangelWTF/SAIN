using System;
using System.Diagnostics;
using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Memory;

public partial class LocationTracker
{
    private static readonly EnvironmentProbeBudget environmentBudget = new();
    private static readonly RaycastHit[] environmentHits = new RaycastHit[16];
    private static readonly Stopwatch environmentClock = new();
    private readonly EnvironmentContext environment = new();
    private bool environmentSampled;
    private bool environmentFault;
    private bool observerWarned;

    public static event Action<BotComponent, EnvironmentTrace> TacticalEnvironmentObserved;

    public EnvironmentTrace CurrentTacticalEnvironment(string consumer)
    {
        ObserveTacticalEnvironment();
        var p = Bot.Position;
        return environment.Read(Time.time, p.x, p.y, p.z, GlobalSettings.General.TacticalEnvironment, consumer);
    }

    internal void ObserveTacticalEnvironment(bool ceiling = false)
    {
        var c = GlobalSettings.General.TacticalEnvironment;
        if (environmentFault || !c.Enabled || Bot.GoalEnemy == null || !TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            if (environmentSampled)
            {
                environment.Clear();
            }
            environmentSampled = false;
            return;
        }

        try
        {
            var p = Bot.Position;
            var now = Time.time;
            bool changed = environment.NeedsSample(now, p.x, p.y, p.z, c);
            if (changed)
            {
                var data = Player.AIData;
                bool? zone = data == null ? null : data.EnvironmentId != 0;
                bool? eft =
                    Player.Environment == EnvironmentType.Indoor ? true
                    : Player.Environment == EnvironmentType.Outdoor ? false
                    : null;
                environment.Observe(now, p.x, p.y, p.z, zone, eft);
                environmentSampled = true;
            }
            if (ceiling && environment.NeedsCeiling(now, p.x, p.y, p.z, c))
            {
                environment.ObserveCeiling(now, p.x, p.y, p.z, c, ProbeCeiling(c));
                changed = true;
            }
            var observers = TacticalEnvironmentObserved;
            var journal = Bot.DiagnosticJournal;
            if (changed && (journal != null || observers != null))
            {
                var trace = environment.Read(now, p.x, p.y, p.z, c, ceiling ? "grenade-preparation" : "combat-context");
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
                        if (!observerWarned)
                        {
                            Logger.LogWarning($"Tactical environment observer failed for {Bot.ProfileId}: {ex.Message}");
                        }
                        observerWarned = true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            environment.Clear();
            environmentFault = true;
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
        else if (!environmentBudget.TryBegin(Time.frameCount))
        {
            result = new("deferred", "probe-budget-deferred");
        }
        else
        {
            environmentClock.Restart();
            try
            {
                int n = Physics.RaycastNonAlloc(
                    eye,
                    Vector3.up,
                    environmentHits,
                    (float)c.CeilingDistance,
                    LayersMaskController.HighPolyWithTerrainMask,
                    QueryTriggerInteraction.Ignore
                );
                int nearest = -1;
                float distance = float.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    if (environmentHits[i].distance < distance)
                    {
                        nearest = i;
                        distance = environmentHits[i].distance;
                    }
                }
                var h = nearest < 0 ? default : environmentHits[nearest];
                var col = h.collider;
                bool structural = col != null && col.attachedRigidbody == null && (col is MeshCollider || col is BoxCollider);
                result = CeilingClassifier.Classify(
                    n >= environmentHits.Length,
                    nearest >= 0,
                    structural,
                    h.distance,
                    h.normal.y,
                    c.CeilingDistance
                );
            }
            finally
            {
                Array.Clear(environmentHits, 0, environmentHits.Length);
                environmentClock.Stop();
                environmentBudget.Charge(environmentClock.Elapsed.TotalMilliseconds);
            }
        }
        return result;
    }
}
