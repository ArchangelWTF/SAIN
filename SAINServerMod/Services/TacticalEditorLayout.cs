using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Tactics;

namespace SAINServerMod.Services;

public sealed record TacticalEntry(TacticalEditorItem Item, string? Row, string? Personality);

public sealed record TacticalBlock(string Group, TacticalSetting Owner, TacticalEntry[] Entries)
{
    public string Key
    {
        get { return Owner.Path; }
    }

    public string Title
    {
        get { return Owner.Title; }
    }
}

public static class TacticalEditorLayout
{
    // Paths refer to the profile schema. Several controls tune a switch in another settings class.
    private static Dictionary<string, string> ParameterOwners()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        void Bind(string section, string owner, string members)
        {
            string Path(string member)
            {
                return member.StartsWith("General.") || member.StartsWith("Hearing.") ? member : section + "." + member;
            }

            foreach (var member in members.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                result.Add(Path(member), Path(owner));
            }
        }

        void General(string owner, string members)
        {
            Bind("General", owner, members);
        }

        void Door(string owner, string members)
        {
            Bind("General.DoorTactics", owner, members);
        }

        void PhysicalDoor(string owner, string members)
        {
            Bind("General.Doors", owner, members);
        }

        void Squad(string owner, string members)
        {
            Bind("General.SquadCombat", owner, members);
        }

        void Difficulty(string owner, string members)
        {
            Bind("General.TacticalDifficulty", owner, members);
        }

        General("ReactToGas", "GasCoughInterval GasExposureRamp GasExposureRecovery GasSampleInterval");
        General("AllowTacticalMistakes", "TacticalMistakeChances TacticalMistakeMultiplier");
        General("UseDecisionVariety", "HiddenChoiceIntensity");
        General(
            "UseHiddenContactTactics",
            "HiddenFallBackWeight HiddenFlankWeight HiddenGrenadeWeight HiddenHoldWeight HiddenPushWeight HiddenSearchWeight"
        );
        General(
            "UseVisibleContactTactics",
            "VisibleCoverMemory VisibleCoverWeight VisiblePushDistance VisiblePushWeight VisibleShootWeight"
        );
        General("KeepLastSeenAngle", "SightCloseDistance SightCloseDuration SightMaxDistance SightMediumDuration");
        General("HoldPostCombatReady", "PostCombatReadySeconds");
        General("PredictSquadCrossings", "SquadCrossingPrediction SquadCrossingRadius");
        General("CoordinateSquadAssault", "SquadAssaultWeakness");
        General("JudgeOffensiveGrenades", "GrenadeJudgmentChance");
        General("GrenadeCornerTargets", "TacticalThrowCornerDistance");
        General("GrenadeDoorTargets", "DoorThrowDepthFirst DoorThrowDepthSecond DoorThrowDepthThird");
        General("TacticalGrenadeTrajectories", "TacticalThrowRange PreparedThrowLifetime");
        General("HearNearbyThrower", "ExplosionContactRange");
        General("ChooseTimedGrenade", "MinimumGrenadeTimer ShortGrenadeDistance PreferShortGrenadeIndoors");
        General("FilterOffensiveGrenades", "AllowOffensiveFlash");
        General("TrackOwnGrenades", "OwnGrenadeDepartureGrace OwnGrenadeExitPadding OwnGrenadeRefresh");
        Bind("General.Cover", "TakeCoverOnDistantHit", "DistantHitMinimumDistance");
        Bind("General.TacticalDevices", "StayDark", "ContactLifetime ContactRange HoldSpeed");
        Bind("General.TacticalDevices", "RestLights", "RestDelay RestSpeed RestInterval");
        Bind(
            "General.TacticalSearch",
            "QuietApproach",
            "SinceSeen SinceFire QuietBudget WalkDistance CrouchDistance WalkSpeed CrouchSpeed CrouchPose"
        );
        Bind("General.TacticalSearch", "ForgetEmptySearch", "ForgetAfterSilence");
        Bind("General.TacticalLoadout", "RecoverStaleReload", "StaleReloadSeconds");
        Bind("General.TacticalLoadout", "RecoverMagazine", "MagazineRecoveryDistance");
        Bind("General.TacticalLoadout", "FasterRifleRecovery", "MarksmanRecovery SniperRecovery");
        Bind("Hearing", "TacticalGunfire", "GunfireInterestDistance GunfireLookInterval IncomingGunfireMemory");
        Bind("Hearing", "AllowDistantGunfireSearch", "GunfireSearchInterval");
        Bind("Hearing.MovementSounds", "GaitBasedRange", "QuietRangeMeters WalkRangeMeters SprintRangeMeters");

