using System.Collections.Generic;
using UnityEngine;

namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        enum FlightResult { Moving, Arrived, Blocked }

        // Wall-safe projection keeps inertial cornering arcs from clipping into natural solid tiles.
        bool StepOpen(int cell,Vector3 next) {
            int dest=Grid.PosToCell(next);
            return dest==cell?index.Open(cell):field.LineOpen(cell,dest);
        }
        Vector3 ClampOpenStep(int cell,Vector3 cur,Vector3 next,Vector3 fallback) {
            if(StepOpen(cell,next))return next;
            Vector3 sx=new Vector3(next.x,cur.y,cur.z);
            if(StepOpen(cell,sx))return sx;
            Vector3 sy=new Vector3(cur.x,next.y,cur.z);
            if(StepOpen(cell,sy))return sy;
            Vector3 toWp=fallback-cur;
            float d=Mathf.Sqrt(toWp.x*toWp.x+toWp.y*toWp.y);
            if(d>1e-4f) {
                float s=Mathf.Min(d,Mathf.Sqrt((next.x-cur.x)*(next.x-cur.x)+(next.y-cur.y)*(next.y-cur.y)));
                Vector3 pulled=new Vector3(cur.x+toWp.x/d*s,cur.y+toWp.y/d*s,cur.z);
                if(StepOpen(cell,pulled))return pulled;
            }
            return cur;
        }
        // Both ship types use the same path validity, corner and arrival rules.
        // Waypoints are private to a flight. Only the BFS scratch space is shared.
        FlightResult AdvanceFlight(float dt,bool neutron,bool docking,int target,List<int> path,
            ref int next,ref int revision,ref Vector3 pos,ref float vx,ref float vy,out float ax,out float traveled) {
            ax=0f;traveled=0f;
            int cell=Grid.PosToCell(pos);
            if(index.Revision!=revision || !index.Open(cell)) {
                if(!field.PathOpen(cell,path,next)) {
                    if(!field.BuildSmooth(cell,target,index.Revision,path))return FlightResult.Blocked;
                    next=0;
                }
                revision=index.Revision;
            }
            float speed=neutron?Balance.NeutronSpeed:Balance.Speed;
            float accel=neutron?Balance.NeutronAccel:Balance.Accel;
            float brake=neutron?Balance.NeutronBrake:Balance.Brake;
            float radius=docking?HomeArriveRadius:TaskArriveRadius;
            Vector3 dest=docking?home:Point(target);
            while(next<path.Count-1 && (Point(path[next])-pos).sqrMagnitude<0.62f*0.62f &&
                field.LineOpen(cell,path[next+1]))next++;
            bool final=next>=path.Count-1;
            Vector3 wp=final?dest:Point(path[next]);
            float dx=wp.x-pos.x,dy=wp.y-pos.y;
            float dist=Mathf.Sqrt(dx*dx+dy*dy),aimDistance=dist;
            float desired=speed;
            if(final) {
                float braking=Mathf.Sqrt(2f*brake*dist);
                desired=Mathf.Min(speed,docking?Mathf.Min(braking,dist*6f):Mathf.Max(neutron?3.2f:2.6f,braking));
            } else {
                Vector3 ahead=Point(path[next+1])-wp;
                float len=Mathf.Sqrt(ahead.x*ahead.x+ahead.y*ahead.y);
                if(len>1e-4f && dist>1e-4f) {
                    float cosine=Mathf.Clamp((dx*ahead.x+dy*ahead.y)/(dist*len),-1f,1f);
                    desired=speed*Mathf.Lerp(0.45f,1f,(cosine+1f)*0.5f);
                    if(dist<1.1f && field.LineOpen(cell,path[next+1])) {
                        float lead=Mathf.Min(len,1.1f-dist)/len;
                        dx+=ahead.x*lead;dy+=ahead.y*lead;
                        aimDistance=Mathf.Sqrt(dx*dx+dy*dy);
                    }
                }
            }
            float scale=aimDistance>1e-4f?desired/aimDistance:0f;
            float dvx=dx*scale-vx,dvy=dy*scale-vy;
            float dv2=dvx*dvx+dvy*dvy,maxDv=accel*dt;
            if(dv2>maxDv*maxDv && dv2>1e-10f) {
                float k=maxDv/Mathf.Sqrt(dv2);
                dvx*=k;dvy*=k;
            }
            vx+=dvx;vy+=dvy;
            ax=Mathf.Clamp(dvx/dt,-accel,accel);
            Vector3 previous=pos;
            float step2=(vx*vx+vy*vy)*dt*dt;
            if(final && docking && (dist<=radius || step2>=dist*dist) && StepOpen(cell,dest)) {
                pos=dest;vx*=0.35f;vy*=0.35f;
            } else if(!final || dist>radius) {
                pos=ClampOpenStep(cell,pos,new Vector3(pos.x+vx*dt,pos.y+vy*dt,home.z),wp);
            }
            float moved2=(pos-previous).sqrMagnitude;
            traveled=Mathf.Sqrt(moved2);
            if(final && (pos-dest).sqrMagnitude<=radius*radius && (!docking || StepOpen(Grid.PosToCell(pos),dest))) {
                next=path.Count;
                return FlightResult.Arrived;
            }
            if((moved2<1e-8f && step2>0.000025f) || (!final && dist<1e-4f)) {
                if(!field.BuildSmooth(cell,target,index.Revision,path))return FlightResult.Blocked;
                next=0;revision=index.Revision;
            }
            return FlightResult.Moving;
        }
    }
}
