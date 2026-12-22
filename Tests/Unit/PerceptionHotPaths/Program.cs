using EFT;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using SAIN.Components;
using Unity.Jobs;

SAIN.Components.PlayerComponentSpace.PartsFixture.Verify();
ScavChecks.Verify();

// Compare the three independent public updates with the batched path, including
// a moving limb, all hit combinations and the quarter-second visibility boundary.
var body=new BodyPartCollider();
var original=new EnemyPartDataClass(EBodyPart.Head,new(),[body]);
var grouped=new EnemyPartDataClass(EBodyPart.Head,new(),[body]);
var wall=new Collider();
float lastSight = 0, lastVision = 0, lastShot = 0;
Vector3 lastLocalAimPoint = default;
for(int i=0;i<32;i++)
{
    float time=Time.time=1+i*.17f;
    body.transform.position=new(i,3,7);
    Vector3 point=new(i*2,4,8);
    RaycastHit Hit(int bit)=>new((i & bit)==0 ? null : wall);
    if ((i & 1) == 0) lastSight = time;
    if ((i & 2) == 0) lastVision = time;
    if ((i & 4) == 0)
    {
        lastShot = time;
        lastLocalAimPoint = point - body.transform.position;
    }
    original.SetLineOfSight(point,body.BodyPartColliderType,Hit(1),ERaycastCheck.LineofSight,time);
    original.SetLineOfSight(point,body.BodyPartColliderType,Hit(2),ERaycastCheck.Vision,time);
    original.SetLineOfSight(point,body.BodyPartColliderType,Hit(4),ERaycastCheck.Shoot,time);
    int before=body.transform.Inverses;
    grouped.ApplyRaycastHits(point,body.BodyPartColliderType,Hit(1),Hit(2),Hit(4),time);
    if(body.transform.Inverses-before!=((i&7)==7 ? 0 : 1))throw new Exception("Point transformed more often than needed");
    body.transform.position+=new Vector3(3,-1,2);
    foreach(float sample in new[]{time,time+.25f,time+.25001f})
    {
        original.Update(sample); grouped.Update(sample);
        bool expectedSight = sample - lastSight <= .25f;
        bool expectedVision = expectedSight && sample - lastVision <= .25f;
        bool expectedShot = sample - lastShot <= .25f;
        Vector3? expectedAim = expectedShot ? lastLocalAimPoint + body.transform.position : null;
        if ((grouped.LineOfSight, grouped.CanBeSeen, grouped.CanShoot, grouped.ShootPoint) !=
            (expectedSight, expectedVision, expectedShot, expectedAim))
            throw new Exception($"Unexpected visibility history for mask {i & 7} at {sample}");
        if((original.LineOfSight,original.CanBeSeen,original.CanShoot,original.ShootPoint,original.TimeSeen)!=
           (grouped.LineOfSight,grouped.CanBeSeen,grouped.CanShoot,grouped.ShootPoint,grouped.TimeSeen))
            throw new Exception($"Raycast result diverged for mask {i&7} at {sample}");
    }
}

// Include colliders destroyed after scheduling, and repeated hits on a shared obstruction.
var resolved = new EnemyPartDataClass.BatchColliders();
RaycastHit.Lookups = 0;
for (var index = 0; index < 100; index++)
    grouped.ApplyRaycastHits(default, default, new(wall, 1), new(wall, 1), default, 5, resolved);
if (RaycastHit.Lookups != 1) throw new Exception("Repeated obstruction was resolved more than once");
if (!resolved.IsClear(256, new(null, 256)) || resolved.IsClear(1, new(wall, 1))) throw new Exception("Collider slot collision");
resolved.Clear();
if (!resolved.IsClear(1, new(null, 1))) throw new Exception("Stale collider across batches");
var hitsForPart = new RaycastHit[] { default, new(wall, 1), new(new Collider(), 2), new(null, 3) };
foreach (var s in hitsForPart)
foreach (var v in hitsForPart)
foreach (var h in hitsForPart)
{
    var part = new EnemyPartDataClass(EBodyPart.Head, new(), [body]);
    RaycastHit.Lookups = 0;
    part.ApplyRaycastHits(default, default, s, v, h, 5);
    part.Update(5);
    int expected = new[] { s, v, h }.Select(hit => hit.colliderInstanceID).Where(id => id != 0).Distinct().Count();
    if (RaycastHit.Lookups != expected || part.LineOfSight != (s.Hit == null) ||
        part.CanBeSeen != (s.Hit == null && v.Hit == null) || part.CanShoot != (h.Hit == null))
        throw new Exception("Repeated or destroyed collider mismatch");
}
Console.WriteLine("Passed 64 collider triplets, one Unity lookup per distinct nonzero collider ID.");

