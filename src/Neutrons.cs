using System;
using System.Collections.Generic;
using UnityEngine;

namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        float orbitPhase;
        NeutronUnit[] satellites;
        bool syncPending;
        int appliedNeutrons;

        void InitSatellites() {
            satellites=new NeutronUnit[Balance.MaxNeutrons];
            for(int i=0;i<Balance.MaxNeutrons;i++) satellites[i]=new NeutronUnit(this,i);
            SyncSatellites();
        }
        // Slider drags and copy-settings events only change the desired count.
        // Coalesce them before dispatch, outside the UI and storage event stacks.
        void SyncSatellites() {
            if(satellites==null || index==null || view==null)return;
            int target=Mathf.Clamp(neutrons,0,Balance.MaxNeutrons);
            appliedNeutrons=target;
            for(int i=0;i<satellites.Length;i++) {
                if(i<target) satellites[i].Activate();
                else satellites[i].Deactivate();
            }
            syncPending=false;
        }
        void WakeOrbitingSatellites() {
            if(satellites==null)return;
            for(int i=0;i<satellites.Length;i++) satellites[i].WakeNow();
        }
        void ReleaseSatellites() {
            if(satellites==null)return;
            for(int i=0;i<satellites.Length;i++)
                if(satellites[i]!=null)TryCleanup("Companion release",satellites[i].CleanUp);
        }
        int ActiveSatelliteCount() {
            if(satellites==null)return 0;
            int busy=0;
            for(int i=0;i<satellites.Length;i++) if(satellites[i].IsBusy)busy++;
            return busy;
        }
        Vector3 OrbitSlotOffset(int slotIndex,int totalCount,float rollDeg,out float theta,out float depthSign) {
            int n=Math.Max(1,totalCount);
            theta=orbitPhase+(2f*Mathf.PI*slotIndex/n);
            float ox=Mathf.Cos(theta)*Balance.OrbitRadiusX;
            float oy=Mathf.Sin(theta)*Balance.OrbitRadiusY;
            float rad=rollDeg*0.45f*Mathf.Deg2Rad;
            float c=Mathf.Cos(rad),s=Mathf.Sin(rad);
            // Lower half of ellipse (sin < 0) passes in front of the black hole, matching disk tilt.
            depthSign=-Mathf.Sin(theta);
            return new Vector3(ox*c-oy*s,ox*s+oy*c,0f);
        }

        sealed class NeutronUnit {
            internal enum Mode { Inactive, Orbit, Collect, Deliver, Empty }
            readonly SupplyDock dock;
            readonly int slot;
            internal Mode mode;
            Vector3 position,previous;
            float velX,velY,age,stall,delay,orbitTheta,depthSign;
            int goal=-1,waypoint,ticket=-1;
            readonly List<int> route=new List<int>();
            FetchChore job;
            Chore empty;
            Pickupable source;
            OrderLease lease;
            float requested,tripTonnes;
            GameObject cargoItem;
            Tag cargoTag;
            float cargoMass;
            int cargoMaxRank=10;
            bool wirelessDelivery,jobSweepOnly;
            string cargoName,targetName,taskLabel;
            Flight.NeutronView view;

            internal NeutronUnit(SupplyDock dock,int slot) {
                this.dock=dock;this.slot=slot;
            }
            internal bool IsBusy { get { return mode==Mode.Collect || mode==Mode.Deliver || mode==Mode.Empty; } }
            internal float ReservedMass { get { return mode==Mode.Deliver && cargoMass>0.0005f?cargoMass:0f; } }
            internal int ReservedMaxRank { get { return cargoMaxRank; } }
            internal float ReservedMassFor(Tag tag) {
                return mode==Mode.Deliver && cargoTag==tag && cargoMass>0.0005f?cargoMass:0f;
            }
            internal float SweepReservedMassFor(Tag tag) {
                return mode==Mode.Deliver && jobSweepOnly && cargoTag==tag && cargoMass>0.0005f?cargoMass:0f;
            }
            int Cell { get { return Grid.PosToCell(position); } }

            internal void WakeNow() {
                if(mode==Mode.Orbit)delay=0f;
            }

            internal string Describe() {
                if(mode==Mode.Collect || mode==Mode.Deliver) {
                    string act=Texts.Get(mode==Mode.Collect?"GET":(wirelessDelivery?"WIRE_GIVE":"GIVE"));
                    string mass=Feedback.FormatMass(mode==Mode.Deliver?cargoMass:requested);
                    return string.Format("{0}：{1} {2} {3} → {4}",
                        string.Format(Texts.Get("NEUTRON_UNIT"),slot+1),act,cargoName??"",mass,targetName??"");
                }
                if(mode==Mode.Empty)
                    return string.Format("{0}：{1} {2}",
                        string.Format(Texts.Get("NEUTRON_UNIT"),slot+1),Texts.Get("EMPTY"),targetName??"");
                return null;
            }

            internal void Activate() {
                if(mode!=Mode.Inactive)return;
                int activeCount=Math.Max(1,dock.appliedNeutrons);
                float roll=dock.view!=null?dock.view.CurrentRoll:0f;
                Vector3 host=dock.position;
                Vector3 off=dock.OrbitSlotOffset(slot,activeCount,roll,out orbitTheta,out depthSign);
                position=previous=host+off;
                velX=velY=0f;age=0f;
                delay=0.05f;
                mode=Mode.Orbit;
                if(view==null && dock.index!=null) view=new Flight.NeutronView(dock.index.id,position,slot);
            }

            // Physical items always remain safely in dock.hold, so deactivating a neutron star
            // simply releases its virtual reservation & lease with zero mass loss.
            internal void Deactivate() {
                if(mode==Mode.Inactive)return;
                ReleaseAll();
                ShutdownView();
            }

            void ShutdownView() {
                if(view!=null){view.Release();view=null;}
                mode=Mode.Inactive;
                velX=velY=0f;
            }

            internal void CleanUp() {
                ReleaseAll();
                ShutdownView();
            }

            void Unreserve() {
                int old=ticket;ticket=-1;
                if(old>=0 && source!=null) {
                    try {source.Unreserve(DockConfig.ID,old);}
                    catch(Exception ex) {Warn("Companion reservation release",ex);}
                }
            }
            void ReleaseAll() {
                Unreserve();
                if(lease!=null)lease.Taken=false;
                lease=null;job=null;empty=null;source=null;requested=0;stall=0;
                goal=-1;route.Clear();waypoint=0;
                cargoItem=null;cargoTag=Tag.Invalid;cargoMass=0f;cargoMaxRank=10;wirelessDelivery=false;jobSweepOnly=false;
                cargoName=null;targetName=null;taskLabel=null;
                if(mode!=Mode.Inactive)mode=Mode.Orbit;
            }

            int StartCell { get { int c=Cell; return dock.index.Open(c)?c:dock.Cell; } }
            bool RouteTo(int cell,Mode next) {
                if(!dock.field.BuildSmooth(StartCell,cell,dock.index.Revision,route))return false;
                goal=cell;waypoint=0;mode=next;return true;
            }

            void Abort() {
                ReleaseAll();
                delay=0.35f;
            }

            bool ValidJob() {
                if(mode==Mode.Empty)
                    return OrderLease.CanEmpty(empty,lease) && dock.Enabled(empty.choreType.Id) &&
                           Grid.PosToCell(empty.gameObject)==goal;
                bool sweepOnly;
                return job!=null && OrderLease.AllowsChore(job,dock.Enabled,out sweepOnly) && OrderLease.Ready(job,lease) &&
                       (mode!=Mode.Collect || (source!=null && OrderLease.EligibleSource(source,jobSweepOnly,dock.hold) && dock.SourceCell(source)==goal));
            }

            // Priority:
            //   1. Wireless draw directly from Black Hole's void hold (zero pickup flight!)
            //   2. EmptyStorage chores
            //   3. World fallback (Collect -> Deliver) when hold lacks the needed material
            bool TryDispatch(int parentWorld) {
                int start=StartCell;
                var orders=dock.index.Orders(parentWorld);

                // 1. Wireless delivery directly from dock.hold (instant fan-out across all 1-3 satellites)
                if(orders.Count>0 && dock.hold!=null && dock.hold.items.Count>0 && !dock.flushRequested) {
                    int scanLimit=Math.Min(orders.Count,64);
                    int cursorBase=dock.searchCursor;
                    for(int n=0;n<scanLimit;n++) {
                        int idx=(cursorBase+n)%orders.Count;
                        var f=orders[idx];
                        bool sweepOnly;
                        if(f==null || f.destination==dock.hold || !OrderLease.AllowsChore(f,dock.Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                        int to=Grid.PosToCell(f.destination);
                        if(!dock.field.Reaches(start,to,dock.index.Revision))continue;
                        Tag mTag;GameObject mGo;float mKg;string mName;
                        if(!dock.TryMatchInHold(f,dock.tonnes*1000f,sweepOnly,out mTag,out mGo,out mKg,out mName))continue;
                        if(!RouteTo(to,Mode.Deliver))continue;
                        lease=OrderLease.Claim(f);
                        if(lease==null){ReleaseAll();continue;}
                        dock.searchCursor=(idx+1)%orders.Count;
                        job=f;tripTonnes=dock.tonnes;wirelessDelivery=true;jobSweepOnly=sweepOnly;
                        cargoItem=mGo;cargoTag=mTag;cargoMass=mKg;cargoMaxRank=DestMaxSourceRank(f.destination);cargoName=mName;
                        targetName=OrderLease.ObjectName(f.destination);
                        taskLabel=OrderLease.ChoreTitle(f);
                        return true;
                    }
                }

                // 2. EmptyStorage chores
                if(dock.Enabled(Db.Get().ChoreTypes.EmptyStorage.Id)) {
                    var empties=dock.index.EmptyOrders(parentWorld);
                    for(int i=0;i<empties.Count;i++) {
                        var c=empties[i];
                        if(!OrderLease.CanEmpty(c,null))continue;
                        int to=Grid.PosToCell(c.gameObject);
                        if(!RouteTo(to,Mode.Empty))continue;
                        lease=OrderLease.Claim(c);
                        if(lease==null){ReleaseAll();continue;}
                        empty=c;tripTonnes=dock.tonnes;
                        taskLabel=OrderLease.ChoreTitle(c);
                        targetName=OrderLease.ObjectName(c.gameObject.transform);
                        cargoName=null;
                        return true;
                    }
                }

                // 3. Fallback: collect directly from world when Black Hole's hold does not have the item
                if(orders.Count==0)return false;
                int budget=2048;
                int worldScan=Math.Min(orders.Count,48);
                for(int n=0;n<worldScan && budget>0;n++) {
                    if(dock.searchCursor>=orders.Count)dock.searchCursor=0;
                    var f=orders[dock.searchCursor++];
                    bool sweepOnly;
                    if(f==null || f.destination==dock.hold || !OrderLease.AllowsChore(f,dock.Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                    int to=Grid.PosToCell(f.destination);
                    if(!dock.field.Reaches(start,to,dock.index.Revision))continue;
                    float limit=Math.Min(dock.tonnes*1000f,OrderLease.Room(f.destination));
                    if(limit<=0f)continue;
                    Pickupable best=null;
                    float bestCost=float.MaxValue,quantity=0f;
                    int pick=-1;
                    int orderBudget=Math.Min(budget,256);
                    foreach(Tag tag in f.tags) {
                        var choices=dock.index.Candidates(tag,f.criteria==FetchChore.MatchCriteria.MatchID,sweepOnly);
                        if(choices==null)continue;
                        int offset=choices.Count>orderBudget?dock.sourceCursor:0;
                        for(int i=0;i<choices.Count && orderBudget>0;i++) {
                            var p=choices[(offset+i)%choices.Count];orderBudget--;budget--;
                            if(orderBudget==0)dock.sourceCursor=(offset+i+1)%choices.Count;
                            if(p==null || !OrderLease.Eligible(p,f,sweepOnly))continue;
                            int cell=dock.SourceCell(p);
                            if(!dock.index.Open(cell))continue;
                            float amount=OrderLease.Quantity(p,f,limit);
                            if(amount<=0f)continue;
                            float cost=WorldIndex.CellDist(start,cell)+WorldIndex.CellDist(to,cell);
                            if(cost>=bestCost || !dock.field.Reaches(start,cell,dock.index.Revision))continue;
                            best=p;pick=cell;quantity=amount;bestCost=cost;
                        }
                        if(sweepOnly || orderBudget==0)break;
                    }
                    if(best!=null && RouteTo(pick,Mode.Collect)) {
                        lease=OrderLease.Claim(f);
                        if(lease==null){ReleaseAll();continue;}
                        job=f;source=best;requested=quantity;tripTonnes=dock.tonnes;wirelessDelivery=false;jobSweepOnly=sweepOnly;
                        cargoName=OrderLease.ObjectName(best);
                        targetName=OrderLease.ObjectName(f.destination);
                        taskLabel=OrderLease.ChoreTitle(f);
                        ticket=source.Reserve(DockConfig.ID,dock.GetComponent<KPrefabID>().InstanceID,quantity);
                        return true;
                    }
                }
                return false;
            }

            void Collect(int parentWorld) {
                Unreserve();
                if(!ValidJob() || !OrderLease.Eligible(source,job,jobSweepOnly) || dock.SourceCell(source)!=Cell){Abort();return;}
                float kg=OrderLease.Quantity(source,job,Math.Min(requested,OrderLease.Room(job.destination)));
                int to=Grid.PosToCell(job.destination);
                if(kg<=0f || !RouteTo(to,Mode.Deliver)){Abort();return;}
                int srcRank=SourcePriorityRank(source);
                int destMaxRank=DestMaxSourceRank(job.destination);
                Tag itemTag=source.KPrefabID!=null?source.KPrefabID.PrefabTag:Tag.Invalid;
                string itemName=OrderLease.ObjectName(source);
                bool wasSweep=jobSweepOnly;
                Vector3 srcPos=dock.Point(dock.SourceCell(source));
                var chunk=source.Take(kg);
                if(chunk==null || chunk.PrimaryElement==null || chunk.FetchTotalAmount<=0.0005f) {
                    if(chunk!=null && chunk.gameObject!=null && (chunk.storage==null || chunk.storage==dock.hold) && !dock.hold.items.Contains(chunk.gameObject))
                        dock.hold.Store(chunk.gameObject,true,false,false,false);
                    Abort();return;
                }
                float actual=chunk.FetchTotalAmount;
                cargoItem=chunk.gameObject;cargoTag=itemTag;cargoMass=actual;cargoMaxRank=destMaxRank;cargoName=itemName;
                TransferFx.SpawnNeutronGather(dock.index.id,srcPos,position);
                Feedback.PopCollect(dock.index.id,dock.transform,position,chunk.gameObject,itemTag,itemName,actual);
                var stored=dock.hold.Store(chunk.gameObject,true,false,false,false);
                if(stored!=null)cargoItem=stored;
                dock.RecordHoldIn(itemTag,srcRank,actual,wasSweep);
                dock.holdIdleTime=0f;
                source=null;
                dock.Debit(Balance.Gather(actual)*Balance.Rate(tripTonnes));
                // Grab additional nearby needed piles into shared hold with Blue-White pulsar beams!
                float remBudget=Math.Max(0f,tripTonnes*1000f-actual);
                if(remBudget>0.0005f) {
                    dock.GatherNearbyBatch(parentWorld,position,Cell,Balance.NeutronGatherRange,Balance.NeutronMaxGatherBatch,remBudget,tripTonnes,false);
                    dock.WakeOrbitingSatellites();
                }
            }

            void Deliver(int parentWorld) {
                if(cargoMass<=0.0005f || job==null || job.destination==null || Grid.PosToCell(job.destination)!=Cell){Abort();return;}
                Transform destTf=job.destination.transform;
                Vector3 destPos=dock.Point(Cell);
                string dName=targetName??OrderLease.ObjectName(job.destination);
                bool wasSweep=jobSweepOnly;
                int maxRank=DestMaxSourceRank(job.destination);
                float rateT=tripTonnes;
                var extracted=OrderLease.ExtractForDelivery(dock.hold,cargoItem,cargoTag,cargoMass,job);
                if(extracted==null){Abort();return;}
                float delivered=extracted.FetchTotalAmount;
                string iName=cargoName??OrderLease.ObjectName(extracted);
                Tag iTag=cargoTag.IsValid?cargoTag:(extracted.KPrefabID!=null?extracted.KPrefabID.PrefabTag:Tag.Invalid);
                GameObject itemRef=extracted.gameObject;
                string tLabel=taskLabel;
                if(!OrderLease.Deliver(job,lease,dock.hold,extracted,delivered,cargoMass)){Abort();return;}
                dock.RecordHoldOut(iTag,maxRank,delivered,wasSweep);
                // Wireless delivery charges travel + deliver only (Black Hole already paid bulk Gather).
                dock.Debit(Balance.Deliver()*Balance.Rate(rateT));
                TransferFx.SpawnNeutronDeliver(dock.index.id,position,destPos);
                Feedback.PopDeliver(dock.index.id,destTf,itemRef,iTag,iName,delivered,dName);
                dock.RecordCompletion(tLabel,iName,delivered,dName);
                dock.holdIdleTime=0f;
                ReleaseAll();
                // Simultaneous Blue-White pulsar multi-beam fan-out to up to 8 nearby buildings!
                dock.DeliverNearbyBatch(parentWorld,position,Cell,Balance.NeutronRange,Balance.NeutronMaxDeliverBatch,rateT,false);
                delay=0.05f;
            }

            internal void Sim200ms(float dt,int parentWorld,ref int dispatchBudget) {
                if(mode==Mode.Inactive)return;
                try {
                    if(dock.tonnes==0f) {
                        if(mode!=Mode.Orbit)ReleaseAll();
                        return;
                    }
                    if(lease!=null && (!dock.working || !ValidJob()))Abort();
                    if(mode==Mode.Inactive)return;
                    if(dock.waiting && lease!=null && !dock.operation.IsActive) {
                        stall+=dt;
                        if(stall>=5f)Abort();
                    } else stall=0f;
                    if(!dock.working || dock.waiting)return;
                    if(mode==Mode.Orbit) {
                        delay-=dt;
                        if(delay>0f || dispatchBudget<=0)return;
                        delay=0.55f;
                        if(dock.joules>=Balance.Total(0,0,dock.tonnes) && TryDispatch(parentWorld)) {
                            dispatchBudget--;
                        }
                        return;
                    }
                    if(goal<0 || waypoint<route.Count)return;
                    Vector3 targetPos=dock.Point(goal);
                    if((position-targetPos).sqrMagnitude>0.0025f)return;
                    if(mode==Mode.Collect)Collect(parentWorld);
                    else if(mode==Mode.Deliver)Deliver(parentWorld);
                    else if(mode==Mode.Empty) {
                        Transform tTf=empty!=null && empty.gameObject!=null?empty.gameObject.transform:null;
                        string bName=targetName??(tTf!=null?OrderLease.ObjectName(tTf):"");
                        if(OrderLease.Empty(empty,lease)) {
                            dock.Debit(Balance.Empty*Balance.Rate(tripTonnes));
                            Feedback.PopEmpty(dock.index.id,tTf,bName);
                            dock.RecordCompletion(Texts.Get("EMPTY"),bName,0f,"");
                        }
                        ReleaseAll();delay=0.05f;
                    }
                } catch(Exception ex) {
                    Debug.LogWarning("[SingularitySupplier] Neutron #" + (slot+1) + " recovered from error: " + ex.Message);
                    Abort();
                }
            }

            internal void Sim33ms(float dt,int activeCount) {
                if(mode==Mode.Inactive)return;
                previous=position;age=0f;
                if(dt<=0f)return;
                if(mode==Mode.Orbit) {
                    float roll=dock.view!=null?dock.view.CurrentRoll:0f;
                    Vector3 off=dock.OrbitSlotOffset(slot,activeCount,roll,out orbitTheta,out depthSign);
                    Vector3 target=dock.position+off;
                    float dx=target.x-position.x,dy=target.y-position.y;
                    float dist=Mathf.Sqrt(dx*dx+dy*dy);
                    if(dist>0.55f) {
                        float step=Mathf.Min(dist,Balance.NeutronSpeed*dt);
                        float nx=dx/dist*step,ny=dy/dist*step;
                        position=new Vector3(position.x+nx,position.y+ny,dock.home.z);
                        velX=nx/dt;velY=ny/dt;
                    } else {
                        float k=1f-Mathf.Exp(-14f*dt);
                        Vector3 next=new Vector3(position.x+dx*k,position.y+dy*k,dock.home.z);
                        velX=(next.x-position.x)/dt;velY=(next.y-position.y)/dt;
                        position=next;
                    }
                    return;
                }
                bool canMove=goal>=0 && !dock.tripped && dock.working && !dock.waiting;
                if(!canMove) {
                    float damp=Mathf.Exp(-14f*dt);
                    velX*=damp;velY*=damp;
                    return;
                }
                if(waypoint<route.Count) {
                    int targetCell=route[waypoint];
                    if(!dock.field.LineOpen(Cell,targetCell)) {
                        dock.field.Invalidate();
                        if(!RouteTo(goal,mode)){Abort();return;}
                    }
                }
                bool finalLeg=waypoint>=route.Count-1;
                Vector3 goalPos=dock.Point(goal);
                Vector3 to=waypoint<route.Count?dock.Point(route[waypoint]):goalPos;
                if(waypoint<route.Count && route[waypoint]==goal)to=goalPos;
                float ddx=to.x-position.x,ddy=to.y-position.y;
                float d=Mathf.Sqrt(ddx*ddx+ddy*ddy);
                if(!finalLeg && d<0.42f) {
                    waypoint++;
                    finalLeg=waypoint>=route.Count-1;
                    to=waypoint<route.Count?dock.Point(route[waypoint]):goalPos;
                    if(waypoint<route.Count && route[waypoint]==goal)to=goalPos;
                    ddx=to.x-position.x;ddy=to.y-position.y;
                    d=Mathf.Sqrt(ddx*ddx+ddy*ddy);
                }
                float desiredSpeed=Balance.NeutronSpeed;
                if(finalLeg) {
                    desiredSpeed=Mathf.Min(Balance.NeutronSpeed,Mathf.Sqrt(2f*Balance.NeutronBrake*d));
                    if(d<0.28f)desiredSpeed=Mathf.Max(desiredSpeed,d/dt);
                }
                float dvx=(d>1e-4f?ddx/d*desiredSpeed:0f)-velX;
                float dvy=(d>1e-4f?ddy/d*desiredSpeed:0f)-velY;
                float dvMag=Mathf.Sqrt(dvx*dvx+dvy*dvy);
                float maxDv=Balance.NeutronAccel*dt;
                if(dvMag>maxDv && dvMag>1e-5f) {
                    velX+=dvx/dvMag*maxDv;velY+=dvy/dvMag*maxDv;
                } else {
                    velX+=dvx;velY+=dvy;
                }
                double cost=Balance.Travel(1)*Balance.Rate(tripTonnes);
                float mx=velX*dt,my=velY*dt;
                float stepMag=Mathf.Sqrt(mx*mx+my*my);
                if(cost>0) {
                    float energyMax=(float)(dock.joules/cost);
                    if(stepMag>energyMax) {
                        float sc=stepMag>1e-5f?energyMax/stepMag:0f;
                        mx*=sc;my*=sc;stepMag=energyMax;
                        velX=mx/dt;velY=my/dt;
                    }
                }
                if(finalLeg && stepMag>=d) {
                    position=to;velX=0f;velY=0f;
                    if(waypoint<route.Count)waypoint=route.Count;
                } else {
                    position=new Vector3(position.x+mx,position.y+my,dock.home.z);
                    if(waypoint<route.Count && (position-to).sqrMagnitude<0.0025f)waypoint++;
                }
                dock.Debit(Vector3.Distance(previous,position)*cost);
            }

            internal void RenderEveryTick(float dt,bool paused,int activeCount) {
                if(mode==Mode.Inactive || view==null)return;
                if(!paused)age+=dt;
                Vector3 renderPos;
                bool tightlyOrbiting=false;
                if(mode==Mode.Orbit && dock.view!=null) {
                    float roll=dock.view.CurrentRoll;
                    Vector3 off=dock.OrbitSlotOffset(slot,activeCount,roll,out orbitTheta,out depthSign);
                    Vector3 hostSlot=dock.view.CurrentPos+off;
                    Vector3 interp=Vector3.Lerp(previous,position,Mathf.Clamp01(age*30f));
                    if((interp-hostSlot).sqrMagnitude<0.25f) {
                        renderPos=hostSlot;
                        tightlyOrbiting=true;
                    } else renderPos=interp;
                } else {
                    renderPos=Vector3.Lerp(previous,position,Mathf.Clamp01(age*30f));
                }
                int orderBase=dock.view!=null?dock.view.OrderBase:1;
                view.Render(renderPos,velX,velY,orbitTheta,depthSign,tightlyOrbiting,dt,paused,orderBase);
            }
        }
    }
}
