namespace SAIN.SAINComponent.Classes.Tactics.Contact;

// One clock per bot, shared by outdoor relocation and both cover feints.
public sealed class RepositionCooldown
{
    public double Until { get; private set; }

    internal double AfterSession(double now)
    {
        return Until = now + 5;
    }
}
