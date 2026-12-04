using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using CommonAssets.Scripts.Audio;
using EFT;
using HarmonyLib;
using SAIN.Components;
using SPT.Reflection.Patching;

namespace SAIN.Patches.Hearing;

public sealed class AiFootstepPlaybackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.PlayStepSound));
    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions) => AiMovementPlayback.Observe(instructions);
}

public sealed class AiDefaultMovementPlaybackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.DefaultPlay));
    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions) => AiMovementPlayback.Observe(instructions);
}

public sealed class AiSprintPlaybackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Player), nameof(Player.Sprint)));
    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions) => AiMovementPlayback.Observe(instructions);
}

internal static class AiMovementPlayback
{
    // Observe after actual playback, using EFT's evaluated volume. A seasonal mod may wrap the audio call.
    internal static IEnumerable<CodeInstruction> Observe(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var controller = AccessTools.Field(typeof(Player), "_specificStepAudioController");
        var distance = AccessTools.PropertyGetter(typeof(Player), nameof(Player.Distance));
        var playbackType = controller?.FieldType;
        if (playbackType == null) return Unsupported(code);
        var play = AccessTools.Method(playbackType, "Play");
        int receiver = code.FindIndex(i => i.LoadsField(controller));
        int distanceRead = code.FindIndex(receiver + 1, i => i.Calls(distance));
        int playback = code.FindIndex(distanceRead + 1, i => i.Calls(play) ||
            (i.opcode == OpCodes.Call && i.operand is MethodInfo m && m.IsStatic &&
             m.ReturnType == typeof(void) && m.GetParameters().FirstOrDefault()?.ParameterType == playbackType));
        if (receiver < 1 || distanceRead <= receiver + 1 || playback <= distanceRead + 1)
            return Unsupported(code);

        var loads = new[] {code[receiver - 1], code[receiver + 1], code[distanceRead + 1]};
        if (!loads.All(i => i.IsLdarg() || i.LoadsConstant() ||
            i.opcode.Name is "ldloc" or "ldloc.s" or "ldloc.0" or "ldloc.1" or "ldloc.2" or "ldloc.3"))
            return Unsupported(code);
        code.InsertRange(playback + 1, loads.Select(i => new CodeInstruction(i.opcode, i.operand))
            .Append(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(AiMovementPlayback), nameof(Played)))));
        return code;
    }

    private static List<CodeInstruction> Unsupported(List<CodeInstruction> code)
    {
        Logger.LogWarning("SAIN could not observe a movement playback site. AI hearing at this site is unavailable.");
        return code;
    }

    private static void Played(Player player, EAudioMovementState movement, float volume)
    {
        if (player.IsAI && GameWorldComponent.TryGetPlayerComponent(player, out var source))
            source.SoundController?.CaptureAiMovement(movement, volume);
    }
}
