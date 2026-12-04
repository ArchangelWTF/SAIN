using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.Decision;

internal static class ThreatCases
{
    internal static List<ThreatContact> Inputs(int number)
    {
        float[] distances = [3, 6, MathF.BitIncrement(6), 13, 15, MathF.BitIncrement(15), 25, 38, 55];
        ThreatContact Contact(int bits, string id, int offset)
        {
            return new ThreatContact
            {
                Id = id, Distance = distances[(bits + offset) % distances.Length],
                Visible = (bits & 1) != 0, Facing = (bits & 2) != 0, Pmc = (bits & 4) != 0,
                Hurt = (bits & 8) != 0, Footsteps = (bits & 16) != 0,
                HitAt = (bits & 32) == 0 ? 0 : 7 + offset % 3, ShotAt = (bits & 64) == 0 ? 0 : 8 + offset % 3,
                HeardAge = (bits & 128) == 0 ? 1.5f : 2, HeardDistance = distances[(bits / 3 + offset) % distances.Length]
            };
        }
        return [Contact(number,"a",0), Contact(number * 13 + 19,"b",1), Contact(number * 19 + 41,"c",2)];
    }

    internal static void Run()
    {
        var settings = new TacticalThreatSettings();
        string expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "comet-targets.txt")).Trim();
        if (expected.Length != 1024) throw new Exception("Incomplete COMET target reference");
        for (int i = 0; i < expected.Length; i++)
        {
            var contacts = Inputs(i);
            int chosen = new ThreatPriority().Choose(contacts, i % 4 - 1, 10, settings);
            if ((chosen < 0 ? '-' : contacts[chosen].Id[0]) != expected[i])
                throw new Exception($"COMET target mismatch at scenario {i}");
        }
        var controller = new ThreatPriority();
        var current = new ThreatContact { Id="a", Visible=true, Distance=45 };
        var attacker = new ThreatContact { Id="b", Visible=true, Distance=10, HitAt=10 };
        List<ThreatContact> pair = [current,attacker];
        if (controller.Choose(pair,0,10,settings) != 1) throw new Exception("Recent attacker did not become the goal");
        attacker.HitAt = 0;
        if (controller.Choose([attacker],0,11,settings) != -1) throw new Exception("Native selection owns a lone target");
        pair[1] = attacker;
        if (controller.Choose(pair,1,11.9f,settings) != 1) throw new Exception("Brief loss of another contact erased commitment");
        if (controller.Choose(pair,1,12,settings) != -1) throw new Exception("Commitment deadline was extended");
        settings.Enabled = false;
        if (controller.Choose(pair,0,15,settings) != -1) throw new Exception("Disabled selection must yield");
        Console.WriteLine("1024 COMET target selections and 5 commitment checks passed.");
    }
}
