internal sealed class AIGreanageThrowData
{
    public bool ThrowComplete;
}

internal sealed class BotGrenadeController
{
    public bool HaveGrenade = true;
    public bool ThrowindNow;
    public bool Accept = true;
    public bool Replace;
    public int ReadyReads;
    public AIGreanageThrowData AIGreanageThrowData;
    public bool ReadyToThrow
    {
        get { ReadyReads++; return AIGreanageThrowData != null && HaveGrenade && !AIGreanageThrowData.ThrowComplete; }
    }

    public bool SetThrowData(AIGreanageThrowData requested)
    {
        AIGreanageThrowData = Replace ? new AIGreanageThrowData() : requested;
        return Accept;
    }
}