        Difficulty("General.CoordinateSquadAssault", "AssaultChance AssaultRetry");
        Difficulty("General.TacticalEnvironment.CornerChases", "ChaseChance ChaseCooldown");
        Difficulty("General.TacticalEnvironment.CornerPrefire", "PrefireChance");
        Difficulty("General.TacticalEnvironment.CornerPeeks", "PeekChance PeekCooldownMin PeekCooldownMax");
        Difficulty("General.TacticalEnvironment.CombatLeans", "LeanChance LeanCooldownMin LeanCooldownMax");
        Difficulty("General.TacticalEnvironment.CoverFeints", "FeintPeekChance FeintMagazineChance FeintRetry");
        Difficulty("General.TacticalEnvironment.Relocation", "RelocationChance RelocationRetry");
        Difficulty("General.TacticalEnvironment.TacticalJumps", "AirShotChance");
        Difficulty("General.JudgeOffensiveGrenades", "CampBonus RoomBonus VulnerableBonus ThrowRetryMin ThrowRetryMax");
        Squad("Crossfire", "CrossfireMinAngle CrossfireIndoorMinAngle");
        Squad("CrossfireBackDoor", "CrossfireBackDoorHoldTime");
        Squad("CrossfireBackDoorPush", "EntryChance");
        Squad("Maneuver", "ManeuverChance ManeuverRetry");

