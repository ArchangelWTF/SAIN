using System;
using SAIN.Components.Review;

namespace SAIN.Interop;

// Optional game-thread reader API. Each event carries its own raid identity and original Unity clock.
public static class TacticalDecisions
{
    public const int SchemaVersion = 1;
    public const int GestureEventVersion = 1;
    private static ReviewSession active;
    public static event Action<string> Published;
    public static event Action<string> SummaryPublished;
    internal static bool HasEventReader => Published != null;
    internal static bool HasSummaryReader => SummaryPublished != null;
    internal static bool HasReader => HasEventReader || HasSummaryReader;
    internal static void Attach(ReviewSession session) => active = session;
    internal static void Detach(ReviewSession session) { if (ReferenceEquals(active, session)) active = null; }
    public static string GetRaidSession() => active?.Raid;
    public static void FlushPending() => active?.Flush();
    public static string GetCurrentDecision(string profile) => SAINExternal.GetActiveTacticalAction(profile);
    public static string GetCrossfireDecision(string profile) => SAINExternal.GetActiveSquadRole(profile, out _, out _, out _);
    public static string GetPostCombatDecision(string profile)
    {
        var label = GetCurrentDecision(profile);
        return label?.StartsWith("SAIN:Action:After combat:", StringComparison.Ordinal) == true ? label : null;
    }
    public static string GetWithdrawalReason(string profile) => SAINExternal.GetWithdrawalReason(profile);
    public static bool IsWithdrawalZigzag(string profile) => SAINExternal.IsWithdrawalZigzag(profile);

    internal static void Send(string value, bool summary)
    {
        var listeners = summary ? SummaryPublished : Published;
        if (listeners == null) return;
        foreach (Action<string> reader in listeners.GetInvocationList())
            try { reader(value); }
            catch (Exception ex) { Logger.LogWarning("SAIN replay reader: " + ex.Message); }
    }
}
