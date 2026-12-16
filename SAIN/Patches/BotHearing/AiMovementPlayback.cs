using System.Collections.Generic;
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
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.PlayStepSound));
    }

    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        return AiMovementPlayback.Observe(instructions);
    }
}

public sealed class AiDefaultMovementPlaybackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.DefaultPlay));
    }

    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        return AiMovementPlayback.Observe(instructions);
    }
}

public sealed class AiSprintPlaybackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Player), nameof(Player.Sprint)));
    }

    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        return AiMovementPlayback.Observe(instructions);
    }
}

internal static class AiMovementPlayback
{
    // Observe after actual playback, using EFT's evaluated volume. A seasonal mod may wrap the audio call.
    internal static IEnumerable<CodeInstruction> Observe(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var controller = AccessTools.Field(typeof(Player), "_specificStepAudioController");
        var distance = AccessTools.PropertyGetter(typeof(Player), nameof(Player.Distance));
        var playbackType = controller?.FieldType;
        if (playbackType == null)
        {
            return Unsupported(code);
        }

        var play = AccessTools.Method(playbackType, "Play");
        int receiver = code.FindIndex(i => i.LoadsField(controller));
        int distanceRead = code.FindIndex(receiver + 1, i => i.Calls(distance));
        int playback = code.FindIndex(
            distanceRead + 1,
            i =>
                i.Calls(play)
                || (
                    i.opcode == OpCodes.Call
                    && i.operand is MethodInfo m
                    && m.IsStatic
                    && m.ReturnType == typeof(void)
                    && m.GetParameters() is { Length: > 0 } p
                    && p[0].ParameterType == playbackType
                )
        );
        if (receiver < 1 || distanceRead <= receiver + 1 || playback <= distanceRead + 1)
        {
            return Unsupported(code);
        }

        var loads = new[] { code[receiver - 1], code[receiver + 1], code[distanceRead + 1] };
        var added = new List<CodeInstruction>(loads.Length + 1);
        foreach (var load in loads)
        {
            if (
                !load.IsLdarg()
                && !load.LoadsConstant()
                && load.opcode.Name is not ("ldloc" or "ldloc.s" or "ldloc.0" or "ldloc.1" or "ldloc.2" or "ldloc.3")
            )
            {
                return Unsupported(code);
            }

            added.Add(new CodeInstruction(load.opcode, load.operand));
        }

        added.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(AiMovementPlayback), nameof(Played))));
        code.InsertRange(playback + 1, added);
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
        {
            source.SoundController?.CaptureAiMovement(movement, volume);
        }
    }
}
