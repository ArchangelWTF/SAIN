namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    public enum EPlan
    {
        None,
        Peek,
        Trap,
        Ambush,
        Overwatch,
        RearGuard,
        Clear,
    }

    public enum EStep
    {
        None,
        MoveToStack,
        MoveToOverwatch,
        OpenDoorFromSide,
        PeekOut,
        PeekBack,
        FakeNadeDraw,
        FakeNadeHolster,
        FakeHealStart,
        FakeHealCancel,
        Hold,
        StepPeekOut,
        StepPeekBack,
        RunByAcross,
        RunByTurn,
        RunByBack,
        RunBySettle,
        ClearFakeDraw,
        ClearFakeHolster,
        ClearThrow,
        ClearWait,
        ClearDash,
    }
}