var cover=new SainBotCoverData();
var options=new SainBotCoverData.BotColliderQueryParams {minColliderSize=new(.25f,.5f,.25f),maxColliderSize=new(30,30,30)};
var first=new Collider(); var second=new Collider(); var third=new Collider();
var low=new Collider {bounds=new(new(1,.49f,1))};
var excluded=new Collider(); excluded.transform.parent=new Transform {name="ladder_metal"};
void Check(Collider[] hits,params Collider[] expected)
{
    Physics.Hits=hits;
    if(cover.OverlapBoxAndFilter(options)!=expected.Length || !cover.ValidCollidersList.Select(x=>x.Collider).SequenceEqual(expected))
        throw new Exception("Cover membership or encounter order changed");
}
Check([first,low,excluded,first,second,null],first,second);
first.bounds=low.bounds;
Check([first,third],first,second,third);
Check([],first,second,third);
excluded.transform.parent.name="usable";
Check([excluded],first,second,third,excluded);

// Equal-distance entries must receive the same ordering as the original unstable sort.
var ordered = new SainBotCoverData();
var sampleColliders = Enumerable.Range(0, 40).Select(i => new Collider()).ToArray();
for (int i = 0; i < sampleColliders.Length; i++)
    sampleColliders[i].bounds = new Bounds(new Vector3(i % 5 == 0 ? 12 : 1, 1, 1)) { center = new Vector3(i == 8 ? 65 : i % 3, 0, 0) };
Physics.Hits = sampleColliders;
ordered.OverlapBoxAndFilter(options);
var referenceOrder = ordered.ValidCollidersList.ToList();
foreach (int step in new[] { 0, 1, 2, 3 })
{
    var origin = new Vector3(step, 0, 0);
    for (int i = 0; i < referenceOrder.Count; i++)
    {
        var data = referenceOrder[i];
        data.SqrMagnitude = data.Collider.bounds.SqrDistance(origin);
        referenceOrder[i] = data;
    }
    referenceOrder.Sort((a, b) => a.SqrMagnitude.CompareTo(b.SqrMagnitude));
    if (referenceOrder.Count > 30) referenceOrder.RemoveAll(x => x.SqrMagnitude > 2500);
    ordered.HandleLists(origin);
    if (!referenceOrder.Select(x => (x.Collider, x.SqrMagnitude)).SequenceEqual(
        ordered.ValidCollidersList.Select(x => (x.Collider, x.SqrMagnitude))))
        throw new Exception("Cover order does not follow the distance to the nearest face");
}
var rejected = new SainBotColliderData(sampleColliders[0]);
if (rejected.ShallSkipRetry(1f, default, default))
    throw new Exception("An unchecked collider was skipped");
rejected.SetRetry(1f, default, default);
if (!rejected.ShallSkipRetry(2.9f, new Vector3(1.9f, 0, 0), new Vector3(0, 0, 1.9f))
    || rejected.ShallSkipRetry(3f, default, default)
    || rejected.ShallSkipRetry(2f, new Vector3(2f, 0, 0), default)
    || rejected.ShallSkipRetry(2f, default, new Vector3(0, 0, 2f)))
    throw new Exception("Rejected collider retry did not follow time and movement");