        Door(
            "General.Doors.NativeDoorEntry",
            "EntryPreparedChance EntryRushChance EntryRetreatChance EntrySearchChance EntryMoveChance EntryMinimumStamina EntryCrossingLimit EntryRetry"
        );
        Door("ReservationsEnabled", "ReservationRenewInterval ReservationBusyRetry ReservationDuration");
        Door(
            "EmergencyInterruptions",
            "EmergencyRetreatDistance EmergencySoundAge EmergencySoundDoorDistance EmergencyMaxPath EmergencyDuration EmergencyStabilization"
        );
        Door("SquadChecks", "ThirdPartySoundDistance ThirdPartySoundAge CloseGunfireAge CloseGunfireDistance");
        Door("ResumeAfterThirdParty", "ResumeWindow");
        Door("SquadRoles", "SquadRoleMaxDistance SquadRoleLimit SquadRoleOfferLifetime SquadRoleDuration");
        Door("RoomClear", "RoomClearChance RoomClearWrecklessChance RoomClearNormalChance RoomClearGrenadeChance RoomClearAllowsFeints");
        Door("SearchRoomClear", "SearchRoomClearChance SearchRoomClearMaxInfoAge SearchRoomClearAllowsFeints");
        Door("JumpPeek", "RunByChance GigaChadPeekChance StepPeek");
        Door("HoldStepToOpenAngle", "HoldStepToOpenAngleMax");
        Door("RoomTrap", "HoldStanceDoorTrap RoomTrapAllowsFeints GigaChadTrapFakeHealChance");
        Door("FakeHeal", "FakeStimulators FakeMedicalPreference");
        PhysicalDoor("DoorTransitEnabled", "DoorTransitAnticipation DoorTransitBlockedLimit DoorTransitSlowDistance DoorTransitSpeedCap");
        PhysicalDoor("CloseBlockingDoors", "DoorCloseRetry DoorOpenGrace DoorOccupiedRadius");
        PhysicalDoor(
            "RecoverFrozenDoors",
            "DoorAnimationGrace DoorSampleInterval DoorStableDuration DoorSuspicionDelay DoorUncertaintyLimit"
        );
        PhysicalDoor("CorrectDoorMotion", "DoorJamDelay DoorLeafDistance DoorHumanClearance DoorSwingDuration");
        PhysicalDoor("CheckLiveDoorPanels", "DoorPanelClearance");
        return result;
    }

    private static readonly Dictionary<string, (string Row, string Column)> _doorPersonalities = new()
    {
        ["GigaChadChance"] = ("Door tactic chance (%)", "GigaChad"),
        ["ChadChance"] = ("Door tactic chance (%)", "Chad"),
        ["SnappingTurtleChance"] = ("Door tactic chance (%)", "SnappingTurtle"),
        ["RatChance"] = ("Door tactic chance (%)", "Rat"),
        ["GigaChadFakeTrickChance"] = ("Door feint chance (%)", "GigaChad"),
        ["ChadFakeTrickChance"] = ("Door feint chance (%)", "Chad"),
        ["NormalFakeTrickChance"] = ("Door feint chance (%)", "Normal"),
        ["RoomClearChance"] = ("Room clear chance (%)", "GigaChad / Chad"),
        ["RoomClearWrecklessChance"] = ("Room clear chance (%)", "Wreckless"),
        ["RoomClearNormalChance"] = ("Room clear chance (%)", "Normal"),
    };

    private static readonly TacticalBlock[] _blocks = Build();
    public static readonly string[] Groups = _blocks.Select(b => b.Group).Distinct().Order().ToArray();

    private static TacticalBlock[] Build()
    {
        var items = TacticalEditorIndex.Items.ToDictionary(i => i.Field.Path);
        var owners = ParameterOwners();
        var rows = new List<(string Owner, TacticalEntry Entry)>();
        foreach (var (path, item) in items)
        {
            string schema = path;
            string leaf = path[(path.LastIndexOf('.') + 1)..];
            string? row = null;
            string? column = null;
            if (Enum.TryParse<EPersonality>(leaf, out _) && item.Field.Title.EndsWith($" ({leaf})"))
            {
                schema = path[..path.LastIndexOf('.')];
                row = item.Field.Title[..^(leaf.Length + 3)];
                column = leaf;
            }
            else if (path.StartsWith("General.DoorTactics.") && _doorPersonalities.TryGetValue(leaf, out var door))
            {
                (row, column) = door;
            }

            string owner = path;
            if (owners.TryGetValue(schema, out var mapped))
            {
                owner = mapped;
            }
            else if (!item.Field.IsBoolean)
            {
                var sectionToggle = schema[..schema.LastIndexOf('.')] + ".Enabled";
                if (items.ContainsKey(sectionToggle))
                {
                    owner = sectionToggle;
                }
            }
            rows.Add((owner, new(item, row, column)));
        }

        return rows.GroupBy(r => r.Owner)
            .Select(g =>
            {
                var owner = items[g.Key];
                var entries = g.Select(r => r.Entry)
                    .OrderByDescending(e => e.Item.Field.Path == g.Key)
                    .ThenByDescending(e => e.Item.Field.IsBoolean)
                    .ThenBy(e => e.Item.Field.Title, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                return new TacticalBlock(owner.Group, owner.Field, entries);
            })
            .OrderBy(b => b.Group)
            .ThenByDescending(b => b.Key.EndsWith(".Enabled"))
            .ThenBy(b => b.Title)
            .ToArray();
    }

    public static IEnumerable<TacticalBlock> Find(string group, string query, string view, TacticalProfile draft)
    {
        query = query.Trim();
        foreach (var block in _blocks)
        {
            if (group.Length > 0 && group != block.Group)
            {
                continue;
            }
            bool matchedBlock = block.Title.Contains(query, StringComparison.OrdinalIgnoreCase);
            var visible = block
                .Entries.Where(e =>
                    (
                        view switch
                        {
                            "switches" => e.Item.Field.IsBoolean,
                            "numbers" => !e.Item.Field.IsBoolean,
                            "overrides" => draft.Values.ContainsKey(e.Item.Field.Path),
                            _ => true,
                        }
                    )
                    && (
                        matchedBlock
                        || e.Item.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || e.Row?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                    )
                )
                .ToArray();
            if (visible.Length > 0)
            {
                yield return block with
                {
                    Entries = visible,
                };
            }
        }
    }
}
