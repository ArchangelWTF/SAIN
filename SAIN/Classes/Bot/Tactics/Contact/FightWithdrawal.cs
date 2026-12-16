using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

[Flags]
internal enum WithdrawalCause
{
    None = 0,
    AllyLost = 1,
    LastAlly = 2,
    SquadWiped = 4,
    Outnumbered = 8,
    LowAmmo = 16,
    Untreated = 32,
}

// Personal memory spans target changes and ordinary SAIN handoffs within the same fight.
internal sealed class FightWithdrawal
{
    internal string Reason { get; private set; } = "";

    internal bool Announced;
    internal float NextSample;
    internal float NextSupplies;
    internal float Since;
    private float _lastEvidence = float.NegativeInfinity;
    private float _until;
    private int _group;
    private WithdrawalCause _rolled;
    private WithdrawalCause _loss;
    private HashSet<string>? _fallen;
    private bool _settled;
    private float _lastLossAt = float.NegativeInfinity;

    internal string Attacker { get; private set; } = "";

    internal void Finish()
    {
        Reason = "";
    }

    internal bool Active(float now)
    {
        return Reason.Length > 0 && now < _until;
    }

    internal void Contact(float now, int squad)
    {
        if (_group != squad || now - _lastEvidence > 60 || now < _lastEvidence)
        {
            _group = squad;
            _rolled = _loss = WithdrawalCause.None;
            _fallen?.Clear();
            Attacker = Reason = "";
            _lastLossAt = float.NegativeInfinity;
            NextSample = NextSupplies = Since = now;
            Announced = false;
        }

        _lastEvidence = now;
    }

    internal void Death(float now, int squad, string mate, int livingAllies, string attacker)
    {
        Contact(now, squad);
        if (mate.Length == 0 || !(_fallen ??= new()).Add(mate))
        {
            return;
        }

        bool multiple = now - _lastLossAt <= 60;
        _lastLossAt = now;
        Attacker = attacker;
        _loss =
            livingAllies > 0 ? WithdrawalCause.AllyLost
            : multiple ? WithdrawalCause.SquadWiped
            : WithdrawalCause.LastAlly;
        NextSample = now;
    }

    internal WithdrawalCause NewCause(float now, bool outnumbered, bool lowAmmo, bool untreated, bool countLoss = true)
    {
        var signals = countLoss && now - _lastLossAt <= 30 ? _loss : WithdrawalCause.None;
        if (outnumbered)
        {
            signals |= WithdrawalCause.Outnumbered;
        }

        if (lowAmmo)
        {
            signals |= WithdrawalCause.LowAmmo;
        }

        if (untreated)
        {
            signals |= WithdrawalCause.Untreated;
        }

        var fresh = signals & ~_rolled;
        _rolled |= signals;
        if (fresh == WithdrawalCause.None || Active(now))
        {
            return WithdrawalCause.None;
        }

        foreach (var cause in _priority)
        {
            if ((fresh & cause) != 0)
            {
                return cause;
            }
        }

        return WithdrawalCause.None;
    }

    private static readonly WithdrawalCause[] _priority =
    {
        WithdrawalCause.SquadWiped,
        WithdrawalCause.LastAlly,
        WithdrawalCause.AllyLost,
        WithdrawalCause.Outnumbered,
        WithdrawalCause.Untreated,
        WithdrawalCause.LowAmmo,
    };

    internal static string Label(WithdrawalCause cause)
    {
        return cause switch
        {
            WithdrawalCause.SquadWiped or WithdrawalCause.LastAlly => "last-squadmate-down",
            WithdrawalCause.AllyLost => "squadmate-down",
            WithdrawalCause.Outnumbered => "outnumbered",
            WithdrawalCause.Untreated => "no-suitable-meds",
            WithdrawalCause.LowAmmo => "low-usable-ammo",
            _ => "",
        };
    }

    internal static double Chance(
        ConflictAvoidanceConfig c,
        string personality,
        WithdrawalCause cause,
        bool valuable,
        bool leaving,
        bool vulnerableKiller
    )
    {
        double baseChance = personality switch
        {
            "Rat" => c.RatWithdrawal,
            "Coward" => c.CowardWithdrawal,
            "Chad" or "GigaChad" or "Wreckless" => c.AggressiveWithdrawal,
            "Timmy" or "SnappingTurtle" => (c.NormalWithdrawal + c.RatWithdrawal) / 2,
            _ => c.NormalWithdrawal,
        };
        double severity = cause switch
        {
            WithdrawalCause.SquadWiped => 1,
            WithdrawalCause.LastAlly => .60,
            WithdrawalCause.AllyLost => .35,
            WithdrawalCause.Outnumbered => .70,
            WithdrawalCause.Untreated or WithdrawalCause.LowAmmo => .65,
            _ => 0,
        };
        if (severity == 0 || baseChance == 0)
        {
            return 0;
        }

        var percent = baseChance * severity + (valuable ? c.WithdrawalCargoBonus : 0) + (leaving ? c.WithdrawalExtractBonus : 0);
        if (vulnerableKiller && cause is WithdrawalCause.AllyLost or WithdrawalCause.LastAlly or WithdrawalCause.SquadWiped)
        {
            percent *= .5;
        }

        return Math.Min(.90, percent * .01 * c.ChanceScale);
    }

    internal void ReachedCover(float now, float seconds)
    {
        if (_settled || !Active(now))
        {
            return;
        }

        _settled = true;
        _until = now + seconds;
    }

    internal void Begin(float now, string reason, float seconds)
    {
        Reason = reason;
        _until = now + seconds;
        _settled = false;
        Announced = false;
    }
}
