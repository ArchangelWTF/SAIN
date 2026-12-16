using System;
using EFT;
using SAIN.SAINComponent.Classes;

namespace SAIN.Components;

public partial class BotComponent
{
    public event Action<string, int> TacticalOwnerChanged;

    public string TacticalOwner
    {
        get { return _participation.Owner; }
    }

    public int TacticalGeneration
    {
        get { return _participation.Generation; }
    }

    internal SAIN.Layers.AfterContactRecovery AfterContact { get; } = new();

    private readonly TacticalParticipation _participation = new();
    private float _nextParticipationSample;
    private string _tacticalLayer;
    private Action _detachLayer;
    private bool _disposed;
    private bool _observerWarned;

    private void SampleTacticalParticipation(float now)
    {
        if (_disposed || now < _nextParticipationSample)
        {
            return;
        }
        _nextParticipationSample = now + .25f;
        AfterContact.Sample(this);
        if (!TacticalRoleScope.Supports(this))
        {
            if (_detachLayer != null)
            {
                ChangeTacticalOwner("inactive");
            }
            return;
        }
        if (_detachLayer == null)
        {
            var brain = BotOwner?.Brain?.BaseBrain;
            if (brain == null)
            {
                return;
            }
            brain.OnLayerChangedTo += OnTacticalLayer;
            _detachLayer = () => brain.OnLayerChangedTo -= OnTacticalLayer;
            _tacticalLayer = BotOwner.Brain.ActiveLayerName();
        }
        ChangeTacticalOwner(TacticalParticipation.OwnerFor(TacticalIntegration.Read(this), _tacticalLayer));
    }

    private void OnTacticalLayer(AICoreLayer<BotLogicDecision> layer)
    {
        _tacticalLayer = layer?.Name();
        if (!_disposed && TacticalRoleScope.Supports(this))
        {
            ChangeTacticalOwner(TacticalParticipation.OwnerFor(TacticalIntegration.Read(this), _tacticalLayer));
        }
    }

    internal void LeaveTacticalContact()
    {
        if (_disposed)
        {
            return;
        }
        // A fight can start and leave scope between two owner samples.
        if (_participation.Owner != "combat")
        {
            ReleaseTacticalActions();
        }
        ChangeTacticalOwner("inactive");
    }

    private void ReleaseTacticalActions()
    {
        DoorTactic?.ReleaseOwnership();
        SquadCombat?.End("ownershipChanged");
        Decision?.EnemyDecisions?.ResetTacticalState();
        Grenade?.GrenadeReactionClass?.ClearOwnProjectiles();
        Grenade?.GrenadeThrowDecider?.ResetTacticalThrow();
        DoorOpener?.ResetTacticalTransit();
        Medical?.HitByEnemy?.ResetIncomingFire();
        if (
            ContactMotion != null
            && (TacticalRoleScope.HumanOpponentsOnly || !TacticalRoleScope.AllowsOpponent(this, EnemyController?.GoalEnemy?.EnemyPlayer))
        )
        {
            ContactMotion.ResetAction();
            ContactMotion.EndCover("ownershipChanged");
            ContactMotion = null;
        }
    }

    private void ChangeTacticalOwner(string owner)
    {
        var previous = _participation.Owner;
        if (!_participation.Change(owner, out var release))
        {
            return;
        }
        RecentTactic.Clear();
        float now = UnityEngine.Time.time;
        GameWorldComponent.Instance?.TacticalJournal.Record(
            this,
            "control",
            owner,
            previous,
            _ownerSince.HasValue ? now - _ownerSince.Value : 0f
        );
        DiagnosticJournal?.Detail(
            this,
            owner == "downed" || previous == "downed" ? "C09" : "I02",
            "owner-changed",
            new
            {
                previous,
                owner,
                layer = _tacticalLayer,
                generation = _participation.Generation,
                released = release,
                name = Player?.Profile?.Nickname,
            }
        );
        _ownerSince = now;
        if (owner is "sleep" or "external" or "downed" or "dead" or "removed" or "ending" or "inactive")
        {
            Info?.WeaponInfo?.DiscardedMagazine?.Abandon();
        }
        if (release || owner is "downed" or "dead" or "removed" or "sleep")
        {
            ReleaseTacticalActions();
        }
        var observers = TacticalOwnerChanged;
        if (observers == null)
        {
            return;
        }
        foreach (Action<string, int> notify in observers.GetInvocationList())
        {
            try
            {
                notify(owner, _participation.Generation);
            }
            catch (Exception ex)
            {
                if (!_observerWarned)
                {
                    Logger.LogWarning($"Tactical ownership observer failed for {ProfileId}: {ex.Message}");
                }
                _observerWarned = true;
            }
        }
    }

    private float? _ownerSince;

    private void DetachTacticalParticipation()
    {
        _detachLayer?.Invoke();
        _detachLayer = null;
        ChangeTacticalOwner("removed");
        TacticalOwnerChanged = null;
    }
}