var scan = new SainBotCoverData();
for (int i = 0; i < 500; ++i)
{
    var entry = new SainBotColliderData(i % 37 == 0 ? null : new Collider());
    entry.SetRetry(1f, default, default);
    if (i == 380) entry.CoverPoint = new CoverPoint();
    scan.ValidCollidersList.Add(entry);
}
int checks = 0;
if (scan.NextCandidate(0, 2f, default, default, ref checks) != 380 || checks != 370 ||
    scan.NextCandidate(381, 2f, default, default, ref checks) != 500 || checks != 486 ||
    scan.NextCandidate(0, 3f, default, default, ref checks) != 1 ||
    scan.NextCandidate(2, 2f, new Vector3(2f,0,0), default, ref checks) != 2 ||
    scan.NextCandidate(3, 2f, default, new Vector3(0,0,2f), ref checks) != 3)
    throw new Exception("Cover scan skipped a live candidate or reused state across a yield");
Console.WriteLine("Passed 500-collider cover scan with destroyed entries, cached points, expiration and movement.");
CoverPathChecks.Run();

var sensors = Enumerable.Range(0, 3)
    .Select(_ => new EnemyPartDataClass(EBodyPart.Head, new(), [body])).ToArray();
var samples = new Dictionary<BodyPartCollider, EnemyPartDataClass.ColliderSample>();
for (int sweep = 0; sweep < 3; sweep++)
{
    body.transform.position = new Vector3(10 * sweep, sweep, 0);
    body.Collider.bounds = new Bounds(new Vector3(1 + sweep, 2 + sweep, 3));
    UnityEngine.Random.Draws = 0;
    var expected = sensors.Select(sensor => sensor.GetRaycast().CastPoint).ToArray();
    UnityEngine.Random.Draws = 0;
    samples.Clear();
    var actual = sensors.Select(sensor => sensor.GetRaycast(samples).CastPoint).ToArray();
    if (!actual.SequenceEqual(expected) || samples.Count != 1 || UnityEngine.Random.Draws != 3)
        throw new Exception("Synchronous raycast capture changed the random draws or target positions");
}
Console.WriteLine("Passed 96 vision comparisons, 3 moving-target sweeps, 4 cover queries and 4 cover order comparisons.");

var controller = new BotManagerComponent();
var observer = new BotComponent();
var target = new Enemy();
var place = new EnemyPlace(observer, target);
controller.BotSpawnController.SAINBots.Add(observer);
observer.EnemyController.EnemiesArray.Add(target);
target.KnownPlaces.LastSeenPlace = place;
var jobs = new EnemyPlaceRaycastJob(controller);
var routine = controller.Routine;
routine.MoveNext();
for (int sample = 0; sample < 3; sample++)
{
    place.Position = new Vector3(3 + sample, 0, 4);
    var before = place.Position;
    observer.Transform.Position = new Vector3(0, sample, 0);
    target.EnemyTransform.Position = new Vector3(sample, 0, 0);
    var expected = ((observer.Transform.Position - before).magnitude, (target.EnemyTransform.Position - before).magnitude);
    RaycastCommand.Result = sample == 1 ? wall : null;
    target.EnemyKnown = true;
    routine.MoveNext();
    if (place.DistanceUpdates.Count != sample) throw new Exception("Distance published a frame early");
    // The positions at publication can differ from the positions at scheduling.
    place.Position = new Vector3(100, 100, 100);
    target.EnemyKnown = false;
    routine.MoveNext();
    if (place.DistanceUpdates[sample] != expected || place.VisibilityUpdates[sample] != (sample != 1))
        throw new Exception("Enemy place sample changed when observer or target moved between frames");
    if (routine.Current is not WaitForSeconds { Seconds: 0.1f })
        throw new Exception("The next batch did not wait 0.1 seconds");
    var command = RaycastCommand.Issued[sample];
    var ray = before + Vector3.up - observer.Transform.EyePosition;
    if (command.Direction != ray * (1f / ray.magnitude) || command.Distance != ray.magnitude)
        throw new Exception("Visibility ray changed");
}
target.EnemyKnown = true;
routine.MoveNext();
jobs.Dispose();
jobs.Dispose();
if (routine.MoveNext() || JobHandle.Completions != 4 || place.DistanceUpdates.Count != 3)
    throw new Exception("Shutdown published stale distances or completed the same batch twice");
Console.WriteLine("Passed enemy-place sampling, next-frame publication, visibility and pending-job shutdown.");
