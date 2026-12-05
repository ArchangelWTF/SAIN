using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Tactics;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public sealed class SquadCombatSettings
{
    [DataMember, Name("Coordinate squad positioning")]
    public bool Enabled = true;
    [DataMember, Name("Use alternate squad angles")]
    public bool Crossfire = true;
    [DataMember, Name("Look for a second entrance indoors")]
    public bool CrossfireBackDoor = true;
    [DataMember, Name("Allow entry after watching a doorway")]
    public bool CrossfireBackDoorPush = true;
    [DataMember, Name("Time to watch the second entrance (s)"), MinMax(1f, 90f)]
    public float CrossfireBackDoorHoldTime = 15f;
    [DataMember, Name("Alternate angle outdoors (degrees)"), MinMax(5f,90f)]
    public float CrossfireMinAngle = 35f;
    [DataMember, Name("Alternate angle indoors (degrees)"), MinMax(5f,90f)]
    public float CrossfireIndoorMinAngle = 20f;
    [DataMember, Name("Minimum squad spacing (m)"), MinMax(2f,15f)]
    public float MinSpacing = 4f;
    [DataMember, Name("Maximum contact distance (m)"), MinMax(20f,200f)]
    public float MaxEnemyDistance = 80f;
    [DataMember, Name("Use squad maneuver roles")]
    public bool Maneuver = true;
    [DataMember, Name("Squad maneuver chance (%)"), MinMax(0f,100f)]
    [DifficultyValue("SquadManeuver.Chance",DifficultyScale.Chance)]
    public float ManeuverChance = 60f;
    [DataMember, Name("Squad maneuver retry (s)"), MinMax(0f,180f)]
    [DifficultyValue("SquadManeuver.Retry",DifficultyScale.Delay)]
    public float ManeuverRetry = 25f;
    [DataMember, Name("Enter from the second doorway (%)"), MinMax(0f,100f)]
    [DifficultyValue("SecondaryEntrance",DifficultyScale.Chance)]
    public Dictionary<EPersonality,double> EntryChance = new()
    {
        [EPersonality.GigaChad]=100, [EPersonality.Chad]=100, [EPersonality.Wreckless]=100,
        [EPersonality.Normal]=60, [EPersonality.Rat]=0, [EPersonality.Timmy]=0,
        [EPersonality.SnappingTurtle]=0, [EPersonality.Coward]=0
    };
}
