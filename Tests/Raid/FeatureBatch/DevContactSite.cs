using System;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Only called for disposable DEV scenes.
internal static class DevContactSite
{
    internal static bool Arrange(Player subject,Player target,Action<string,string,object> record, float distance = 10f)
    {
        if (!Find(subject.Position,distance,out var spot,out var visible)) return false;
        subject.Teleport(spot+Vector3.up*.03f);
        target.Teleport(visible+Vector3.up*.03f);
        record("lot2-place",subject.ProfileId,new {target=subject.ProfileId,site="initial-contact"});
        record("lot2-place",subject.ProfileId,new {target=target.ProfileId,site="initial-contact"});
        return true;
    }

    internal static bool Find(Vector3 origin,float distance,out Vector3 first,out Vector3 second)
    {
        first=second=default;
        int mask=LayersMaskController.HighPolyWithTerrainMask;
        for (int ring=0;ring<=5;ring++)
        for (int sector=0;sector<(ring==0?1:12);sector++)
        {
            var probe=origin+Quaternion.Euler(0,30*sector,0)*Vector3.forward*(5f*ring);
            if (!NavMesh.SamplePosition(probe,out var place,2f,NavMesh.AllAreas) || !Ground(place.position,mask)) continue;
            for (int heading=0;heading<12;heading++)
            {
                var ahead=Quaternion.Euler(0,30*heading,0)*Vector3.forward;
                var side=Vector3.Cross(Vector3.up,ahead);
                var spot=place.position;
                if (!NavMesh.SamplePosition(spot+ahead*distance,out var visible,.55f,NavMesh.AllAreas)
                    || Mathf.Abs(visible.position.y-spot.y)>.4f || !Ground(visible.position,mask)
                    || NavMesh.Raycast(spot,visible.position,out _,NavMesh.AllAreas)
                    || NavMesh.Raycast(spot-side*1.6f,spot+side*1.6f,out _,NavMesh.AllAreas)
                    || Physics.Linecast(spot+Vector3.up*1.4f,visible.position+Vector3.up*1.4f,mask,QueryTriggerInteraction.Ignore)) continue;
                first=spot;
                second=visible.position;
                return true;
            }
        }
        return false;
    }

    private static bool Ground(Vector3 point,int mask) =>
        Physics.Raycast(point+Vector3.up*.4f,Vector3.down,out var hit,.7f,mask,QueryTriggerInteraction.Ignore)
        && Mathf.Abs(hit.point.y-point.y)<.22f && hit.normal.y>.85f
        && !Physics.CheckCapsule(point+Vector3.up*.4f,point+Vector3.up*1.5f,.24f,mask,QueryTriggerInteraction.Ignore);
}
