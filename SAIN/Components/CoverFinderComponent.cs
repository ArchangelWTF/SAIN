using System.Collections;
using System.Collections.Generic;
using EFT;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace SAIN.Components.CoverFinder;

public class CoverFinderComponent : BotComponentBase
{
    private const float FIND_COVER_INTERVAL = 1f / 10f;

    public ECoverFinderStatus CurrentStatus { get; private set; }

    public BotComponent Bot { get; private set; }
    private readonly CoverScanResults<CoverPoint> _results = new();

    public List<CoverPoint> CoverPoints
    {
        get { return _results.Published; }
    }

    internal bool UsesCompletedResults
    {
        get { return _results.Buffered; }
    }

    private CoverAnalyzer CoverAnalyzer { get; set; }

    public void Init(BotComponent bot)
    {
        base.Init(bot.PlayerComponent, bot.BotOwner);
        Bot = bot;

        CoverAnalyzer = new CoverAnalyzer(bot, this);

        bot.BotActivation.BotActiveToggle.OnToggle += botEnabled;
        bot.BotActivation.BotStandByToggle.OnToggle += botInStandBy;
        bot.OnDispose += botDisposed;
    }

#if DEBUG
    public void Update()
    {
        if (SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.DebugCoverFinder && CoverPoints.Count > 0)
        {
            DebugGizmos.DrawLine(CoverPoints.PickRandom().Position, Bot.Transform.EyePosition, Color.yellow, 0.05f, 0.1f);
        }
    }
#endif

    public override void Dispose()
    {
        base.Dispose();
        StopLooking();
        StopAllCoroutines();
        if (Bot != null)
        {
            Bot.OnDispose -= botDisposed;
            Bot.BotActivation.BotActiveToggle.OnToggle -= botEnabled;
            Bot.BotActivation.BotStandByToggle.OnToggle -= botInStandBy;
        }
        Destroy(this);
    }

    private void botInStandBy(bool value)
    {
        if (value)
        {
            ToggleCoverFinder(false);
        }
    }

    private void botEnabled(bool value)
    {
        if (!value)
        {
            ToggleCoverFinder(false);
        }
    }

    public void ToggleCoverFinder(bool value)
    {
        switch (value)
        {
            case true:
                LookForCover();
                break;

            case false:
                StopLooking();
                break;
        }
    }

    public void LookForCover()
    {
        if (_findCoverIterator != null)
        {
            return;
        }
        _findCoverIterator = FindCoverLoop();
        try
        {
            StartCoroutine(_findCoverIterator);
        }
        catch
        {
            StopLooking();
            throw;
        }
    }

    public void StopLooking()
    {
        var iterator = _findCoverIterator;
        _findCoverIterator = null;
        CurrentStatus = ECoverFinderStatus.None;
        try
        {
            if (iterator != null)
            {
                StopCoroutine(iterator);
            }
        }
        finally
        {
            (iterator as System.IDisposable)?.Dispose();
            _results.Clear();
        }
    }

    private float _nextGetCollidersTime;
    private readonly SainBotCoverData CoverData = new();

    private IEnumerator FindCoverLoop()
    {
        WaitForSeconds wait = new(FIND_COVER_INTERVAL);
        while (Bot != null)
        {
            Enemy enemy = Bot.EnemyController.GoalEnemy;
            var mode = ScanMode();
            if (mode == ScanOwnership.Suspend || mode == ScanOwnership.Buffered && enemy?.LastKnownPosition == null)
            {
                _results.Clear();
                CurrentStatus = ECoverFinderStatus.None;
                yield return wait;
                continue;
            }
            if (_results.Buffered && mode == ScanOwnership.Native)
            {
                _results.Clear();
            }
            if (enemy != null)
            {
                int max = 5;
                CurrentStatus = ECoverFinderStatus.SearchingColliders;

                if (_nextGetCollidersTime < Time.time)
                {
                    _nextGetCollidersTime = Time.time + 4;
                    SainBotCoverData.BotColliderQueryParams queryParams = new()
                    {
                        origin = Bot.NavMeshPosition + Vector3.up * 0.25f,
                        halfExtents = new Vector3(35, 5, 35),
                        mask = LayersMaskController.HighPolyWithTerrainNoGrassMask,
                        minColliderSize = new(0.25f, GlobalSettingsClass.Instance.General.Cover.CoverMinHeight, 0.25f),
                        maxColliderSize = new(30f, 30f, 30f),
                    };
                    CoverData.OverlapBoxAndFilter(queryParams);
                }
                CoverData.HandleLists(Bot.NavMeshPosition);

                _totalChecked = 0;

                string target = mode == ScanOwnership.Buffered ? enemy.EnemyProfileId : null;
                var candidates = _results.Begin(target);
                CurrentStatus = ECoverFinderStatus.SearchingColliders;
                List<SainBotColliderData> validCollders = CoverData.ValidCollidersList;
                int validCount = validCollders.Count;
                for (int i = 0; i < validCount; i++)
                {
                    bool buffered = mode == ScanOwnership.Buffered;
                    enemy = buffered ? Bot.GoalEnemy : Bot.EnemyController.GoalEnemy;
                    var lastKnown = enemy?.LastKnownPosition;
                    if (buffered && (lastKnown == null || enemy.EnemyProfileId != target || ScanMode() != mode))
                    {
                        _results.Clear();
                        break;
                    }
                    SainBotColliderData colliderData = validCollders[i];
                    Collider collider = colliderData.Collider;
                    if (collider == null)
                    {
#if DEBUG
                        Logger.LogDebug("collider null");
#endif
                        continue;
                    }
                    _totalChecked++;
                    if (lastKnown == null)
                    {
#if DEBUG
                        Logger.LogDebug("enemy null");
#endif
                        break;
                    }
                    var point = colliderData.CoverPoint;
                    if (point == null && colliderData.ShallSkipRetry(Time.time, Bot.NavMeshPosition, lastKnown.Value))
                    {
                        continue;
                    }
                    if (point != null && !point.ShallUpdate(enemy.EnemyProfileId))
                    {
                        point.CoverData.IsBad = false;
                        candidates.Add(point);
                    }
                    else
                    {
                        // Only the buffered branch just checked the live target, role and authority.
                        // Never carry those checks over a yield, even for the same target.
                        var botPosition = Bot.NavMeshPosition;
                        bool valid = CoverAnalyzer.TryCandidate(
                            in colliderData,
                            lastKnown.Value,
                            botPosition,
                            (lastKnown.Value - botPosition).normalized,
                            buffered,
                            out var result,
                            out _
                        );
                        if (point != null)
                        {
                            point.CoverData.IsBad = !valid;
                            // A point that did not move would otherwise be checked again in every scan
                            point.CoverData.TimeLastUpdated = Time.time;
                        }
                        if (valid)
                        {
                            candidates.Add(result);
                            if (point == null)
                            {
                                colliderData.CoverPoint = result;
                                validCollders[i] = colliderData;
                            }
                        }
                        else if (point == null)
                        {
                            colliderData.SetRetry(Time.time, botPosition, lastKnown.Value);
                            validCollders[i] = colliderData;
                        }
                    }
                    if (candidates.Count >= max)
                    {
                        break;
                    }

                    yield return null;
                }
                int candidateCount = candidates.Count;
                sort(candidateCount, candidates);
                if (mode == ScanOwnership.Buffered && !CanFinish(target))
                {
                    _results.Clear();
                }
                else
                {
                    _results.Complete();
                }
                var journal = Bot.DiagnosticJournal;
                if (journal?.Sample(Bot.ProfileId, "C07") == true)
                {
                    journal.Detail(
                        Bot,
                        "C07",
                        "scan",
                        new
                        {
                            mode = mode.ToString(),
                            availableColliders = validCount,
                            candidates = candidateCount,
                            published = CoverPoints.Count,
                            max,
                        },
                        target
                    );
                }
#if DEBUG
                log(CoverPoints.Count);
#endif
            }
            CurrentStatus = ECoverFinderStatus.None;
            yield return wait;
        }
    }

