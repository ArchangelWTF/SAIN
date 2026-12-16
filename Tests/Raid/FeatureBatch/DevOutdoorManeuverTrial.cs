using System;
using System.Reflection;
using EFT;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Only paired disposable DEV actors. Move the target behind a real obstacle and let SAIN choose the subject's action.
internal sealed class DevOutdoorManeuverTrial
{
    private DevA15MovementHold hold;
    private int episode = -1;
    private float next, started, lastHiddenAt;
    private bool hidden, incoming, approach, coverOrdered, coverOccupied, outcomeSampled;
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private Action restoreSettings;
    private CoverPoint startingCover;
    private Action restorePersonality;

    private GameObject originPanel, targetPanel, curtain;
    private Vector3 hiddenDestination;
    private bool releasedActor;
    private string setupDetail;
    private float lastDetail;
    private static int SelectLayer(int mask)
    {
        foreach (string name in new[]{"HighPolyCollider","HighPolyColliders","Foliage","Terrain","Default"})
        {
            int layer=LayerMask.NameToLayer(name);
            if (layer>=0 && (mask & 1<<layer)!=0) return layer;
        }
        for (int i=0;i<32;i++) if ((mask & 1<<i)!=0) return i;
        throw new InvalidOperationException("Empty DEV geometry layer mask");
    }

    private static GameObject Panel(GameWorld world, Vector3 center, Vector3 direction, float width, int layer)
    {
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "DEV feint screen";
        panel.layer = layer;
        panel.transform.SetParent(world.transform, true);
        panel.transform.SetPositionAndRotation(center, Quaternion.LookRotation(direction,Vector3.up));
        panel.transform.localScale = new Vector3(width,3.8f,.12f);
        return panel;
    }

    // Find an actual walkable lane large enough for both lateral exits before placing the actors.
    // Once staged, only the opponent moves to hide and the subject's own mover handles every leg.
    private static bool PlaceFeintPair(Player subject,Player target,Action<string,string,object> record)
    {
        int mask=LayersMaskController.HighPolyWithTerrainMask;
        var origin=subject.Position;
        foreach (float ring in new[]{0f,5f,10f,16f,24f})
            for (int h=0;h<(ring==0?1:12);h++)
            {
                var probe=origin+Quaternion.Euler(0,h*30,0)*Vector3.forward*ring;
                if (!NavMesh.SamplePosition(probe,out var start,2.2f,NavMesh.AllAreas)) continue;
                var home=start.position;
                for (int i=0;i<16;i++)
                {
                    var forward=Quaternion.Euler(0,22.5f*i,0)*Vector3.forward;
                    var side=Vector3.Cross(Vector3.up,forward);
                    bool clear=true;
                    foreach (float lateral in new[]{-1.6f,1.6f})
                    {
                        if (!NavMesh.SamplePosition(home+side*lateral,out var open,.45f,NavMesh.AllAreas) ||
                            NavMesh.Raycast(home,open.position,out _,NavMesh.AllAreas) ||
                            Physics.CheckCapsule(open.position+Vector3.up*.45f,open.position+Vector3.up*1.35f,.2f,mask,QueryTriggerInteraction.Ignore))
                        { clear=false; break; }
                    }
                    if (!clear) continue;
                    foreach (float range in new[]{10f,8f,13f})
                    {
                        if (!NavMesh.SamplePosition(home+forward*range,out var remote,.6f,NavMesh.AllAreas) ||
                            Mathf.Abs(remote.position.y-home.y)>.6f) continue;
                        var eye=remote.position+Vector3.up*1.35f;
                        if (Physics.Linecast(home+Vector3.up*1.4f,eye,mask,QueryTriggerInteraction.Ignore) ||
                            Physics.Linecast(home+side*1.6f+Vector3.up*1.4f,eye,mask,QueryTriggerInteraction.Ignore) ||
                            Physics.Linecast(home-side*1.6f+Vector3.up*1.4f,eye,mask,QueryTriggerInteraction.Ignore)) continue;
                        subject.Teleport(home+Vector3.up*.03f);
                        target.Teleport(remote.position+Vector3.up*.03f);
                        record("lot2-controlled-input",subject.ProfileId,new {input="placed-at-native-initial-cover",target=target.ProfileId,
                            home=home.ToString(),opponent=remote.position.ToString(),range});
                        return true;
                    }
                }
            }
        return false;
    }

