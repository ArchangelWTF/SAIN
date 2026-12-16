using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Memory;

public partial class LocationTracker : BotBase
{
    public Collider BotZoneCollider
    {
        get { return BotZone?.Collider; }
    }

    public AIPlaceInfo BotZone
    {
        get { return BotOwner.AIData.PlaceInfo; }
    }

    public bool IsIndoors { get; private set; }

    public LocationTracker(BotComponent sain)
        : base(sain) { }

    public override void ManualUpdate()
    {
        if (_checkIndoorsTime < Time.time)
        {
            _checkIndoorsTime = Time.time + 0.2f;
            IsIndoors = Player.AIData.EnvironmentId != 0;
            ObserveTacticalEnvironment();
        }

        base.ManualUpdate();
    }

    private float _checkIndoorsTime;
}
