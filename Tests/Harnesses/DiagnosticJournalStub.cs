// Links into harnesses that run native bot methods against a small game fixture.
internal sealed class DiagnosticJournalStub
{
    internal readonly List<(string Feature, string Stage, object Data)> Entries = new();
    internal bool Sample(string actor, string feature, float interval = 5f) => true;
    internal void Detail(object bot, string feature, string stage, object data, string target = null) =>
        Entries.Add((feature, stage, data));
}
