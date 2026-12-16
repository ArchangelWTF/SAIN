using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class Program
{
    private static void Main(string[] args)
    {
        string managed = Path.Combine(args[0], "EscapeFromTarkov_Data/Managed");
        string plugins = Path.Combine(args[0], "BepInEx/plugins");
        var directories = new[] { managed, Path.Combine(args[0], "BepInEx/core"), plugins }
            .Concat(Directory.GetDirectories(plugins, "*", SearchOption.AllDirectories)).ToArray();
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string file = new AssemblyName(e.Name).Name + ".dll";
            string path = directories.Select(dir => Path.Combine(dir, file)).FirstOrDefault(File.Exists);
            return path == null ? null : Assembly.LoadFrom(path);
        };
        var game = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        var sain = Assembly.LoadFrom(args[1]);
        AssertPatch(game.GetType("BotAimingData", true), "Move", sain, "BotMovementAimTimingPatch");
        AssertPatch(game.GetType("UnderbarrelLauncherBotAiming", true), "Move", sain, "LauncherMovementAimTimingPatch");
        AssertPatch(game.GetType("BotMover", true), "method_18", sain, "BotPoseTimingPatch");
    }

    private static void AssertPatch(Type gameType, string method, Assembly sain, string patchName)
    {
        var patch = sain.GetType("SAIN.Patches.Shoot.Aim." + patchName, true);
        var target = (MethodBase)AccessTools.Method(patch, "GetTargetMethod")
            .Invoke(FormatterServices.GetUninitializedObject(patch), null);
        if (target.DeclaringType != gameType || target.Name != method)
            throw new InvalidOperationException("Unexpected target for " + patchName);

        var original = PatchProcessor.GetOriginalInstructions(target);
        // Snapshot before running a transpiler, since Harmony instructions are mutable.
        var before = original.Select(i => (i.opcode, i.operand)).ToArray();
        var rewritten = ((IEnumerable<CodeInstruction>)AccessTools.Method(patch, "Transpile")
            .Invoke(null, new object[] { original })).ToList();
        bool pose = method == "method_18";
        var delta = before.SingleOrDefault(i => i.operand is MethodInfo m && m.Name == "get_deltaTime");
        int nativeAnchor = Array.FindIndex(before, i => pose
            ? i.operand is FieldInfo f && f.Name == "_poseSpeedChangeFactor"
            : i.operand is MethodInfo m && m.Name == "Lerp");
        if (nativeAnchor < 0 || !pose && delta.operand == null)
            throw new InvalidOperationException("Native timing anchor missing in " + target);

        for (int i = 0; i < before.Length; i++)
        {
            var (opcode, operand) = before[i];
            int resultIndex = pose && i > nativeAnchor ? i + 1 : i;
            var actual = rewritten[resultIndex];
            if (!pose && Equals(operand, delta.operand))
            {
                if (actual.opcode != OpCodes.Ldc_R4 || !Equals(actual.operand, 1f / 60f))
                    throw new InvalidOperationException("Movement sample is not speed / 60");
            }
            else if (!pose && i == nativeAnchor)
            {
                if (actual.opcode != OpCodes.Call || actual.operand is not MethodInfo m ||
                    m.Name != "SmoothMovement" || m.DeclaringType.Assembly != sain)
                    throw new InvalidOperationException("Movement history does not use SAIN's clock");
            }
            else if (actual.opcode != opcode || !Equals(actual.operand, operand))
                throw new InvalidOperationException("Unexpected instruction change in " + target);
        }
        if (rewritten.Count != before.Length + (pose ? 1 : 0) || pose &&
            !rewritten[nativeAnchor + 1].Calls(AccessTools.Method(patch, "ScalePoseStep")))
            throw new InvalidOperationException("Unexpected final IL shape in " + target);
        if (!pose)
        {
            // Another mod may read deltaTime or interpolate an unrelated value in the same method.
            var extra = new[] { new CodeInstruction(delta.opcode, delta.operand), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldc_R4, 0f), new CodeInstruction(OpCodes.Ldc_R4, 1f),
                new CodeInstruction(OpCodes.Ldc_R4, .5f), new CodeInstruction(before[nativeAnchor].opcode, before[nativeAnchor].operand),
                new CodeInstruction(OpCodes.Pop) };
            var input = extra.Concat(PatchProcessor.GetOriginalInstructions(target));
            var extended = ((IEnumerable<CodeInstruction>)AccessTools.Method(patch, "Transpile")
                .Invoke(null, new object[] { input })).ToArray();
            if (!Equals(extended[0].operand, delta.operand) || !Equals(extended[5].operand, before[nativeAnchor].operand) ||
                !extended.Skip(extra.Length).Any(i => i.operand is MethodInfo m && m.Name == "SmoothMovement"))
                throw new InvalidOperationException("The movement patch did not isolate the original calculation");
        }
        Console.WriteLine("Verified compiled patch on " + target.DeclaringType + "." + target.Name);
    }
}
