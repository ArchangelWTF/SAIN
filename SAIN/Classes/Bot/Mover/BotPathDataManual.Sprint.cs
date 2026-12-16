using SAIN.Models.Enums;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class BotPathDataManual
{
    private bool _requestedSprint;

    public string SprintReason { get; private set; }
    public ESprintUrgency SprintUrgency { get; private set; }

    public bool Running
    {
        get { return Moving && WantToSprint; }
    }

    // Keep the latest action's intent. All consumers, including aim and corner
    // completion, see a walk while a blocked doorway temporarily suppresses sprint.
    public bool WantToSprint
    {
        get { return _requestedSprint && Bot.DoorOpener?.TransitStopsSprint(this) != true; }
        private set { _requestedSprint = value; }
    }

    public void UpdateSprint(ESprintUrgency urgency)
    {
        SprintUrgency = urgency;
    }

    public void RequestStartSprint(ESprintUrgency urgency, string reason)
    {
        WantToSprint = true;
        SprintUrgency = urgency;
        SprintReason = reason;
    }

    public void RequestEndSprint(ESprintUrgency urgency, string reason)
    {
        WantToSprint = false;
        SprintReason = reason;
    }
}
