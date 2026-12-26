using System;
using System.Collections.Generic;
using UnityEngine;
using KSerialization;

namespace SingularitySupplier {
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed partial class SupplyDock : KMonoBehaviour,ISaveLoadable,ISim200ms,ISimEveryTick,IRenderEveryTick {
        const float IdleFlushSeconds=15f;
        const float HoverLoiterSeconds=1.2f;
        const float TaskArriveRadius=0.42f;
        const float HomeArriveRadius=0.05f;

        [Serialize] float watts=Balance.DefaultPower;
        [Serialize] float tonnes=Balance.DefaultTonnes;
        [Serialize] int neutrons=Balance.DefaultNeutrons;
        [Serialize] double joules;
        [Serialize] double unpaid;
        [Serialize] List<string> excluded=new List<string>();
        [Serialize] float savedX,savedY;
        [Serialize] bool launched;
        [Serialize] string cargoType;
        [Serialize] string savedCargoTag;
        [Serialize] float savedCargoKg;
        [Serialize] int cargoGoal=-1;
        [Serialize] float tripTonnes;
        [Serialize] bool mainDeliver;
        [Serialize] List<string> sweepKeys=new List<string>();
        [Serialize] List<float> sweepVals=new List<float>();
        [Serialize] List<string> rankKeys=new List<string>();
        [Serialize] List<int> rankBuckets=new List<int>();
        [Serialize] List<float> rankVals=new List<float>();

        enum Leg { Idle, Gather, Collect, Deliver, Empty, Return, Flush }
        Leg leg;
        Operational operation;
        EnergyConsumer consumer;
        Storage hold;
        KSelectable selectable;
        WorldIndex index;
        RouteField field;
        Flight view;
        Vector3 position,visPos,visVel,home;
        float velX,velY,steerAx;
        int homeCell,goal=-1,waypoint,routeRevision=-1,searchCursor,sourceCursor,neutronTurn;
        float delay,stall,loiter,holdIdleTime;
        bool working,restore,blocked,waiting,tripped,flushRequested,gatherSweep,mainWireless,jobSweepOnly,visInit;
        readonly List<int> route=new List<int>();
        FetchChore job;
        Chore empty;
        Pickupable source;
        OrderLease lease;
        int ticket=-1;
        float requested;
        GameObject cargoItem;
        Tag cargoTag;
        float cargoMass;
        string cargoName,targetName,taskLabel;
        string lastCompletedText;
        int completedCount,errorStreak;
        Guid statusHandle;
        bool closing,renderFailed;
        static int followRequest;
        internal bool Available {get{return !closing && index!=null && !tripped;}}
        internal bool MainDeliverEnabled {get{return mainDeliver;}}
        internal bool MainDeliversDirectly {get{return mainDeliver || appliedNeutrons<=0;}}
        internal bool FlushPending {get{return flushRequested;}}
        internal float HoldMass {get{return hold!=null?hold.MassStored():0f;}}

        static void Warn(string where,Exception ex) {
            Debug.LogWarning("[SingularitySupplier] "+where+": "+ex);
        }
        static void TryCleanup(string where,System.Action action) {
            try { action(); } catch(Exception ex) { Warn(where,ex); }
        }

        int Cell {get{return Grid.PosToCell(position);}}
        internal Vector3 VisualPos {get{return view!=null?view.CurrentPos:(visInit?visPos:position);}}
        // Analytic critically-damped 2D spring (exact, zero-overshoot, frame-rate independent).
        internal static void SmoothDamp2D(ref Vector3 current,ref Vector3 velocity,Vector3 target,float smoothTime,float dt) {
            if(dt<=0f)return;
            if((target-current).sqrMagnitude>64f) { current=target; velocity=Vector3.zero; return; }
            float omega=2f/Mathf.Max(0.008f,smoothTime);
            float x=omega*dt;
            float exp=1f/(1f+x+0.48f*x*x+0.235f*x*x*x);
            float dx=current.x-target.x,dy=current.y-target.y;
            float tx=(velocity.x+omega*dx)*dt,ty=(velocity.y+omega*dy)*dt;
            velocity.x=(velocity.x-omega*tx)*exp;
            velocity.y=(velocity.y-omega*ty)*exp;
            current.x=target.x+(dx+tx)*exp;
            current.y=target.y+(dy+ty)*exp;
            current.z=target.z;
        }
        internal float ConfiguredWatts {get{return watts;}}
        internal int ConfiguredNeutrons {get{return neutrons;}}
        internal int SourceCell(Pickupable p){return p.storage!=null?Grid.PosToCell(p.storage):p.GetCell();}
        internal Vector3 Point(int cell){return Grid.CellToPosCCC(cell,Grid.SceneLayer.FXFront);}
        internal bool Enabled(string name){return !excluded.Contains(name);}
        internal void Enable(string name,bool value) {
            if(value)excluded.Remove(name);
            else if(Enabled(name))excluded.Add(name);
            delay=0;
        }
        internal void ToggleMainDeliver() {
            if(closing)return;
            mainDeliver=!mainDeliver;
            delay=0;
            SupplyScreen.RefreshCopy(this);
        }
        internal void RequestFlushHold() {
            if(closing || hold==null || hold.items.Count==0)return;
            flushRequested=true;
            delay=0;
            SupplyScreen.RefreshCopy(this);
        }
        internal bool IsFollowing {
            get {
                return CameraController.Instance!=null && view!=null && view.FollowTransform!=null &&
                       CameraController.Instance.followTarget==view.FollowTransform;
            }
        }
        internal void ToggleFollowCamera() {
            try {
                var cam=CameraController.Instance;
                if(this==null || !Available || cam==null || view==null || view.FollowTransform==null ||
                   ClusterManager.Instance==null || ClusterManager.Instance.GetWorld(index.id)==null)return;
                int request=++followRequest;
                if(IsFollowing) {
                    cam.ClearFollowTarget();
                    if(Game.Instance!=null && Game.Instance.userMenu!=null)Game.Instance.userMenu.Refresh(gameObject);
                    SupplyScreen.RefreshCopy(this);
                    return;
                }
                Transform followTf=view.FollowTransform;
                // CameraController.SetFollowTarget/ClearFollowTarget require KMonoBehaviour on followTarget.
                if(followTf.GetComponent<KMonoBehaviour>()==null)return;
                Vector3 targetPos=view.CurrentPos;
                float zoom=Mathf.Clamp(cam.OrthographicSize,6f,14f);
                if(ClusterManager.Instance.activeWorldId!=index.id) {
                    cam.ActiveWorldStarWipe(index.id,targetPos,zoom,delegate{
                        try {
                            if(request!=followRequest || this==null || !Available || cam==null || cam!=CameraController.Instance ||
                               ClusterManager.Instance==null || ClusterManager.Instance.activeWorldId!=index.id ||
                               view==null || followTf==null || view.FollowTransform!=followTf || followTf.GetComponent<KMonoBehaviour>()==null)return;
                            if(!followTf.gameObject.activeSelf)followTf.gameObject.SetActive(true);
                            cam.SetFollowTarget(followTf);
                            if(Game.Instance!=null && Game.Instance.userMenu!=null)Game.Instance.userMenu.Refresh(gameObject);
                            SupplyScreen.RefreshCopy(this);
                        } catch(Exception ex) { Warn("Deferred camera follow",ex); }
                    });
                } else {
                    if(!followTf.gameObject.activeSelf)followTf.gameObject.SetActive(true);
                    cam.SetFollowTarget(followTf);
                }
                if(Game.Instance!=null && Game.Instance.userMenu!=null)Game.Instance.userMenu.Refresh(gameObject);
                SupplyScreen.RefreshCopy(this);
            } catch(Exception ex) {
                Debug.LogWarning("[SingularitySupplier] Camera follow failed safely: "+ex);
            }
        }
        void OnRefreshUserMenu(object data) {
            if(!Available || view==null || view.FollowTransform==null || Game.Instance==null || Game.Instance.userMenu==null)return;
            bool following=IsFollowing;
            Game.Instance.userMenu.AddButton(gameObject,new KIconButtonMenu.ButtonInfo(
                "action_follow_cam",
                Texts.Get(following?"FOLLOW_ON":"FOLLOW"),
                ToggleFollowCamera,
                global::Action.NumActions,
                null,null,null,
                Texts.Get("FOLLOW_TIP")),1f);
        }
        internal void RecordCompletion(string kind,string item,float kg,string dest) {
            completedCount++;
            if(kg>0f)
                lastCompletedText=string.Format("+{0} {1} → {2}",Feedback.FormatMass(kg),item,dest);
            else
                lastCompletedText=string.Format("{0} {1}",kind,item);
        }
        string DescribeMain() {
            if(leg==Leg.Gather)
                return string.Format("{0} {1} {2}",Texts.Get("GATHER"),cargoName??"",Feedback.FormatMass(requested));
            if(leg==Leg.Collect || leg==Leg.Deliver) {
                string act=Texts.Get(leg==Leg.Collect?"GET":(mainWireless?"WIRE_GIVE":"GIVE"));
                string mass=Feedback.FormatMass(leg==Leg.Deliver?cargoMass:requested);
                return string.Format("{0} {1} {2} → {3}",act,cargoName??"",mass,targetName??"");
            }
            if(leg==Leg.Empty) return string.Format("{0} {1}",Texts.Get("EMPTY"),targetName??"");
            if(leg==Leg.Flush) return Texts.Get("FLUSH");
            string state=tripped || tonnes==0 || !working?"OFF":waiting?"WAIT":blocked?"BLOCKED":
                leg==Leg.Return?"HOME":operation!=null && operation.IsActive?"CHARGE":"IDLE";
            return Texts.Get(state);
        }
        internal string ActiveTaskSummary {
            get {
                if(leg==Leg.Gather || leg==Leg.Collect || leg==Leg.Deliver || leg==Leg.Empty || leg==Leg.Flush)
                    return DescribeMain();
                if(satellites!=null) {
                    for(int i=0;i<satellites.Length;i++) {
                        string desc=satellites[i].Describe();
                        if(desc!=null)return desc;
                    }
                }
                return DescribeMain();
            }
        }
        internal string LastDoneSummary {
            get {
                if(completedCount<=0 || string.IsNullOrEmpty(lastCompletedText))
                    return Texts.Get("DONE_NONE");
                return string.Format("{0} ({1})",lastCompletedText,string.Format(Texts.Get("DONE_COUNT"),completedCount));
            }
        }
        internal string StatusLine {
            get {
                int busyNs=ActiveSatelliteCount();
                string baseLine=string.Format("{0}：{1}",Texts.Get("CUR_TASK"),ActiveTaskSummary);
                if(neutrons>0) {
                    string nsTag=busyNs>0
                        ? string.Format(Texts.Get("STARS_BUSY"),busyNs,neutrons)
                        : string.Format(Texts.Get("STARS_ORBIT"),neutrons);
                    return baseLine+" · "+nsTag;
                }
                return baseLine;
            }
        }
        internal string StatusTooltip {
            get {
                var sb=new System.Text.StringBuilder(192);
                sb.Append(Texts.Get("MAIN_UNIT")).Append("：").Append(DescribeMain());
                float stored=HoldMass;
                if(stored>0.0005f)
                    sb.Append(" (").Append(Texts.Get("HOLD_MASS")).Append(' ').Append(Feedback.FormatMass(stored)).Append(')');
                if(satellites!=null) {
                    for(int i=0;i<satellites.Length;i++) {
                        string d=satellites[i].Describe();
                        if(d!=null) sb.Append('\n').Append(d);
                    }
                }
                sb.Append('\n').Append(Texts.Get("LAST_DONE")).Append("：").Append(LastDoneSummary);
                return sb.ToString();
            }
        }
        void OnCopy(object data) {
            var go=data as GameObject;
            var src=go==null?null:go.GetComponent<SupplyDock>();
            if(src==null || src==this || closing || src.closing || src.excluded==null)return;
            excluded=new List<string>(src.excluded);
            tonnes=src.tonnes;watts=src.watts;neutrons=src.neutrons;mainDeliver=src.mainDeliver;delay=0;
            if(consumer!=null)consumer.BaseWattageRating=watts;
            syncPending=true;
            SupplyScreen.RefreshCopy(this);
        }

        bool AnyHoldItemNeeded(int parentWorld) {
            if(hold==null || hold.items.Count==0)return false;
            var orders=index.Orders(parentWorld);
            for(int i=0;i<orders.Count;i++) {
                var f=orders[i];
                bool sweepOnly;
                if(f==null || f.destination==hold || !OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                Tag t;GameObject g;float kg;string n;
                if(TryMatchInHold(f,tonnes*1000f,sweepOnly,out t,out g,out kg,out n))return true;
            }
            return false;
        }
        // Uses OrderLease.Eligible so a Storage Bin never counts its own or equal-priority contents as demand.
        float AggregateDemand(List<FetchChore> orders,Pickupable sample,bool sweepOnly) {
            float total=0f;
            for(int i=0;i<orders.Count;i++) {
                var other=orders[i];
                if(other==null || other.destination==hold)continue;
                bool otherSweep;
                if(!OrderLease.AllowsChore(other,Enabled,out otherSweep) || otherSweep!=sweepOnly)continue;
                if(!OrderLease.Ready(other,null) || !OrderLease.Eligible(sample,other,otherSweep))continue;
                float need=Math.Min(OrderLease.Room(other.destination),Math.Min(other.AmountWaitingToFetch(),other.originalAmount));
                if(need>0.0005f)total+=need;
            }
            return total;
        }

        // Shared multi-item gravitational/pulsar batch capture (one stop absorbs multiple nearby piles into hold).
        internal void GatherNearbyBatch(int parentWorld,Vector3 originPos,int originCell,float radius,int maxExtra,float remainingCapKg,float rateTonnes,bool isBlackHole) {
            if(flushRequested || hold==null || maxExtra<=0 || remainingCapKg<=0.0005f || hold.RemainingCapacity()<=0.0005f || joules<=0 || unpaid>0)return;
            var orders=index.Orders(parentWorld);
            if(orders.Count==0)return;
            float budgetKg=Math.Min(remainingCapKg,hold.RemainingCapacity());
            int captured=0;
            var groundDemandCache=new Dictionary<Tag,float>();
            int scanLimit=Math.Min(orders.Count,64);
            for(int n=0;n<scanLimit && captured<maxExtra;n++) {
                if(budgetKg<=0.0005f || hold.RemainingCapacity()<=0.0005f || joules<=0 || unpaid>0)return;
                var f=orders[n];
                bool sweepOnly;
                if(f==null || f.destination==hold || !OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                int destMaxRank=DestMaxSourceRank(f.destination);
                if(destMaxRank<0)continue;
                float fNeed=Math.Min(OrderLease.Room(f.destination),Math.Min(f.AmountWaitingToFetch(),f.originalAmount));
                int orderChecks=256;
                foreach(Tag tag in f.tags) {
                    var choices=index.Candidates(tag,f.criteria==FetchChore.MatchCriteria.MatchID,sweepOnly);
                    if(choices==null)continue;
                    for(int i=0;i<choices.Count && orderChecks>0;i++) {
                        orderChecks--;
                        var p=choices[i];
                        if(p==null || p.storage==hold || !OrderLease.Eligible(p,f,sweepOnly))continue;
                        int pCell=SourceCell(p);
                        if(!index.Open(pCell) || WorldIndex.CellDist(originCell,pCell)>radius)continue;
                        Tag pTag=p.KPrefabID.PrefabTag;
                        float totalDemand;
                        if(!sweepOnly && p.storage==null) {
                            if(!groundDemandCache.TryGetValue(pTag,out totalDemand)) {
                                totalDemand=AggregateDemand(orders,p,false);
                                groundDemandCache[pTag]=totalDemand;
                            }
                        } else {
                            totalDemand=AggregateDemand(orders,p,sweepOnly);
                        }
                        float deficit=totalDemand-FreeHoldMassForTag(pTag,sweepOnly,10);
                        if(destMaxRank<10) deficit=Math.Max(deficit,fNeed-FreeHoldMassForTag(pTag,sweepOnly,destMaxRank));
                        if(deficit<=0.0005f)continue;
                        if(!field.Reaches(originCell,pCell,index.Revision))continue;
                        float takeCap=Math.Min(budgetKg,Math.Min(deficit,hold.RemainingCapacity()));
                        float kg=OrderLease.ClampScoop(p,takeCap);
                        if(kg<=0.0005f)continue;
                        if(!OrderLease.GatherAllowed(f,Enabled,sweepOnly))break;
                        int srcRank=SourcePriorityRank(p);
                        Vector3 itemPos=Point(pCell);
                        string itemName=OrderLease.ObjectName(p);
                        var chunk=p.Take(kg);
                        if(chunk==null || chunk.PrimaryElement==null || chunk.FetchTotalAmount<=0.0005f) {
                            if(chunk!=null && chunk.gameObject!=null && (chunk.storage==null || chunk.storage==hold) && !hold.items.Contains(chunk.gameObject))
                                hold.Store(chunk.gameObject,true,false,false,false);
                            continue;
                        }
                        float actual=chunk.FetchTotalAmount;
                        hold.Store(chunk.gameObject,true,false,false,false);
                        RecordHoldIn(pTag,srcRank,actual,sweepOnly);
                        budgetKg-=actual;
                        captured++;
                        holdIdleTime=0f;
                        Debit(Balance.Gather(actual)*Balance.Rate(rateTonnes));
                        if(isBlackHole) TransferFx.SpawnBlackHoleGather(index.id,itemPos,originPos);
                        else TransferFx.SpawnNeutronGather(index.id,itemPos,originPos);
                        Feedback.PopCollect(index.id,transform,itemPos,chunk.gameObject,pTag,itemName,actual);
                        if(captured>=maxExtra || budgetKg<=0.0005f || hold.RemainingCapacity()<=0.0005f || joules<=0 || unpaid>0)return;
                    }
                    if(sweepOnly || orderChecks<=0)break;
                }
            }
        }

        // Shared multi-target simultaneous supply burst (Prism-style fan-out with distinct Black Hole / Neutron FX).
        internal void DeliverNearbyBatch(int parentWorld,Vector3 originPos,int originCell,float radius,int maxExtra,float rateTonnes,bool isBlackHole) {
            if(flushRequested || hold==null || hold.items.Count==0 || maxExtra<=0 || joules<=0 || unpaid>0)return;
            var orders=index.Orders(parentWorld);
            if(orders.Count==0)return;
            int deliveredCount=0;
            for(int i=0;i<orders.Count && deliveredCount<maxExtra;i++) {
                if(joules<=0 || unpaid>0 || hold.items.Count==0)break;
                var f=orders[i];
                if(f==null || f.destination==null || f.destination==hold)continue;
                bool sweepOnly;
                if(!OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                int destCell=Grid.PosToCell(f.destination);
                if(WorldIndex.CellDist(originCell,destCell)>radius)continue;
                Tag mTag;GameObject mGo;float mKg;string mName;
                if(!TryMatchInHold(f,tonnes*1000f,sweepOnly,out mTag,out mGo,out mKg,out mName))continue;
                if(!field.Reaches(originCell,destCell,index.Revision))continue;
                var gate2=OrderLease.Claim(f);
                if(gate2==null)continue;
                try {
                    if(!ReserveStock(batchClaim,mTag,mKg,f,sweepOnly))continue;
                    Transform destTf=f.destination.transform;
                    Vector3 destPos=Point(destCell);
                    string dName=OrderLease.ObjectName(f.destination);
                    string tLabel=OrderLease.ChoreTitle(f);
                    float delivered;GameObject itemRef;
                    if(!SendFromHold(f,gate2,batchClaim,mGo,mTag,mKg,sweepOnly,out itemRef,out delivered))continue;
                    Debit(Balance.Deliver()*Balance.Rate(rateTonnes));
                    if(isBlackHole) TransferFx.SpawnBlackHoleDeliver(index.id,originPos,destPos);
                    else TransferFx.SpawnNeutronDeliver(index.id,originPos,destPos);
                    Feedback.PopDeliver(index.id,destTf,itemRef,mTag,mName,delivered,dName);
                    RecordCompletion(tLabel,mName,delivered,dName);
                    holdIdleTime=0f;
                    deliveredCount++;
                } finally {
                    batchClaim.Release();
                    gate2.Taken=false;
                }
            }
        }

        void DumpUnreservedHold() {
            if(hold==null || hold.items.Count==0) {
                balances.Clear();SyncHoldLists();flushRequested=false;holdIdleTime=0f;
                return;
            }
            if(TotalReservedInHold()<=0.0005f) {
                for(int i=hold.items.Count-1;i>=0;i--) {
                    var obj=hold.items[i]; if(obj!=null)hold.Drop(obj,true);
                }
                balances.Clear();SyncHoldLists();flushRequested=false;holdIdleTime=0f;
                return;
            }
            var tagTotals=new Dictionary<Tag,float>();
            for(int i=0;i<hold.items.Count;i++) {
                var go=hold.items[i]; if(go==null)continue;
                var p=go.GetComponent<Pickupable>();
                if(p==null || p.KPrefabID==null || p.PrimaryElement==null)continue;
                Tag t=p.KPrefabID.PrefabTag;
                float cur;tagTotals.TryGetValue(t,out cur);
                tagTotals[t]=cur+p.FetchTotalAmount;
            }
            foreach(var kv in tagTotals) {
                float keep=ReservedForTag(kv.Key);
                float excess=kv.Value-keep;
                if(excess<=0.0005f)continue;
                if(keep<=0.0005f) {
                    for(int i=hold.items.Count-1;i>=0;i--) {
                        var go=hold.items[i]; if(go==null)continue;
                        var p=go.GetComponent<Pickupable>();
                        if(p!=null && p.KPrefabID!=null && p.KPrefabID.PrefabTag==kv.Key)hold.Drop(go,true);
                    }
                    balances.Remove(kv.Key);
                } else {
                    hold.DropSome(kv.Key,excess,false,false,Vector3.zero,true,false);
                    ClampTagStock(kv.Key);
                }
            }
            SyncHoldLists();
            if(hold.items.Count==0){flushRequested=false;holdIdleTime=0f;}
        }
        void StartFlush() {
            Release();
            if(AtHome()) {
                DumpUnreservedHold();
                cargoType=null;cargoGoal=-1;position=home;
            } else {
                RouteTo(homeCell,Leg.Flush);
            }
        }
        void FinishFlush() {
            if(!flushRequested && tonnes>0f && holdIdleTime<IdleFlushSeconds) {
                position=home;Release();
                return;
            }
            if(AtHome()) {
                DumpUnreservedHold();
                cargoType=null;cargoGoal=-1;position=home;Release();
            } else {
                RouteTo(homeCell,Leg.Flush);
            }
        }

        protected override void OnSpawn() {
            base.OnSpawn();
            try { InitializeDock(); }
            catch(Exception ex) { StopDock("Initialization",ex); }
        }
        void InitializeDock() {
            operation=GetComponent<Operational>(); consumer=GetComponent<EnergyConsumer>();
            hold=GetComponent<Storage>(); selectable=GetComponent<KSelectable>();
            if(excluded==null)excluded=new List<string>();
            neutrons=Mathf.Clamp(neutrons,0,Balance.MaxNeutrons);
            consumer.BaseWattageRating=watts;
            Subscribe((int)GameHashes.CopySettings,OnCopy);
            Subscribe((int)GameHashes.RefreshUserMenu,OnRefreshUserMenu);
            int origin=Grid.PosToCell(this);
            if(!Grid.IsValidCell(origin) || ClusterManager.Instance==null || GameScenePartitioner.Instance==null ||
               ClusterManager.Instance.GetWorld(Grid.WorldIdx[origin])==null)
                throw new InvalidOperationException("No world for supply dock");
            index=WorldIndex.Attach(Grid.WorldIdx[origin]);
            field=index.NewField();
            home=Point(origin)+new Vector3(0,1.501f,0);homeCell=Grid.PosToCell(home);
            position=new Vector3(savedX,savedY,home.z);
            if(!launched || !index.Open(Cell))position=home;
            visPos=position;visVel=Vector3.zero;visInit=true;
            LoadHoldLists();
            restore=true;delay=(GetInstanceID()&7)*0.063f;
            if(!OrderLease.Supported)throw new InvalidOperationException("Incompatible FetchChore callbacks");
            view=new Flight(index.id,position);
            InitSatellites();
            try {
                if(selectable!=null)
                    statusHandle=selectable.AddStatusItem(Feedback.TaskStatusItem,this);
            } catch(Exception ex){Debug.LogWarning("[SingularitySupplier] StatusItem skipped: "+ex.Message);}
        }
        protected override void OnCleanUp() {
            closing=true;working=false;
            try {
                TryCleanup("Unfollow",ClearCamera);
                if(selectable!=null && statusHandle!=Guid.Empty)
                    TryCleanup("Status removal",delegate {selectable.RemoveStatusItem(statusHandle);});
                Release();
                ReleaseSatellites();
                if(view!=null)TryCleanup("Sprite release",view.Release);
                if(index!=null)TryCleanup("World detach",index.Detach);
            } finally {
                view=null;index=null;field=null;satellites=null;
                base.OnCleanUp();
            }
        }
        void ClearCamera() {
            if(IsFollowing)CameraController.Instance.ClearFollowTarget();
        }
        void StopDock(string where,Exception ex) {
            tripped=true;working=false;
            Warn(where+" - dock paused until reload",ex);
            TryCleanup("Unfollow",ClearCamera);
            Release();
            ReleaseSatellites();
            if(operation!=null)TryCleanup("Stop charging",delegate {operation.SetActive(false);});
        }
        bool EnabledByBuilding() {
            foreach(var pair in operation.Flags)
                if(pair.Key!=EnergyConsumer.PoweredFlag && !pair.Value)return false;
            return true;
        }
        double ResumeReserve() {
            if(watts<=0f)return 0d;
            double flightReserve=Balance.Total(0,6,tonnes);
            double chargeWindow=watts*1.2;
            return Math.Min(Balance.Capacity*0.12,Math.Max(flightReserve,chargeWindow));
        }
        void UpdateEnergyState(float dt,bool ready) {
            if(dt>0f && operation.IsActive && consumer.IsPowered && consumer.IsConnected) {
                joules=Math.Min(Balance.Capacity,joules+consumer.WattsUsed*dt);
            }
            if(unpaid>0){
                double paid=Math.Min(joules,unpaid);joules-=paid;unpaid-=paid;
            }
            consumer.BaseWattageRating=watts;
            bool charging=ready && watts>0 && operation.IsOperational && joules<Balance.Capacity-0.01;
            if(operation.IsActive!=charging)operation.SetActive(charging);
            // Schmitt-trigger hysteresis prevents 5 Hz stop-start stutter when running near empty battery.
            if(unpaid>0 || joules<=0) waiting=true;
            else if(waiting) {
                double reserve=ResumeReserve();
                if(joules>=reserve || (!charging && joules>0)) waiting=false;
            }
        }
        internal void Debit(double amount) {
            double paid=Math.Min(joules,amount);joules-=paid;unpaid+=amount-paid;
        }
        void Unreserve() {
            int old=ticket;ticket=-1;
            if(old>=0 && source!=null) {
                try {source.Unreserve(DockConfig.ID,old);}
                catch(Exception ex) {Warn("Reservation release",ex);}
            }
        }
        void Release() {
            Unreserve();
            if(lease!=null)lease.Taken=false;
            lease=null;job=null;empty=null;source=null;requested=0;stall=0;
            goal=-1;route.Clear();waypoint=0;routeRevision=-1;leg=Leg.Idle;
            cargoItem=null;cargoTag=Tag.Invalid;cargoMass=0f;cargoClaim.Release();
            cargoType=null;cargoGoal=-1;savedCargoTag=null;savedCargoKg=0f;
            cargoName=null;targetName=null;taskLabel=null;
            gatherSweep=false;mainWireless=false;jobSweepOnly=false;
        }
        bool RouteTo(int cell,Leg next) {
            int start=Cell;
            if(!index.Open(start))start=homeCell;
            if(!field.BuildSmooth(start,cell,index.Revision,route)){blocked=true;return false;}
            blocked=false;goal=cell;waypoint=0;routeRevision=index.Revision;leg=next;loiter=0f;return true;
        }
        void Abort() {
            Release();
            delay=0.05f;
        }
        bool AtHome(){return (position-home).sqrMagnitude<=HomeArriveRadius*HomeArriveRadius;}
        void SaveDelivery() {
            cargoType=OrderLease.Kind(job);cargoGoal=goal;
            savedCargoTag=cargoTag.Name;savedCargoKg=cargoMass;
        }
        void Recover() {
            restore=false;holdIdleTime=0f;
            // Unidentified cargo in legacy saves returns to the normal dispatch pool.
            if(working && MainDeliversDirectly && hold.items.Count>0 && !string.IsNullOrEmpty(savedCargoTag) &&
               savedCargoKg>0.0005f && cargoType!=null) {
                foreach(var f in index.Orders(gameObject.GetMyParentWorldId())) {
                    bool sweepOnly;
                    if(!OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null) ||
                       OrderLease.Kind(f)!=cargoType || Grid.PosToCell(f.destination)!=cargoGoal)continue;
                    Tag tag;GameObject item;float kg;string name;
                    if(!TryMatchInHold(f,Math.Min(savedCargoKg,tonnes*1000f),sweepOnly,out tag,out item,out kg,out name) ||
                       tag.Name!=savedCargoTag || !RouteTo(cargoGoal,Leg.Deliver))continue;
                    lease=OrderLease.Claim(f);
                    if(lease!=null && ReserveStock(cargoClaim,tag,kg,f,sweepOnly)) {
                        job=f;jobSweepOnly=sweepOnly;mainWireless=true;
                        cargoItem=item;cargoTag=tag;cargoMass=kg;cargoName=name;
                        targetName=OrderLease.ObjectName(f.destination);taskLabel=OrderLease.ChoreTitle(f);
                        SaveDelivery();return;
                    }
                    break;
                }
            }
            Release();
        }

        // Bulk demand gathering: aggregate unmet demand across active enabled chores
        // so one Black Hole sweep feeds all 1-3 Neutron Stars wirelessly in parallel.
        bool DispatchGather(int parentWorld) {
            if(hold==null || hold.RemainingCapacity()<=0.0005f)return false;
            var orders=index.Orders(parentWorld);
            if(orders.Count==0)return false;
            int start=Cell,budget=4096;
            var groundDemandCache=new Dictionary<Tag,float>();
            int scanLimit=Math.Min(orders.Count,64);
            for(int n=0;n<scanLimit && budget>0;n++) {
                if(searchCursor>=orders.Count)searchCursor=0;
                var f=orders[searchCursor++];
                bool sweepOnly;
                if(f==null || f.destination==hold || !OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                int destMaxRank=DestMaxSourceRank(f.destination);
                if(destMaxRank<0)continue;
                int to=Grid.PosToCell(f.destination);
                if(!field.Reaches(start,to,index.Revision))continue;
                float fNeed=Math.Min(OrderLease.Room(f.destination),Math.Min(f.AmountWaitingToFetch(),f.originalAmount));
                Pickupable best=null;
                float bestCost=float.MaxValue,bestScoop=0f;
                int pick=-1;
                int orderBudget=Math.Min(budget,512);
                foreach(Tag tag in f.tags) {
                    var choices=index.Candidates(tag,f.criteria==FetchChore.MatchCriteria.MatchID,sweepOnly);
                    if(choices==null)continue;
                    int offset=choices.Count>orderBudget?sourceCursor:0;
                    for(int i=0;i<choices.Count && orderBudget>0;i++) {
                        var p=choices[(offset+i)%choices.Count];orderBudget--;budget--;
                        if(orderBudget==0)sourceCursor=(offset+i+1)%choices.Count;
                        if(p==null || !OrderLease.Eligible(p,f,sweepOnly))continue;
                        Tag pTag=p.KPrefabID.PrefabTag;
                        float totalDemand;
                        if(!sweepOnly && p.storage==null) {
                            if(!groundDemandCache.TryGetValue(pTag,out totalDemand)) {
                                totalDemand=AggregateDemand(orders,p,false);
                                groundDemandCache[pTag]=totalDemand;
                            }
                        } else {
                            totalDemand=AggregateDemand(orders,p,sweepOnly);
                        }
                        float deficit=totalDemand-FreeHoldMassForTag(pTag,sweepOnly,10);
                        if(destMaxRank<10) deficit=Math.Max(deficit,fNeed-FreeHoldMassForTag(pTag,sweepOnly,destMaxRank));
                        if(deficit<=0.0005f)continue;
                        int cell=SourceCell(p);
                        if(!index.Open(cell))continue;
                        float cap=Math.Min(tonnes*1000f,Math.Min(deficit,hold.RemainingCapacity()));
                        float scoop=OrderLease.ClampScoop(p,cap);
                        if(scoop<=0.0005f)continue;
                        float cost=WorldIndex.CellDist(start,cell)+WorldIndex.CellDist(to,cell)*0.25f;
                        if(cost>=bestCost || !field.Reaches(start,cell,index.Revision))continue;
                        best=p;pick=cell;bestScoop=scoop;bestCost=cost;
                    }
                    if(sweepOnly || orderBudget==0)break;
                }
                if(best!=null && RouteTo(pick,Leg.Gather)) {
                    source=best;requested=bestScoop;tripTonnes=tonnes;gatherSweep=sweepOnly;
                    job=f;
                    cargoTag=best.KPrefabID.PrefabTag;
                    cargoName=OrderLease.ObjectName(best);
                    taskLabel=Texts.Get("GATHER");targetName="";
                    ticket=source.Reserve(DockConfig.ID,GetComponent<KPrefabID>().InstanceID,bestScoop);
                    return true;
                }
            }
            return false;
        }
        bool DispatchEmpty(int parentWorld) {
            if(!Enabled(Db.Get().ChoreTypes.EmptyStorage.Id))return false;
            foreach(var c in index.EmptyOrders(parentWorld)) {
                if(!OrderLease.CanEmpty(c,null) || !RouteTo(Grid.PosToCell(c.gameObject),Leg.Empty))continue;
                lease=OrderLease.Claim(c);
                if(lease==null){Release();continue;}
                empty=c;tripTonnes=tonnes;
                taskLabel=OrderLease.ChoreTitle(c);
                targetName=OrderLease.ObjectName(c.gameObject.transform);
                return true;
            }
            return false;
        }
        bool DispatchDirect(int parentWorld) {
            if(DispatchEmpty(parentWorld))return true;
            var orders=index.Orders(parentWorld);
            if(orders.Count==0)return false;
            int start=Cell;
            // 1. Wireless delivery from existing hold stock first
            if(hold!=null && hold.items.Count>0) {
                int scanLimit=Math.Min(orders.Count,64);
                for(int n=0;n<scanLimit;n++) {
                    var f=orders[(searchCursor+n)%orders.Count];
                    bool sweepOnly;
                    if(f==null || f.destination==hold || !OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                    int to=Grid.PosToCell(f.destination);
                    if(!field.Reaches(start,to,index.Revision))continue;
                    Tag mTag;GameObject mGo;float mKg;string mName;
                    if(!TryMatchInHold(f,tonnes*1000f,sweepOnly,out mTag,out mGo,out mKg,out mName))continue;
                    if(!RouteTo(to,Leg.Deliver))continue;
                    lease=OrderLease.Claim(f);
                    if(lease==null){Release();continue;}
                    searchCursor=(searchCursor+n+1)%orders.Count;
                    if(!ReserveStock(cargoClaim,mTag,mKg,f,sweepOnly)){Release();continue;}
                    job=f;tripTonnes=tonnes;mainWireless=true;jobSweepOnly=sweepOnly;
                    cargoItem=mGo;cargoTag=mTag;cargoMass=mKg;cargoName=mName;
                    targetName=OrderLease.ObjectName(f.destination);
                    taskLabel=OrderLease.ChoreTitle(f);
                    SaveDelivery();
                    return true;
                }
            }
            // 2. Direct world Collect -> Deliver
            int budget=4096;
            for(int n=0;n<Math.Min(orders.Count,64) && budget>0;n++) {
                if(searchCursor>=orders.Count)searchCursor=0;
                var f=orders[searchCursor++];
                bool sweepOnly;
                if(f==null || f.destination==hold || !OrderLease.AllowsChore(f,Enabled,out sweepOnly) || !OrderLease.Ready(f,null))continue;
                int to=Grid.PosToCell(f.destination);
                if(!field.Reaches(start,to,index.Revision))continue;
                float limit=Math.Min(hold.RemainingCapacity(),Math.Min(tonnes*1000,OrderLease.Room(f.destination)));
                if(limit<=0)continue;
                Pickupable best=null;
                float bestCost=float.MaxValue,quantity=0;
                int pick=-1;
                int orderBudget=Math.Min(budget,512);
                foreach(Tag tag in f.tags) {
                    var choices=index.Candidates(tag,f.criteria==FetchChore.MatchCriteria.MatchID,sweepOnly);
                    if(choices==null)continue;
                    int offset=choices.Count>orderBudget?sourceCursor:0;
                    for(int i=0;i<choices.Count && orderBudget>0;i++) {
                        var p=choices[(offset+i)%choices.Count];orderBudget--;budget--;
                        if(orderBudget==0)sourceCursor=(offset+i+1)%choices.Count;
                        if(p==null || !OrderLease.Eligible(p,f,sweepOnly))continue;
                        int cell=SourceCell(p);
                        if(!index.Open(cell))continue;
                        float amount=OrderLease.Quantity(p,f,limit);
                        if(amount<=0)continue;
                        float cost=WorldIndex.CellDist(start,cell)+WorldIndex.CellDist(to,cell);
                        if(cost>=bestCost || !field.Reaches(start,cell,index.Revision))continue;
                        best=p;pick=cell;quantity=amount;bestCost=cost;
                    }
                    if(sweepOnly || orderBudget==0)break;
                }
                if(best!=null && RouteTo(pick,Leg.Collect)) {
                    lease=OrderLease.Claim(f);
                    if(lease==null){Release();continue;}
                    job=f;source=best;requested=quantity;tripTonnes=tonnes;jobSweepOnly=sweepOnly;
                    cargoName=OrderLease.ObjectName(best);
                    targetName=OrderLease.ObjectName(f.destination);
                    taskLabel=OrderLease.ChoreTitle(f);
                    ticket=source.Reserve(DockConfig.ID,GetComponent<KPrefabID>().InstanceID,quantity);
                    return true;
                }
            }
            return false;
        }
        bool ValidGather() {
            return !flushRequested && OrderLease.GatherAllowed(job,Enabled,gatherSweep) &&
                OrderLease.EligibleSource(source,gatherSweep,hold,ticket>=0) && SourceCell(source)==goal;
        }
        bool TryDispatchNext(int parentWorld) {
            if(!working || waiting || flushRequested || tonnes<=0f || joules<Balance.Total(0,0,tonnes))return false;
            return !MainDeliversDirectly ? DispatchGather(parentWorld) : DispatchDirect(parentWorld);
        }
        void Gather(int parentWorld) {
            int arrivedGoal=goal;
            Unreserve();
            if(!ValidGather() || !OrderLease.Eligible(source,job,gatherSweep) || hold==null || hold.RemainingCapacity()<=0.0005f){Abort();return;}
            var orders=index.Orders(parentWorld);
            Tag sTag=source.KPrefabID.PrefabTag;
            float totalNeed=AggregateDemand(orders,source,gatherSweep);
            float deficit=totalNeed-FreeHoldMassForTag(sTag,gatherSweep,10);
            int maxRank=DestMaxSourceRank(job.destination);
            float need=Math.Min(OrderLease.Room(job.destination),Math.Min(job.AmountWaitingToFetch(),job.originalAmount));
            if(maxRank<10) deficit=Math.Max(deficit,need-FreeHoldMassForTag(sTag,gatherSweep,maxRank));
            float remainingTrip=tripTonnes*1000f;
            float takenPrimary=0f;
            Vector3 fxOrigin=VisualPos;
            if(deficit>0.0005f) {
                float cap=Math.Min(Math.Min(requested,deficit),hold.RemainingCapacity());
                float kg=OrderLease.ClampScoop(source,cap);
                if(kg>0.0005f) {
                    int srcRank=SourcePriorityRank(source);
                    string itemName=OrderLease.ObjectName(source);
                    bool wasSweep=gatherSweep;
                    Vector3 srcPos=Point(SourceCell(source));
                    var chunk=source.Take(kg);
                    if(chunk!=null && chunk.PrimaryElement!=null && chunk.FetchTotalAmount>0.0005f) {
                        takenPrimary=chunk.FetchTotalAmount;
                        TransferFx.SpawnBlackHoleGather(index.id,srcPos,fxOrigin);
                        Feedback.PopCollect(index.id,transform,srcPos,chunk.gameObject,sTag,itemName,takenPrimary);
                        hold.Store(chunk.gameObject,true,false,false,false);
                        RecordHoldIn(sTag,srcRank,takenPrimary,wasSweep);
                        Debit(Balance.Gather(takenPrimary)*Balance.Rate(tripTonnes));
                        holdIdleTime=0f;
                    } else if(chunk!=null && chunk.gameObject!=null && (chunk.storage==null || chunk.storage==hold) && !hold.items.Contains(chunk.gameObject)) {
                        hold.Store(chunk.gameObject,true,false,false,false);
                    }
                }
            }
            // Gravitational multi-item siphon sweep: absorb additional nearby needed piles in one stop!
            float remBudget=Math.Max(0f,remainingTrip-takenPrimary);
            GatherNearbyBatch(parentWorld,fxOrigin,arrivedGoal>=0?arrivedGoal:Cell,Balance.BlackHoleRange,Balance.BlackHoleMaxGatherBatch,remBudget,tripTonnes,true);
            Release();
            WakeOrbitingSatellites();
            // Seamless fly-by chaining: immediately pick next target while preserving orbital momentum!
            if(!TryDispatchNext(parentWorld)) {
                loiter=HoverLoiterSeconds;
                delay=0.20f;
            }
        }
        void Collect(int parentWorld) {
            int arrivedGoal=goal;
            Unreserve();
            if(hold==null || hold.RemainingCapacity()<=0.0005f || !ValidJob() || !OrderLease.Eligible(source,job,jobSweepOnly) || SourceCell(source)!=arrivedGoal ||
               (position-Point(arrivedGoal)).sqrMagnitude>0.55f*0.55f){Abort();return;}
            float kg=OrderLease.Quantity(source,job,Math.Min(hold.RemainingCapacity(),Math.Min(requested,OrderLease.Room(job.destination))));
            int to=Grid.PosToCell(job.destination);
            if(kg<=0 || !RouteTo(to,Leg.Deliver)){Abort();return;}
            int srcRank=SourcePriorityRank(source);
            Tag itemTag=source.KPrefabID!=null?source.KPrefabID.PrefabTag:Tag.Invalid;
            string itemName=OrderLease.ObjectName(source);
            bool wasSweep=jobSweepOnly;
            Vector3 srcPos=Point(SourceCell(source));
            Vector3 fxOrigin=VisualPos;
            var chunk=source.Take(kg);
            if(chunk==null || chunk.PrimaryElement==null || chunk.FetchTotalAmount<=0.0005f) {
                if(chunk!=null && chunk.gameObject!=null && (chunk.storage==null || chunk.storage==hold) && !hold.items.Contains(chunk.gameObject))
                    hold.Store(chunk.gameObject,true,false,false,false);
                Abort();return;
            }
            float actual=chunk.FetchTotalAmount;
            cargoItem=chunk.gameObject;cargoTag=itemTag;cargoMass=actual;cargoName=itemName;
            TransferFx.SpawnBlackHoleGather(index.id,srcPos,fxOrigin);
            Feedback.PopCollect(index.id,transform,srcPos,chunk.gameObject,itemTag,itemName,actual);
            var stored=hold.Store(chunk.gameObject,true,false,false,false);
            if(stored!=null)cargoItem=stored;
            RecordHoldIn(itemTag,srcRank,actual,wasSweep);
            holdIdleTime=0f;
            source=null;
            Debit(Balance.Gather(actual)*Balance.Rate(tripTonnes));
            if(!ReserveStock(cargoClaim,itemTag,actual,job,wasSweep)){Abort();return;}
            SaveDelivery();
            // Also siphon additional nearby needed materials into hold while here!
            float remBudget=Math.Max(0f,tripTonnes*1000f-actual);
            if(remBudget>0.0005f) {
                GatherNearbyBatch(parentWorld,fxOrigin,arrivedGoal>=0?arrivedGoal:Cell,Balance.BlackHoleRange,Balance.BlackHoleMaxGatherBatch,remBudget,tripTonnes,true);
                WakeOrbitingSatellites();
            }
        }
        void Deliver(int parentWorld) {
            int arrivedGoal=goal;
            if(cargoMass<=0.0005f || job==null || job.destination==null || Grid.PosToCell(job.destination)!=arrivedGoal ||
               (position-Point(arrivedGoal)).sqrMagnitude>0.55f*0.55f){Abort();return;}
            Transform destTf=job.destination.transform;
            Vector3 destPos=Point(arrivedGoal);
            Vector3 fxOrigin=VisualPos;
            string dName=targetName??OrderLease.ObjectName(job.destination);
            float rateT=tripTonnes;
            float delivered;GameObject itemRef;
            string iName=cargoName,tLabel=taskLabel;
            Tag iTag=cargoTag;
            if(!SendFromHold(job,lease,cargoClaim,cargoItem,cargoTag,cargoMass,jobSweepOnly,out itemRef,out delivered)){Abort();return;}
            Debit(Balance.Deliver()*Balance.Rate(rateT));
            TransferFx.SpawnBlackHoleDeliver(index.id,fxOrigin,destPos);
            Feedback.PopDeliver(index.id,destTf,itemRef,iTag,iName,delivered,dName);
            RecordCompletion(tLabel,iName,delivered,dName);
            holdIdleTime=0f;
            cargoType=null;cargoGoal=-1;
            Release();
            // Simultaneous Black Hole gravitational multi-supply burst to nearby buildings!
            DeliverNearbyBatch(parentWorld,fxOrigin,arrivedGoal>=0?arrivedGoal:Cell,Balance.BlackHoleRange,Balance.BlackHoleMaxDeliverBatch,rateT,true);
            if(!TryDispatchNext(parentWorld)) {
                loiter=HoverLoiterSeconds;
                delay=0.20f;
            }
        }
        bool ValidJob() {
            if(leg==Leg.Empty)return OrderLease.CanEmpty(empty,lease) && Enabled(empty.choreType.Id) &&
                Grid.PosToCell(empty.gameObject)==goal;
            return OrderLease.StillAllowed(job,Enabled,jobSweepOnly) && OrderLease.Ready(job,lease) &&
                (leg!=Leg.Deliver || (AllowedDelivery(cargoClaim,job,jobSweepOnly) && Grid.PosToCell(job.destination)==goal)) &&
                (leg!=Leg.Collect || (source!=null && OrderLease.EligibleSource(source,jobSweepOnly,hold,ticket>=0) && SourceCell(source)==goal));
        }
        void CompleteArrival(int parentWorld) {
            if(leg==Leg.Gather)Gather(parentWorld);
            else if(leg==Leg.Collect)Collect(parentWorld);
            else if(leg==Leg.Deliver)Deliver(parentWorld);
            else if(leg==Leg.Empty) {
                Transform tTf=empty!=null && empty.gameObject!=null?empty.gameObject.transform:null;
                string bName=targetName??(tTf!=null?OrderLease.ObjectName(tTf):"");
                if(ValidJob() && OrderLease.Empty(empty,lease)) {
                    Debit(Balance.Empty*Balance.Rate(tripTonnes));
                    Feedback.PopEmpty(index.id,tTf,bName);
                    RecordCompletion(Texts.Get("EMPTY"),bName,0f,"");
                }
                Release();
                if(!TryDispatchNext(parentWorld)) { loiter=HoverLoiterSeconds; delay=0.20f; }
            }
            else if(leg==Leg.Return) { position=home; Release(); }
            else if(leg==Leg.Flush) FinishFlush();
        }
        public void Sim200ms(float dt) {
            if(!Available)return;
            try {
                if(syncPending)SyncSatellites();
                bool ready=EnabledByBuilding();
                UpdateEnergyState(0f,ready);
                working=ready && tonnes>0 && OrderLease.Supported;
                if(restore)Recover();
                int parentWorld=gameObject.GetMyParentWorldId();

                // Tick orbiting neutron-star fleet FIRST with fair round-robin rotation
                // so all 1-3 satellites launch in parallel on wireless hold stock before main scans deficit.
                if(satellites!=null) {
                    int n=satellites.Length;
                    int startIdx=n>0?(neutronTurn++)%n:0;
                    int dispatchBudget=Balance.MaxNeutrons;
                    for(int i=0;i<n;i++)
                        satellites[(startIdx+i)%n].Sim200ms(dt,parentWorld,ref dispatchBudget);
                }

                if(leg==Leg.Gather) {
                    if(!working || flushRequested || !ValidGather()) {
                        Abort();
                        TryDispatchNext(parentWorld);
                    }
                } else if(lease!=null && (!working || !ValidJob())) {
                    Abort();
                    TryDispatchNext(parentWorld);
                }

                if(ready && tonnes==0) {
                    if(leg!=Leg.Flush && (!AtHome() || (hold!=null && hold.items.Count>0)))
                        StartFlush();
                    if(leg==Leg.Flush) {
                        working=true;waiting=false;
                        if(waypoint>=route.Count && AtHome())FinishFlush();
                    }
                    errorStreak=0;
                    return;
                }

                if(waiting && (lease!=null || leg==Leg.Gather) && !operation.IsActive){
                    stall+=dt;
                    if(stall>=5)Abort();
                } else stall=0;

                if(hold!=null && hold.items.Count>0) {
                    bool busyOrNeeded=TotalReservedInHold()>0.0005f || leg==Leg.Gather || leg==Leg.Collect ||
                        leg==Leg.Deliver || (working && AnyHoldItemNeeded(parentWorld));
                    if(busyOrNeeded) holdIdleTime=0f;
                    else holdIdleTime+=dt;
                } else {
                    holdIdleTime=0f;
                    flushRequested=false;
                }

                if(working && !waiting) {
                    if(leg==Leg.Idle || leg==Leg.Return) {
                        bool shouldFlush=flushRequested || (hold!=null && hold.items.Count>0 && holdIdleTime>=IdleFlushSeconds);
                        if(shouldFlush) {
                            StartFlush();
                        } else {
                            delay-=dt;
                            if(delay<=0f) {
                                delay=0.45f;
                                if(TryDispatchNext(parentWorld)) { loiter=0f; }
                            }
                            if(leg==Leg.Idle) {
                                if(AtHome()) {
                                    position=home;loiter=0f;
                                } else {
                                    loiter-=dt;
                                    if(loiter<=0f)RouteTo(homeCell,Leg.Return);
                                }
                            }
                        }
                    }
                }
                errorStreak=0;
            } catch(Exception ex) {
                errorStreak++;
                if(errorStreak>=5) { StopDock("Repeated simulation failures",ex);return; }
                Warn("Simulation retry #"+errorStreak,ex);
                try {Abort();} catch(Exception recovery){StopDock("Recovery failed",recovery);}
            }
        }
        Vector3 GoalPosition(){return (leg==Leg.Return || leg==Leg.Flush)?home:Point(goal);}
        public void SimEveryTick(float dt) {
            if(!Available)return;
            try {
                bool ready=EnabledByBuilding();
                UpdateEnergyState(dt,ready);
                Move(dt);
            } catch(Exception ex){StopDock("Movement",ex);}
        }
        // Wall-safe projection keeps inertial cornering arcs from clipping into natural solid tiles.
        Vector3 ClampOpenStep(Vector3 cur,Vector3 next,Vector3 fallback) {
            int nc=Grid.PosToCell(next);
            if(index.Open(nc))return next;
            Vector3 sx=new Vector3(next.x,cur.y,cur.z);
            if(index.Open(Grid.PosToCell(sx)))return sx;
            Vector3 sy=new Vector3(cur.x,next.y,cur.z);
            if(index.Open(Grid.PosToCell(sy)))return sy;
            Vector3 toWp=fallback-cur;
            float d=Mathf.Sqrt(toWp.x*toWp.x+toWp.y*toWp.y);
            if(d>1e-4f) {
                float s=Mathf.Min(d,Mathf.Sqrt((next.x-cur.x)*(next.x-cur.x)+(next.y-cur.y)*(next.y-cur.y)));
                Vector3 pulled=new Vector3(cur.x+toWp.x/d*s,cur.y+toWp.y/d*s,cur.z);
                if(index.Open(Grid.PosToCell(pulled)))return pulled;
            }
            return cur;
        }
        void Move(float dt) {
            if(dt<=0f)return;
            bool freeZeroReturn=(leg==Leg.Flush || leg==Leg.Return) && tonnes==0f;
            bool canMove=working && goal>=0 && !tripped && !(waiting && !freeZeroReturn);
            if(!canMove) {
                float prevVx=velX;
                float damp=Mathf.Exp(-6.5f*dt);
                velX*=damp; velY*=damp;
                if(Mathf.Abs(velX)<0.02f)velX=0f;
                if(Mathf.Abs(velY)<0.02f)velY=0f;
                steerAx=Mathf.Clamp((velX-prevVx)/dt,-Balance.Accel,Balance.Accel);
            } else {
                // Only re-verify path when terrain actually changed (index.Revision) or somehow on closed cell.
                if(waypoint<route.Count && (index.Revision!=routeRevision || !index.Open(Cell))) {
                    if(!field.PathOpen(Cell,route,waypoint)) {
                        if(!RouteTo(goal,leg)) { Abort(); goto TickSatellites; }
                    } else {
                        routeRevision=index.Revision;
                    }
                }
                // Pure-Pursuit waypoint advancement: smoothly transition around corners when clear.
                while(waypoint<route.Count-1) {
                    Vector3 wpPos=Point(route[waypoint]);
                    float wdx=wpPos.x-position.x,wdy=wpPos.y-position.y;
                    float wd2=wdx*wdx+wdy*wdy;
                    if(wd2<0.62f*0.62f && field.LineOpen(Cell,route[waypoint+1])) { waypoint++; continue; }
                    break;
                }
                bool finalLeg=waypoint>=route.Count-1;
                Vector3 goalPos=GoalPosition();
                Vector3 to=finalLeg?goalPos:Point(route[waypoint]);
                float dx=to.x-position.x,dy=to.y-position.y;
                float dist=Mathf.Sqrt(dx*dx+dy*dy);

                bool isTaskLeg=(leg==Leg.Gather || leg==Leg.Collect || leg==Leg.Deliver || leg==Leg.Empty);
                float arriveR=isTaskLeg?TaskArriveRadius:HomeArriveRadius;

                // Pure-Pursuit carrot lookahead into next segment for silky circular corner arcs.
                Vector3 steerTarget=to;
                float cornerCap=Balance.Speed;
                if(!finalLeg && waypoint+1<route.Count) {
                    Vector3 nextPos=Point(route[waypoint+1]);
                    float n1x=dx,n1y=dy;
                    float n2x=nextPos.x-to.x,n2y=nextPos.y-to.y;
                    float l2=Mathf.Sqrt(n2x*n2x+n2y*n2y);
                    if(dist>1e-4f && l2>1e-4f) {
                        float cosT=Mathf.Clamp((n1x*n2x+n1y*n2y)/(dist*l2),-1f,1f);
                        // Gentle cornering speed modulation instead of stopping at waypoints.
                        cornerCap=Balance.Speed*Mathf.Lerp(0.45f,1.0f,(cosT+1f)*0.5f);
                        if(dist<1.1f && field.LineOpen(Cell,route[waypoint+1])) {
                            float lead=Mathf.Min(l2,1.1f-dist);
                            steerTarget=new Vector3(to.x+n2x/l2*lead,to.y+n2y/l2*lead,home.z);
                        }
                    }
                }
                float sdx=steerTarget.x-position.x,sdy=steerTarget.y-position.y;
                float sdist=Mathf.Sqrt(sdx*sdx+sdy*sdy);

                // Smooth C1 monotonic deceleration (NO speed jump at dist < 0.25!).
                float desiredSpeed=cornerCap;
                if(finalLeg) {
                    if(isTaskLeg) {
                        // Glide smoothly into gravitational capture radius while keeping orbital flow for chaining.
                        desiredSpeed=Mathf.Min(Balance.Speed,Mathf.Max(2.6f,Mathf.Sqrt(2f*Balance.Brake*dist)));
                    } else {
                        // Silky docking deceleration to gentle hover at cradle.
                        desiredSpeed=Mathf.Min(Balance.Speed,Mathf.Min(Mathf.Sqrt(2f*Balance.Brake*dist),dist*6.0f));
                    }
                }
                float desiredVx=sdist>1e-4f?sdx/sdist*desiredSpeed:0f;
                float desiredVy=sdist>1e-4f?sdy/sdist*desiredSpeed:0f;
                float dvx=desiredVx-velX,dvy=desiredVy-velY;
                float dvMag=Mathf.Sqrt(dvx*dvx+dvy*dvy);
                float maxDv=Balance.Accel*dt;
                float appliedDvx,appliedDvy;
                if(dvMag>maxDv && dvMag>1e-5f) {
                    appliedDvx=dvx/dvMag*maxDv; appliedDvy=dvy/dvMag*maxDv;
                } else {
                    appliedDvx=dvx; appliedDvy=dvy;
                }
                velX+=appliedDvx; velY+=appliedDvy;
                steerAx=Mathf.Clamp(appliedDvx/dt,-Balance.Accel,Balance.Accel);

                Vector3 prevPos=position;
                Vector3 nextPos2=new Vector3(position.x+velX*dt,position.y+velY*dt,home.z);
                float stepDist=Vector3.Distance(prevPos,nextPos2);
                bool arrived=false;
                if(finalLeg && (dist<=arriveR || (stepDist>=dist && !isTaskLeg))) {
                    if(!isTaskLeg) {
                        position=goalPos;
                        velX*=0.35f; velY*=0.35f;
                    } else {
                        position=ClampOpenStep(prevPos,nextPos2,to);
                    }
                    waypoint=route.Count;
                    arrived=true;
                } else {
                    position=ClampOpenStep(prevPos,nextPos2,to);
                    if((position-prevPos).sqrMagnitude<1e-8f && stepDist>0.005f) {
                        if(!RouteTo(goal,leg)) { Abort(); goto TickSatellites; }
                    } else if(finalLeg && (position-goalPos).sqrMagnitude<=arriveR*arriveR) {
                        waypoint=route.Count;
                        arrived=true;
                    }
                }
                float traveled=Vector3.Distance(prevPos,position);
                float factor=(leg==Leg.Return || leg==Leg.Flush)?tonnes:tripTonnes;
                double cost=Balance.Travel(1)*Balance.Rate(factor);
                if(traveled>0f && cost>0d && !freeZeroReturn) Debit(traveled*cost);
                launched=true;savedX=position.x;savedY=position.y;
                if(arrived) {
                    CompleteArrival(gameObject.GetMyParentWorldId());
                }
            }
            TickSatellites:
            if(satellites!=null && !tripped) {
                int activeCount=Math.Max(1,appliedNeutrons);
                int parentWorld=gameObject.GetMyParentWorldId();
                for(int i=0;i<satellites.Length;i++) satellites[i].SimEveryTick(dt,activeCount,parentWorld);
            }
        }
        public void RenderEveryTick(float dt) {
            if(view==null || closing || renderFailed)return;
            try {RenderFlight(dt);}
            catch(Exception ex) {
                renderFailed=true;
                TryCleanup("Unfollow",ClearCamera);
                Warn("Rendering paused until reload",ex);
            }
        }
        void RenderFlight(float dt) {
            bool paused=SpeedControlScreen.Instance!=null && SpeedControlScreen.Instance.IsPaused;
            if(!visInit){visPos=position;visVel=Vector3.zero;visInit=true;}
            float uDt=paused?0f:Mathf.Min(Time.unscaledDeltaTime,0.05f);
            if(!paused) {
                orbitPhase=(orbitPhase+dt*Balance.OrbitOmega)%(2f*Mathf.PI);
                // Real-time critically-damped visual follower eliminates 1x/2x/3x sim-to-frame step aliasing.
                SmoothDamp2D(ref visPos,ref visVel,position,0.042f,uDt);
            }
            view.Render(visPos,velX,velY,steerAx,dt,paused);
            if(satellites!=null) {
                int activeCount=Math.Max(1,appliedNeutrons);
                for(int i=0;i<satellites.Length;i++) satellites[i].RenderEveryTick(dt,uDt,paused,activeCount);
            }
        }
    }
}
