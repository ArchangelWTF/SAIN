using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class ConflictAvoidanceConfig
{
    public bool WithdrawDuringCombat { get; set; } = true;
    public bool WithdrawOnLoss { get; set; } = true;
    public bool WithdrawOutnumbered { get; set; } = true;
    public bool WithdrawOnSupplies { get; set; } = true;
    public double CowardWithdrawal { get; set; } = 75;
    public double RatWithdrawal { get; set; } = 60;
    public double NormalWithdrawal { get; set; } = 30;
    public double AggressiveWithdrawal { get; set; } = 10;
    public double WithdrawalCargoBonus { get; set; } = 10;
    public double WithdrawalExtractBonus { get; set; } = 15;
    public double WithdrawalTime { get; set; } = 25;
    public int WithdrawalAmmo { get; set; } = 6;
    public double SupplyFightTime { get; set; } = 12;
    public bool Enabled { get; set; } = true;
    public int ValuableLoot { get; set; } = 250000;

    // Presets saved before individual thresholds only contained the Timmy/base value.
    private int? _rat;
    private int? _coward;
    private int? _snappingTurtle;
    private int? _normal;
    private int? _chad;
    private int? _wreckless;
    private int? _gigaChad;

    public int RatCargo
    {
        get { return _rat ?? ValuableLoot * 2; }
        set { _rat = value; }
    }

    public int CowardCargo
    {
        get { return _coward ?? ValuableLoot * 2; }
        set { _coward = value; }
    }

    public int SnappingTurtleCargo
    {
        get { return _snappingTurtle ?? ValuableLoot * 2; }
        set { _snappingTurtle = value; }
    }

    public int NormalCargo
    {
        get { return _normal ?? ValuableLoot * 3; }
        set { _normal = value; }
    }

    public int ChadCargo
    {
        get { return _chad ?? ValuableLoot * 5; }
        set { _chad = value; }
    }

    public int WrecklessCargo
    {
        get { return _wreckless ?? ValuableLoot * 5; }
        set { _wreckless = value; }
    }

    public int GigaChadCargo
    {
        get { return _gigaChad ?? ValuableLoot * 8; }
        set { _gigaChad = value; }
    }

    public double ChanceScale { get; set; } = 1;

    public int CargoThreshold(string personality)
    {
        return personality switch
        {
            "Timmy" => ValuableLoot,
            "Rat" => RatCargo,
            "Coward" => CowardCargo,
            "SnappingTurtle" => SnappingTurtleCargo,
            "Chad" => ChadCargo,
            "Wreckless" => WrecklessCargo,
            "GigaChad" => GigaChadCargo,
            _ => NormalCargo,
        };
    }

    public void Validate()
    {
        TacticValue.Range(ValuableLoot, 1, 10000000, nameof(ValuableLoot));
        TacticValue.Range(CowardWithdrawal, 0, 100, nameof(CowardWithdrawal));
        TacticValue.Range(RatWithdrawal, 0, 100, nameof(RatWithdrawal));
        TacticValue.Range(NormalWithdrawal, 0, 100, nameof(NormalWithdrawal));
        TacticValue.Range(AggressiveWithdrawal, 0, 100, nameof(AggressiveWithdrawal));
        TacticValue.Range(WithdrawalCargoBonus, 0, 100, nameof(WithdrawalCargoBonus));
        TacticValue.Range(WithdrawalExtractBonus, 0, 100, nameof(WithdrawalExtractBonus));
        TacticValue.Range(WithdrawalTime, 1, 90, nameof(WithdrawalTime));
        TacticValue.Range(WithdrawalAmmo, 1, 30, nameof(WithdrawalAmmo));
        TacticValue.Range(SupplyFightTime, 0, 120, nameof(SupplyFightTime));
        TacticValue.Range(RatCargo, 1, 80_000_000, nameof(RatCargo));
        TacticValue.Range(CowardCargo, 1, 80_000_000, nameof(CowardCargo));
        TacticValue.Range(SnappingTurtleCargo, 1, 80_000_000, nameof(SnappingTurtleCargo));
        TacticValue.Range(NormalCargo, 1, 80_000_000, nameof(NormalCargo));
        TacticValue.Range(ChadCargo, 1, 80_000_000, nameof(ChadCargo));
        TacticValue.Range(WrecklessCargo, 1, 80_000_000, nameof(WrecklessCargo));
        TacticValue.Range(GigaChadCargo, 1, 80_000_000, nameof(GigaChadCargo));
        TacticValue.Range(ChanceScale, 0, 2, nameof(ChanceScale));
    }
}