    private enum ScanOwnership
    {
        Native,
        Buffered,
        Suspend,
    }

    private bool CanFinish(string target)
    {
        var enemy = Bot.GoalEnemy;
        return enemy?.LastKnownPosition != null && enemy.EnemyProfileId == target && ScanMode() == ScanOwnership.Buffered;
    }

    private ScanOwnership ScanMode()
    {
        if (!SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.KeepCompletedSearch || !TacticalRoleScope.Supports(Bot))
        {
            return ScanOwnership.Native;
        }
        return TacticalIntegration.Read(Bot) switch
        {
            TacticalIntegration.Availability.Alive => ScanOwnership.Buffered,
            TacticalIntegration.Availability.ExternalAuthority => ScanOwnership.Native,
            _ => ScanOwnership.Suspend,
        };
    }

    private void sort(int coverCount, List<CoverPoint> points)
    {
        if (coverCount < 2)
        {
            return;
        }

        OrderPointsByPathDist(points);
    }

    private void log(int coverCount)
    {
        if (!DebugCoverFinder)
        {
            return;
        }

        if (_debugLogTimer < Time.time)
        {
            _debugLogTimer = Time.time + 1f;
            if (coverCount > 0)
            {
                Logger.LogInfo(
                    $"[{BotOwner.name}] - Found [{coverCount}] CoverPoints. Colliders checked: [{_totalChecked}] Collider Array Size = [{CoverData.ValidCollidersList.Count}]"
                );
            }
            else
            {
                Logger.LogWarning(
                    $"[{BotOwner.name}] - No Cover Found! Valid Colliders checked: [{_totalChecked}] Collider Array Size = [{CoverData.ValidCollidersList.Count}]"
                );
            }
        }
    }

    public static void OrderPointsByPathDist(List<CoverPoint> points)
    {
        points.Sort((x, y) => x.PathData.PathLength.CompareTo(y.PathData.PathLength));
    }

    public void OnDestroy()
    {
        StopLooking();
        StopAllCoroutines();
    }

    private void botDisposed()
    {
        Dispose();
    }

    private int _totalChecked;
    private float _debugLogTimer = 0f;
    private IEnumerator _findCoverIterator;

    public static bool PerformanceMode { get; private set; } = false;
    public static float CoverMinHeight { get; private set; } = 0.5f;
    public static float CoverMinEnemyDist { get; private set; } = 5f;
    public static float CoverMinEnemyDistSqr { get; private set; } = 25f;
    public static bool DebugCoverFinder { get; private set; } = false;

    static CoverFinderComponent()
    {
        PresetHandler.OnPresetUpdated += updateSettings;
        updateSettings(SAINPresetClass.Instance);
    }

    private static void updateSettings(SAINPresetClass preset)
    {
        PerformanceMode = SAINPlugin.LoadedPreset.GlobalSettings.General.Performance.PerformanceMode;
        CoverMinHeight = SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.CoverMinHeight;
        CoverMinEnemyDist = SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.CoverMinEnemyDistance;
        CoverMinEnemyDistSqr = CoverMinEnemyDist * CoverMinEnemyDist;
        DebugCoverFinder = SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.DebugCoverFinder;
    }
}
