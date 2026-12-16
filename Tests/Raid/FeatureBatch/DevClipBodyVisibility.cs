using System;
using System.Collections.Generic;
using System.IO;
using EFT;
using UnityEngine;
using UnityEngine.Rendering;

namespace PortBaseline;

// Read the actual player skins at clip time. Renderer.isVisible includes other cameras,
// so record the HORIZON camera's frustum, layer mask and occlusion setting independently.
internal sealed class DevClipBodyVisibility : IDisposable
{
    private readonly StreamWriter log;
    private readonly Player[] actors;
    private readonly Camera camera;
    private readonly Plane[] planes = new Plane[6];
    private readonly List<Renderer> renderers = new();
    private double next;
    private readonly bool compareOcclusion;
    private double started;

    internal DevClipBodyVisibility(string folder, Camera camera, Player subject, Player opponent, bool compareOcclusion)
    {
        this.camera = camera;
        this.compareOcclusion = compareOcclusion && camera.useOcclusionCulling;
        actors = new[] { subject, opponent };
        log = new StreamWriter(Path.Combine(folder, "body-visibility.csv"));
        log.WriteLine("clipFrame,unityFrame,actor,pov,skin,alive,renderers,enabled,active,forcedOff,shadowsOnly,layerIncluded,inFrustum,visibleAnyCamera,mask,occlusion,nearestBoundsCm,cameraToBotCm");
    }

    internal void Sample(int frame, double now)
    {
        if (frame==0) started=now;
        if (now < next) return;
        next = now + .1;
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        foreach (var actor in actors)
        {
            if (actor == null || actor.PlayerBody == null) continue;
            foreach (var part in actor.PlayerBody.BodySkins)
            {
                if (part.Value == null) continue;
                renderers.Clear();
                foreach (var renderer in part.Value.GetRenderers())
                    if (renderer != null) renderers.Add(renderer);
                Record(frame,actor,part.Key.ToString());
            }
        }
        // Change only the next camera render, after measuring the current one. The
        // preceding state in the CSV belongs to the captured frame with that number.
        if (compareOcclusion)
        {
            double elapsed=now-started;
            camera.useOcclusionCulling=!(elapsed>=5 && elapsed<7 || elapsed>=9 && elapsed<11);
        }
    }

    private void Record(int frame, Player actor, string skin)
    {
        int enabled=0,active=0,off=0,shadow=0,layers=0,inView=0,visible=0,nearest=-1;
        Vector3 eye=camera.transform.position;
        foreach (var r in renderers)
        {
            if (r.enabled) enabled++;
            if (r.gameObject.activeInHierarchy) active++;
            if (r.forceRenderingOff) off++;
            if (r.shadowCastingMode==ShadowCastingMode.ShadowsOnly) shadow++;
            if ((camera.cullingMask & (1 << r.gameObject.layer))!=0) layers++;
            if (GeometryUtility.TestPlanesAABB(planes,r.bounds)) inView++;
            if (r.isVisible) visible++;
            int cm=Mathf.RoundToInt(Vector3.Distance(eye,r.bounds.center)*100);
            if (nearest<0 || cm<nearest) nearest=cm;
        }
        int distance=Mathf.RoundToInt(Vector3.Distance(eye,actor.Position)*100);
        log.WriteLine(FormattableString.Invariant($"{frame},{Time.frameCount},{actor.ProfileId},{actor.PointOfView},{skin},{actor.HealthController?.IsAlive},{renderers.Count},{enabled},{active},{off},{shadow},{layers},{inView},{visible},{camera.cullingMask},{camera.useOcclusionCulling},{nearest},{distance}"));
    }
    public void Dispose()
    {
        if (compareOcclusion && camera!=null) camera.useOcclusionCulling=true;
        log.Dispose();
    }
}
