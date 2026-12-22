using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.Components;

public class LocationClass : GameWorldBase, IGameWorldClass
{
    public bool WinterActive
    {
        get { return Season == ESeason.Winter; }
    }

    public ESeason Season { get; private set; }
    public ELocation Location { get; private set; }

    public LocationClass(GameWorldComponent component)
        : base(component) { }

    public void Init() { }

    public void ManualUpdate(float currentTime, float deltaTime)
    {
        findLocation();
        findWeather(currentTime, deltaTime);
    }

    public void Dispose() { }

    private void findWeather(float currentTime, float deltaTime)
    {
        if (_weatherFound)
        {
            return;
        }

        if (_nextCheckWeatherTime > Time.time)
        {
            return;
        }

        _nextCheckWeatherTime = Time.time + 0.5f;

        if (SeasonsController.Controller == null)
        {
            return;
        }

        Season = SeasonsController.Controller.Season;
        if (Logger.DebugEnabled)
        {
            Logger.LogDebug($"Got Season {Season}");
        }
        _weatherFound = true;
    }

    private void findLocation()
    {
        if (!_foundLocation)
        {
            Location = parseLocation();
        }
    }

    private ELocation parseLocation()
    {
        ELocation Location = ELocation.None;
        string locationString = GameWorld.GameWorld?.LocationId;
        if (locationString.IsNullOrEmpty() || locationString == _lastUnknownLocationId)
        {
            return Location;
        }

        switch (locationString.ToLowerInvariant())
        {
            case "bigmap":
                Location = ELocation.Customs;
                break;

            case "factory4_day":
                Location = ELocation.Factory;
                break;

            case "factory4_night":
                Location = ELocation.FactoryNight;
                break;

            case "interchange":
                Location = ELocation.Interchange;
                break;

            case "laboratory":
                Location = ELocation.Labs;
                break;

            case "lighthouse":
                Location = ELocation.Lighthouse;
                break;

            case "rezervbase":
                Location = ELocation.Reserve;
                break;

            case "sandbox":
                Location = ELocation.GroundZero;
                break;

            case "sandbox_high":
                Location = ELocation.GroundZero;
                break;

            case "shoreline":
                Location = ELocation.Shoreline;
                break;

            case "tarkovstreets":
                Location = ELocation.Streets;
                break;

            case "woods":
                Location = ELocation.Woods;
                break;

            case "terminal":
                Location = ELocation.Terminal;
                break;

            case "town":
                Location = ELocation.Town;
                break;

            case "labyrinth":
                Location = ELocation.Labyrinth;
                break;

            default:
                _lastUnknownLocationId = locationString;
                Logger.LogWarning($"Unknown location ID [{locationString}]. Using default map settings.");
                Location = ELocation.None;
                break;
        }

        _foundLocation = Location != ELocation.None;
        return Location;
    }

    private bool _weatherFound;
    private float _nextCheckWeatherTime;
    private bool _foundLocation;
    private string _lastUnknownLocationId;
}