    private bool PrepareLane(GameWorld world, BotComponent bot, Player target, SAIN.SAINComponent.Classes.EnemyClasses.Enemy enemy,
        Action<string,string,object> record)
    {
        if (enemy.LastKnownPosition is not Vector3 known || !enemy.IsVisible) return false;
        int layer=SelectLayer(LayersMaskController.HighPolyWithTerrainMask.value);
        int sightLayers=LayersMaskController.HighPolyWithTerrainNoGrassMask.value & LayersMaskController.AI.value
            & LayersMaskController.HighPolyWithTerrainMaskAI.value;
        int eyeLayer=SelectLayer(sightLayers);
        setupDetail="no lateral hide point from this sighting";
        var home = bot.Position;
        var forward = Vector3.ProjectOnPlane(known-home,Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up,forward);
        if (Vector3.Distance(home,known)<5 || !NavMesh.SamplePosition(home,out var start,1.4f,NavMesh.AllAreas))
        { setupDetail="subject too close or off mesh"; return false; }
        for (int sign = 1; sign >= -1; sign -= 2)
        {
            if (!NavMesh.SamplePosition(known+side*(sign*6f),out var hiddenAt,2f,NavMesh.AllAreas)
                || Vector3.Distance(hiddenAt.position,known)<4f) continue;
            var direction = Vector3.ProjectOnPlane(home-hiddenAt.position,Vector3.up).normalized;
            originPanel = Panel(world,home+forward*1.35f+Vector3.up*1.4f,forward,.95f,layer);
            targetPanel = Panel(world,hiddenAt.position+direction*1.25f+Vector3.up*1.4f,direction,4.2f,eyeLayer);
            Physics.SyncTransforms();
            var path = new PathData();
            path.CalcPath(start.position,start.position);
            var point = new CoverPoint(bot,originPanel.GetComponent<Collider>(),path,start.position);
            if (HasPeekLane(point,known))
            {
                hiddenDestination=hiddenAt.position;
                curtain=Panel(world,target.Position-forward*1.6f+Vector3.up*1.4f,forward,5,eyeLayer);
                Physics.SyncTransforms();
                startingCover=point;
                coverOrdered=true;
                lastHiddenAt=Time.realtimeSinceStartup;
                bot.Cover.GetType().GetMethod("HoldRelocationPoint",Members).Invoke(bot.Cover,new object[]{point});
                record("lot2-controlled-input",bot.ProfileId,new {input="prepared-physical-feint-lane",target=target.ProfileId,
                    subjectMoved=false,collider=point.Collider.GetInstanceID(),known=known.ToString(),home=home.ToString()});
                return true;
            }
            setupDetail=$"no clear grounded opening at cover, mask {layer}, vision {eyeLayer}";
            RemovePanels();
        }
        return false;
    }

    private void RemovePanels()
    {
        foreach (var panel in new[]{originPanel,targetPanel,curtain})
            if (panel!=null) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
        originPanel=targetPanel=curtain=null;
    }

    private static bool HasPeekLane(CoverPoint point, Vector3 known)
    {
        var home=point.Position;
        if (!Physics.Linecast(known+Vector3.up*1.3f,home+Vector3.up*1.5f,
            LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)) return false;
        var side=Vector3.Cross(Vector3.up,Vector3.ProjectOnPlane(known-home,Vector3.up).normalized);
        foreach (float offset in new[]{1.1f,-1.1f,1.5f,-1.5f,2f,-2f})
        {
            if (NavMesh.SamplePosition(home+side*offset,out var spot,.5f,NavMesh.AllAreas)
                && Mathf.Abs(spot.position.y-home.y)<.45f && !NavMesh.Raycast(home,spot.position,out _,NavMesh.AllAreas)
                && !Physics.Linecast(spot.position+Vector3.up*1.4f,known+Vector3.up*1.3f,
                    LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)) return true;
        }
        return false;
    }

    internal static bool IsFeint(string variant) => variant is "feint-outdoor" or "feint-on-foot";
    internal static bool Supports(string variant) => variant is "maneuver-outdoor" or "relocation-outdoor" || IsFeint(variant);

