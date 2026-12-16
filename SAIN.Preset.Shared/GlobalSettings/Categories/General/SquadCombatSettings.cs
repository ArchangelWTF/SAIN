using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Tactics;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public sealed class SquadCombatSettings
{
    [Description("Lets squadmates spread out and take different positions against the same enemy.")]
    [DataMember, Name("Coordinate squad positioning")]
    public bool Enabled = true;

    [Description("Lets a squadmate take another angle on the enemy to create a crossfire.")]
    [DataMember, Name("Use alternate squad angles")]
    public bool Crossfire = true;

    [Description("Lets a squadmate look for another entrance when the enemy is inside a building.")]
    [DataMember, Name("Look for a second entrance indoors")]
    public bool CrossfireBackDoor = true;

    [Description("Lets the bot enter through the second doorway after watching it.")]
    [DataMember, Name("Allow entry after watching a doorway")]
    public bool CrossfireBackDoorPush = true;

    [Description("How many seconds the bot watches the second entrance before it can consider going in.")]
    [DataMember, Name("Time to watch the second entrance (s)"), MinMax(1f, 90f)]
    public float CrossfireBackDoorHoldTime = 15f;

    [Description("Minimum angle in degrees between squad firing positions for an outdoor crossfire.")]
    [DataMember, Name("Alternate angle outdoors (degrees)"), MinMax(5f, 90f)]
    public float CrossfireMinAngle = 35f;

    [Description("Minimum angle in degrees between squad firing positions for an indoor crossfire.")]
    [DataMember, Name("Alternate angle indoors (degrees)"), MinMax(5f, 90f)]
    public float CrossfireIndoorMinAngle = 20f;

    [Description("Minimum separation in metres between squadmates choosing coordinated positions.")]
    [DataMember, Name("Minimum squad spacing (m)"), MinMax(2f, 15f)]
    public float MinSpacing = 4f;

    [Description("Farthest enemy distance in metres for the squad to consider coordinated positioning.")]
    [DataMember, Name("Maximum contact distance (m)"), MinMax(20f, 200f)]
    public float MaxEnemyDistance = 80f;

    [Description("Lets squadmates take supporting and moving roles during a coordinated maneuver.")]
    [DataMember, Name("Use squad maneuver roles")]
    public bool Maneuver = true;

    [Description("Percentage chance for a squad to start a maneuver when it has an opportunity.")]
    [DataMember, Name("Squad maneuver chance (%)"), MinMax(0f, 100f)]
    [DifficultyValue("SquadManeuver.Chance", DifficultyScale.Chance)]
    public float ManeuverChance = 60f;

    [Description("Seconds before the squad can consider another maneuver.")]
    [DataMember, Name("Squad maneuver retry (s)"), MinMax(0f, 180f)]
    [DifficultyValue("SquadManeuver.Retry", DifficultyScale.Delay)]
    public float ManeuverRetry = 25f;

    [Description("Percentage chance for this personality to enter through the second doorway after watching it.")]
    [DataMember, Name("Enter from the second doorway (%)"), MinMax(0f, 100f)]
    [DifficultyValue("SecondaryEntrance", DifficultyScale.Chance)]
    public Dictionary<EPersonality, double> EntryChance = new()
    {
        [EPersonality.GigaChad] = 100,
        [EPersonality.Chad] = 100,
        [EPersonality.Wreckless] = 100,
        [EPersonality.Normal] = 60,
        [EPersonality.Rat] = 0,
        [EPersonality.Timmy] = 0,
        [EPersonality.SnappingTurtle] = 0,
        [EPersonality.Coward] = 0,
    };
}
