using System;

namespace SAIN.Preset.Shared.Tactics;

public enum DifficultyScale
{
    Chance,
    Delay,
}

[AttributeUsage(AttributeTargets.Field)]
internal sealed class DifficultyValueAttribute(string legacyPath, DifficultyScale scale) : Attribute
{
    internal string LegacyPath { get; } = legacyPath;
    internal DifficultyScale Scale { get; } = scale;
}