    private void ConfigureBranch(string variant)
    {
        if (variant == "maneuver-outdoor") return;
        var type = typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.Tactics.ContactManeuvers", true);
        const BindingFlags fields = BindingFlags.Static | BindingFlags.NonPublic;
        var relocation = (OutdoorRelocationConfig)type.GetField("_relocateConfig",fields).GetValue(null);
        var feint = (CoverFeintConfig)type.GetField("_feintConfig",fields).GetValue(null);
        var previous = (relocation.Enabled, relocation.Chance, feint.Enabled, feint.MagazineCheck, feint.PeekChance, feint.Jump);
        restoreSettings = () => (relocation.Enabled, relocation.Chance, feint.Enabled, feint.MagazineCheck, feint.PeekChance, feint.Jump) = previous;
        relocation.Enabled = variant == "relocation-outdoor";
        relocation.Chance = 100;
        feint.Enabled = IsFeint(variant);
        if (variant == "feint-on-foot") feint.Jump = false;
        feint.MagazineCheck = false;
        feint.PeekChance = 100;
    }

    // Capture the cover decision after visual contact. Fall back to a context clip if
    // terrain prevents concealment during this scene.
    internal bool CanFilmContact(int index, float secondsSincePair) =>
        episode == index && (hidden || secondsSincePair >= 18f);

