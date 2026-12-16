using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public readonly struct OpponentClue(string value, string source, float observedAt, float confidence)
{
    public string Value { get; } = value;
    public string Source { get; } = source;
    public float ObservedAt { get; } = observedAt;
    public float Confidence { get; } = confidence;

    internal OpponentClue At(float now, float lifetime)
    {
        float age = now - ObservedAt;
        if (Confidence <= 0 || !float.IsFinite(age) || age < 0 || age >= lifetime)
        {
            return default;
        }

        return new(Value, Source, ObservedAt, Confidence * (1 - age / lifetime));
    }
}

public readonly struct OpponentObservation(OpponentClue weapon, OpponentClue body, OpponentClue head, OpponentClue injury)
{
    public OpponentClue Weapon { get; } = weapon;
    public OpponentClue Body { get; } = body;
    public OpponentClue Head { get; } = head;
    public OpponentClue Injury { get; } = injury;
}

internal sealed class OpponentObservationMemory
{
    internal OpponentClue Weapon;
    internal OpponentClue Body;
    internal OpponentClue Head;
    internal OpponentClue Injury;

    internal static bool CanSee(TacticalOpponentSettings config, bool visible, bool personal, float age, float elapsed, float distance)
    {
        return config.Enabled
            && visible
            && personal
            && age >= 0
            && age <= .5f
            && float.IsFinite(elapsed)
            && elapsed >= config.Observation
            && distance >= 0
            && distance <= config.WeaponRange;
    }

    internal void RecordWeapon(string weapon, float now)
    {
        Weapon = weapon
            is "pistol"
                or "shotgun"
                or "smg"
                or "assaultRifle"
                or "assaultCarbine"
                or "machinegun"
                or "marksmanRifle"
                or "sniperRifle"
            ? new(weapon, "seen-hands", now, .8f)
            : default;
    }

    internal OpponentObservation Read(float now, TacticalOpponentSettings config)
    {
        return config.Enabled
            ? new(
                Weapon.At(now, config.WeaponMemory),
                Body.At(now, config.ProtectionMemory),
                Head.At(now, config.ProtectionMemory),
                Injury.At(now, config.InjuryMemory)
            )
            : default;
    }
}
