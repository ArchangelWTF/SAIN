namespace SAIN.Components;

public partial class BotComponent
{
    internal TacticalRaidJournal DiagnosticJournal
    {
        get { return GameWorldComponent.Instance?.TacticalJournal is { WritesDebug: true } journal ? journal : null; }
    }

    private bool _observingJournal;

    private void SyncJournalObservers(bool active)
    {
        if (!active || DiagnosticJournal == null || IsDead)
        {
            StopJournalObservers();
            return;
        }
        if (_observingJournal)
        {
            return;
        }
        DiagnosticJournal.Detail(
            this,
            "actor",
            "identity",
            new
            {
                name = Player?.Profile?.Nickname,
                role = BotOwner?.Profile?.Info?.Settings?.Role.ToString(),
                owner = TacticalOwner,
                generation = TacticalGeneration,
            }
        );
        if (DoorTactic != null)
        {
            DoorTactic.ActionObserved += RecordDoorTactic;
        }
        if (DoorOpener != null)
        {
            DoorOpener.OnDoorMaintenance += RecordDoorMaintenance;
            DoorOpener.OnDoorTransit += RecordDoorTransit;
        }
        if (Search?.Decider != null)
        {
            Search.Decider.TacticalSearchObserved += RecordSearch;
        }
        _observingJournal = true;
    }

    private void StopJournalObservers()
    {
        if (!_observingJournal)
        {
            return;
        }
        if (DoorTactic != null)
        {
            DoorTactic.ActionObserved -= RecordDoorTactic;
        }
        if (DoorOpener != null)
        {
            DoorOpener.OnDoorMaintenance -= RecordDoorMaintenance;
            DoorOpener.OnDoorTransit -= RecordDoorTransit;
        }
        if (Search?.Decider != null)
        {
            Search.Decider.TacticalSearchObserved -= RecordSearch;
        }
        _observingJournal = false;
    }

    private void RecordDoorTactic(string actor, string receipt, string plan, string step)
    {
        DiagnosticJournal?.Detail(
            this,
            "door-tactic",
            receipt,
            new
            {
                door = DoorTactic.ActionDoorId,
                plan,
                step,
                session = DoorTactic.JournalContext,
            },
            GoalEnemy?.EnemyProfileId
        );
    }

    private void RecordDoorMaintenance(string feature, string door, string phase)
    {
        DiagnosticJournal?.Detail(this, feature, phase, new { door });
    }

    private void RecordDoorTransit(string door, string reason, float time)
    {
        DiagnosticJournal?.Detail(this, "C01", reason, new { door, time });
    }

    private void RecordSearch(string target, string phase, float speed, float pose)
    {
        DiagnosticJournal?.Detail(
            this,
            phase is "quiet-search" or "quiet-engage" ? "P02"
                : phase == "silent-search" ? "P08"
                : "P09",
            phase,
            new { speed, pose },
            target
        );
    }
}