    internal void Tick(int index,string variant,GameWorld world,DevActors actors,Action<Player> protect,Action<string,string,object> record)
    {
        var subject=actors.Usec;
        var target=actors.Bear;
        if ((!actors.EnvironmentPair && variant != "feint-on-foot") || !actors.OwnsCard(world,DevRaidIdentity.Current,subject)) return;
        float now=Time.realtimeSinceStartup;
        if (episode!=index)
        {
            Release();
            episode=index;
            started=next=now;
            hidden=incoming=approach=coverOrdered=coverOccupied=outcomeSampled=false;
            lastHiddenAt=0;
            startingCover=null; releasedActor=false; setupDetail=null; lastDetail=0;
            ConfigureBranch(variant);
            if (restoreSettings != null)
                record("lot2-controlled-input", subject.ProfileId, new { target=target.ProfileId, input="branch-probabilities", variant });
        }
        if (now<next) return;
        next=now+.4f;
        protect(subject); protect(target);
        if (!SAINEnableClass.GetSAIN(subject.ProfileId,out var bot)) return;
        if (IsFeint(variant) && restorePersonality==null)
        {
            var original=bot.Info.Personality;
            bot.Info.SetPersonality(EPersonality.Chad);
            restorePersonality=()=>bot.Info.SetPersonality(original);
            record("lot2-controlled-input",subject.ProfileId,new {input="eligible-feint-personality",
                target=target.ProfileId,previous=original.ToString(),active=bot.Info.Personality.ToString()});
        }
        if (hold==null)
        {
            if (!DevA15MovementHold.TryStart(subject,target,out hold)) return;
            if (variant!="feint-on-foot") { hold.ReleaseSubject(); releasedActor=true; }
        }
        var enemy=bot.EnemyController.CheckAddEnemy(target);
        if (enemy==null) return;
        if (!outcomeSampled && variant != "maneuver-outdoor")
            outcomeSampled = DevOutcomeScoringTrial.TrySample(bot,enemy,record);
        if (!approach)
            approach=variant=="feint-on-foot" ? PlaceFeintPair(subject,target,record)
                : DevPerceptionAndDecisionTrial.Place(target,subject,false,18,record);
        if (variant=="feint-on-foot" && approach && !enemy.EnemyKnown)
            Lot35DoorScenarios.Cue(bot,target,SAIN.Preset.Shared.Enums.SAINSoundType.FootStep);
        if (!incoming)
        {
            enemy.Status.RegisterEnemyFlyBy();
            incoming=true;
            record("lot2-controlled-input",subject.ProfileId,new {target=target.ProfileId,input="incoming-round-notification"});
        }
        if (hidden && !coverOccupied && enemy.IsVisible && now-lastHiddenAt>2 &&
            !Physics.Linecast(bot.Transform.EyePosition,target.Position+Vector3.up*1.5f,
                LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore))
            hidden=false;
        if (variant=="feint-on-foot")
        {
            bot.BotOwner.ShootData.BlockFor(.65f);
            target.AIData.BotOwner.ShootData.BlockFor(.65f);
            if (startingCover==null && !hidden && now-started>1 && enemy.IsVisible)
                PrepareLane(world,bot,target,enemy,record);
            if (curtain!=null && !enemy.IsVisible)
            {
                target.Teleport(hiddenDestination+Vector3.up*.03f);
                curtain.SetActive(false); UnityEngine.Object.Destroy(curtain); curtain=null;
                hidden=true; lastHiddenAt=now;
                record("lot2-controlled-input",subject.ProfileId,new {input="concealed-opponent-withdraws",target=target.ProfileId});
            }
            if (!hidden && now-lastDetail>3)
            {
                lastDetail=now;
                record("lot2-feint-setup",subject.ProfileId,new {detail=setupDetail,seen=enemy.Seen,enemy.IsVisible,approach,
                    coverPrepared=startingCover!=null,curtain=curtain!=null,distance=enemy.RealDistance});
            }
        }
        if (!hidden && variant != "feint-on-foot" && now-started>4 && enemy.Seen)
        {
            Vector3 eye=bot.Transform.EyePosition;
            for (int i=0;i<32 && !hidden;i++)
            {
                var axis=Quaternion.Euler(0,i*11.25f,0)*Vector3.forward;
                var p=target.Position+axis*(2+i%8);
                if (!NavMesh.SamplePosition(p,out var nav,1,NavMesh.AllAreas) || Mathf.Abs(nav.position.y-p.y)>1 ||
                    !Physics.Linecast(eye,nav.position+Vector3.up*1.5f,LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)) continue;
                target.Teleport(nav.position+Vector3.up*.03f);
                hidden=true;
                lastHiddenAt=now;
                record("lot2-controlled-input",subject.ProfileId,new {target=target.ProfileId,input="target-behind-obstacle"});
            }
        }
        if (!hidden && (now-started < 4 || variant=="feint-on-foot" && !enemy.Seen)) bot.Steering.LookToPoint(target.Position+Vector3.up);
        // A mover request alone leaves CoverInUse null. Let the same cover controller used
        // by SeekCoverAction select and register the initial shelter. The subsequent
        // relocation or feint is never commanded by this fixture.
        if (hidden && !coverOccupied && (startingCover != null || bot.Cover.CoverPoints is { Count: > 0 }))
        {
            bot.Cover.UpdateCover(enemy);
            var point=bot.Cover.CoverPoint_MovingTo;
            if (!coverOrdered && IsFeint(variant) && enemy.LastKnownPosition is Vector3 known)
                point=bot.Cover.CoverPoints.Find(candidate=>candidate?.Collider!=null && !candidate.Spotted &&
                    !candidate.CoverData.IsBad && candidate.PathData.Path?.status==NavMeshPathStatus.PathComplete &&
                    Vector3.Distance(subject.Position,candidate.Position)<=18 && HasPeekLane(candidate,known) &&
                    Physics.Linecast(target.Position+Vector3.up*1.5f,candidate.Position+Vector3.up*1.1f,
                        LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore));
            if (!coverOrdered && point?.Collider != null && !point.CoverData.IsBad && !point.Spotted &&
                point.PathData.Path?.status == NavMeshPathStatus.PathComplete &&
                Vector3.Distance(subject.Position,point.Position)<=18 &&
                NavMesh.SamplePosition(point.Position,out var ground,.35f,NavMesh.AllAreas) &&
                Mathf.Abs(ground.position.y-point.Position.y)<.2f &&
                Physics.Raycast(ground.position+Vector3.up*.4f,Vector3.down,out var floor,.8f,
                    LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore) &&
                Physics.Linecast(target.Position+Vector3.up*1.5f,ground.position+Vector3.up*1.1f,
                    LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore))
            {
                subject.Teleport(floor.point+Vector3.up*.05f);
                coverOrdered=true;
                startingCover=point;
                record("lot2-controlled-input",subject.ProfileId,new {target=target.ProfileId,input="placed-at-native-initial-cover",collider=point.Collider.GetInstanceID()});
            }
            if (coverOrdered && startingCover!=null && IsFeint(variant))
                bot.Cover.GetType().GetMethod("HoldRelocationPoint",Members).Invoke(bot.Cover,new object[]{startingCover});
            if (bot.Cover.CoverInUse?.BotInThisCover == true &&
                (!IsFeint(variant) || startingCover?.Collider!=null && bot.Cover.CoverInUse.Collider==startingCover.Collider))
            {
                coverOccupied=true;
                record("lot2-initial-cover",subject.ProfileId,new {target=target.ProfileId,collider=bot.Cover.CoverInUse.Collider.GetInstanceID()});
            }
        }
        var motor=typeof(BotComponent).GetProperty("ContactMotion",Members)?.GetValue(bot);
        if (variant=="feint-on-foot" && hidden && startingCover!=null && !releasedActor)
        {
            bot.Cover.GetType().GetMethod("HoldRelocationPoint",Members).Invoke(bot.Cover,new object[]{startingCover});
            motor ??= typeof(BotComponent).GetMethod("ActiveContactMotion",Members).Invoke(bot,null);
            if (motor!=null && (string)motor.GetType().GetMethod("SelectCoverAction",Members).Invoke(motor,new object[]{enemy})=="M14")
            {
                hold.ReleaseSubject();
                releasedActor=true;
                record("lot2-controlled-input",subject.ProfileId,new {input="native-feint-accepted-subject-released",target=target.ProfileId});
            }
        }
        object Policy(string name)=>motor?.GetType().GetField(name,Members)?.GetValue(motor);
        object Trace(string name)
        {
            object policy=Policy(name);
            return policy?.GetType().GetProperty("Trace",Members)?.GetValue(policy);
        }
        var relocation=Trace("relocation") as RelocationTrace;
        var feint=Trace("feint") as CoverFeintTrace;
        var feintInput=Policy("feintFrame") as CoverFeintFrame;
        var config=motor?.GetType().GetField("_feintConfig",BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as CoverFeintConfig;
        var feintPolicy=Policy("feint") as CoverFeintPolicy;
        static double[] Coordinates(SAIN.SAINComponent.Classes.Tactics.Contact.ContactPoint? p) => p.HasValue ? new[]{p.Value.X,p.Value.Y,p.Value.Z} : null;
        record("lot2-outdoor-contact",subject.ProfileId,new {origin=Coordinates(feintPolicy?.Home),
            exposurePosition=Coordinates(feint?.LastExposedPosition),returnPosition=Coordinates(feint?.LastReturnPosition),
            exposureAt=feint?.LastExposedAt,returnAt=feint?.LastReturnAt,target=target.ProfileId,known=enemy.EnemyKnown,
            visible=enemy.IsVisible,seen=enemy.Seen,hidden,coverOrdered,coverOccupied,active=bot.CurrentAction?.GetType().Name,
            inCover=bot.Cover.CoverInUse?.BotInThisCover,coverPoints=bot.Cover.CoverPoints?.Count,
            relocation=relocation?.State,reason=relocation?.Reason,relocationTarget=relocation?.Target,
            relocationEpisode=relocation?.Episode,arrived=relocation?.Arrived,holding=relocation?.HoldApplied,
            moved=relocation?.MovementObserved,travel=relocation?.DistanceMoved,orders=relocation?.MoveOrders,
            samples=relocation?.Samples,concealed=relocation?.ConcealedPoints,candidates=relocation?.Candidates,
            destination=relocation?.Destination,
            feint=feint?.State,feintReason=feint?.Reason,feintTarget=feint?.Target,feintEpisode=feint?.Episode,
            feintDistance=feint?.DistanceMoved,completedPeeks=feint?.CompletedPeeks,leg=feint?.LastMoveLeg,
            returned=feint?.ReturnedObserved,exposed=feint?.ExposedObserved,feintMoved=feint?.MovementObserved,
            frameTarget=feintInput?.Target,frameCover=feintInput?.Cover,frameProtected=feintInput?.Protected,
            frameReason=feintInput!=null && config!=null ? CoverFeintPolicy.Gate(feintInput,config) : null,
            grounded=subject.MovementContext.IsGrounded,tilt=subject.MovementContext.Tilt,speed=subject.Velocity.magnitude});
    }

    internal void Release()
    {
        RemovePanels();
        restorePersonality?.Invoke();
        restorePersonality=null;
        restoreSettings?.Invoke();
        restoreSettings=null;
        if (hold==null) return;
        var previous=hold;
        hold=null;
        if (!previous.Release(out var detail)) throw new InvalidOperationException(detail);
    }
}
