using System;
using System.Collections.Generic;
using UnityEngine;

namespace SingularitySupplier {
    // One transient clock per leg. Never save a reservation, an animation or an arrival callback.
    internal sealed class Jump {
        internal const float Delay=2f, HoleTime=0.84f, StarTime=0.60f;
        internal float flying,age;
        internal float heading=0f; // Rendered disk bank or magnetic pole, in degrees.
        // Visual offsets only. Keep the departure point fixed for simulation and recovery.
        internal float originBob=0f;
        internal float rimFactor=0f;
        internal bool active,star,snap;
        internal int world;
        internal Vector3 from,to;
        internal float Progress {get{return Math.Min(1f,age/(star?StarTime:HoleTime));}}
        internal void Reset(){flying=age=0f;active=false;}
        internal static float Ease(float a,float b,float t) {
            float x=Math.Max(0f,Math.Min(1f,(t-a)/(b-a)));
            return x*x*(3f-2f*x);
        }
        internal static float HoleScale(float p) {
            // Brief swell before accelerating inward. The reveal at the exit is unchanged.
            float t=p/0.48f;
            float swell=0.067f*Ease(0f,0.12f,p)*(1f-Ease(0.12f,0.29f,p));
            return 1f+swell-Ease(0f,1f,t*t)+Ease(0.73f,0.98f,p);
        }
        internal static float StarTravel(float p){return Ease(0.32f,0.78f,p);}
        internal static float Alignment(float p){return Ease(0f,0.29f,p)*(1f-Ease(0.83f,1f,p));}
        internal static float Streak(float p){return Ease(0.23f,0.38f,p)*(1f-Ease(0.74f,0.93f,p));}
    }

    public sealed partial class SupplyDock {
        readonly Jump jump=new Jump();
        enum JumpResult { Fly, Winding, Landed, Invalid }

        // Validate the route twice. A wall may change while the two endpoints are visible.
        // The energy quote uses the remaining waypoints, including detours around rock.
        JumpResult StepJump(Jump j,NeutronUnit unit,float dt,int target,List<int> path,int next,
            float load,ref Vector3 pos,ref Vector3 shown,ref Vector3 damping) {
            if(!teleportEnabled || tonnes<=0f || !working || waiting || tripped || flushRequested ||
               joules<=0 || unpaid>0 || target<0 || dt<=0f) {
                j.Reset();return JumpResult.Fly;
            }
            bool star=unit!=null;
            if(!j.active) {
                j.flying+=dt;
                if(j.flying+0.00001f<Jump.Delay)return JumpResult.Fly;
                // A normal approach is faster when already close. Still recover a circling unit.
                float near=star?7f:7.5f;
                float d2=(Point(target)-pos).sqrMagnitude;
                if(d2<=TaskArriveRadius*TaskArriveRadius || (d2<near*near && j.flying<Jump.Delay+1f))
                    return JumpResult.Fly;
            } else {
                j.age+=dt;
                if(j.Progress<0.99999f)return JumpResult.Winding;
            }
            bool valid=EnabledByBuilding() && (star?unit.ValidJob():
                leg==Leg.Gather?ValidGather(gameObject.GetMyParentWorldId()):ValidJob());
            if(!valid || !index.Open(target) || (j.active && (j.world!=index.id || (j.to-Point(target)).sqrMagnitude>0.001f))) {
                j.Reset();return JumpResult.Invalid;
            }
            if(next>=path.Count || path[path.Count-1]!=target || !field.PathOpen(Grid.PosToCell(pos),path,next)) {
                j.Reset();return JumpResult.Fly; // hand a changed route back to AdvanceFlight
            }
            float distance=0f;
            Vector3 prev=pos;
            for(int i=next;i<path.Count;i++) {
                Vector3 point=Point(path[i]);
                distance+=(float)Math.Sqrt((point-prev).sqrMagnitude);prev=point;
            }
            double cost=Balance.Travel(distance)*Balance.Rate(load);
            if(cost>joules) {j.Reset();return JumpResult.Fly;}
            if(!j.active) {
                j.world=index.id;j.star=star;j.from=pos;j.to=prev;j.age=0;j.active=true;
                return JumpResult.Winding;
            }
            pos=shown=prev;damping=new Vector3(0f,0f,0f);
            j.snap=true;
            Debit(cost);
            j.Reset();
            return JumpResult.Landed;
        }
    }
}
