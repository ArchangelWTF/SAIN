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
    private float lastEvidence = float.NegativeInfinity;
    private float until;
    private int group;
    private WithdrawalCause rolled;
    private WithdrawalCause loss;
    private HashSet<string>? fallen;
    private bool settled;
    private float lastLossAt = float.NegativeInfinity;
    internal string Attacker { get; private set; } = "";

    internal void Finish()
    {
        Reason = "";
    }

    internal bool Active(float now)
    {
        return Reason.Length > 0 && now < until;
    }

    internal void Contact(float now, int squad)
    {
        if (group != squad || now - lastEvidence > 60 || now < lastEvidence)
        {
            group = squad;
            rolled = loss = WithdrawalCause.None;
            fallen?.Clear();
            Attacker = Reason = "";
            lastLossAt = float.NegativeInfinity;
            NextSample = NextSupplies = Since = now;
            Announced = false;
        }
        lastEvidence = now;
    }

    internal void Death(float now, int squad, string mate, int livingAllies, string attacker)
    {
        Contact(now, squad);
        if (mate.Length == 0 || !(fallen ??= new()).Add(mate))
        {
            return;
        }
        bool multiple = now - lastLossAt <= 60;
        lastLossAt = now;
        Attacker = attacker;
        loss =
            livingAllies > 0 ? WithdrawalCause.AllyLost
            : multiple ? WithdrawalCause.SquadWiped
            : WithdrawalCause.LastAlly;
        NextSample = now;
    }

    internal WithdrawalCause NewCause(float now, bool outnumbered, bool lowAmmo, bool untreated, bool countLoss = true)
    {
        var signals = countLoss && now - lastLossAt <= 30 ? loss : WithdrawalCause.None;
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
        var fresh = signals & ~rolled;
        rolled |= signals;
        if (fresh == WithdrawalCause.None || Active(now))
        {
            return WithdrawalCause.None;
        }
        foreach (var cause in Priority)
        {
            if ((fresh & cause) != 0)
            {
                return cause;
            }
        }
        return WithdrawalCause.None;
    }

    private static readonly WithdrawalCause[] Priority =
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
        if (settled || !Active(now))
        {
            return;
        }
        settled = true;
        until = now + seconds;
    }

    internal void Begin(float now, string reason, float seconds)
    {
        Reason = reason;
        until = now + seconds;
        settled = false;
        Announced = false;
    }
}
