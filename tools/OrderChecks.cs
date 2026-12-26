// Offline doubles for Orders.cs only. No Unity runtime, no game writes.
// Mirrors native StandardChoreBase.End (skips onEnd when driver == null),
// FetchOrder2._UnfetchedAmount accounting, SingleEntityReceptacle status callbacks,
// non-onBegin chores (SuitLocker/BottleEmptier), and stale storage pointer after Remove.
using System;
using System.Collections.Generic;
using System.Reflection;
using SingularitySupplier;
using UnityEngine;
#pragma warning disable 0649
namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type t,string n){return t.GetField(n);}
        public static MethodInfo Method(Type t,string n,Type[] p){return t.GetMethod(n,p);}
    }
}
namespace UnityEngine {
    class GameObject {
        public static int ComponentLookups;
        public Pickupable p;
        public Automatable control;
        public SolidConduitInbox loader;
        public T GetComponent<T>() where T:class {ComponentLookups++;return p as T ?? control as T ?? loader as T;}
    }
    class Component {
        public string name;
        public GameObject gameObject=new GameObject();
        public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
    }
}
class Tag {
    public string Name;
    public Tag(){}
    public Tag(string name){Name=name;IsValid=true;}
    public static readonly Tag Invalid=new Tag();
    public override bool Equals(object other){return ReferenceEquals(this,other) || (Name!=null && other is Tag && ((Tag)other).Name==Name);}
    public override int GetHashCode(){return Name!=null?Name.GetHashCode():base.GetHashCode();}
    public static bool operator==(Tag a,Tag b){return object.Equals(a,b);}
    public static bool operator!=(Tag a,Tag b){return !object.Equals(a,b);}
    public bool IsValid;
    public string ProperName(){return "";}
}
static class GameTags {
    public static Tag Garbage=new Tag{IsValid=true},Stored=new Tag{IsValid=true},StoredPrivate=new Tag{IsValid=true},
        Creature=new Tag{IsValid=true},BaseMinion=new Tag{IsValid=true},MarkedForMove=new Tag{IsValid=true};
    public static class Creatures {public static Tag ReservedByCreature=new Tag{IsValid=true};}
}
class ChoreType {public string Id,Name;}
class Db {
    static readonly Db inst=new Db();
    public ChoreType BuildFetch=new ChoreType{Id="BuildFetch",Name="BuildFetch"};
    public ChoreType FetchCritical,RepairFetch,MachineFetch,ResearchFetch,FarmFetch,FabricateFetch,CookFetch,
        PowerFetch,RanchingFetch,FoodFetch,DoctorFetch,EquipmentFetch;
    public ChoreType StorageFetch=new ChoreType{Id="StorageFetch",Name="StorageFetch"};
    public ChoreType Fetch=new ChoreType{Id="Fetch",Name="Fetch"};
    public ChoreType EmptyStorage=new ChoreType{Id="EmptyStorage",Name="EmptyStorage"};
    public ChoreType Transport=new ChoreType{Id="Transport",Name="Transport"};
    public Db ChoreTypes {get{return this;}}
    public static Db Get(){return inst;}
}
class GlobalChoreProvider {}
class Automatable {
    public bool automationOnly=true;
    public bool GetAutomationOnly(){return automationOnly;}
    public bool AllowedByAutomation(bool is_transfer_arm){return !automationOnly || is_transfer_arm;}
}
class Chore:Component {
    public class Precondition {
        public struct Context {}
        public delegate bool Check(ref Context c,object o);
        public string id,description;
        public bool canExecuteOnAnyThread;
        public int sortOrder;
        public Check fn;
    }
    public class Entry {public Precondition condition;public object data;}
    readonly List<Entry> entries=new List<Entry>();
    public List<Entry> GetPreconditions(){return entries;}
    public void AddPrecondition(Precondition p,object o){entries.Add(new Entry{condition=p,data=o});}
    public bool isNull,isComplete;
    public ChoreType choreType=Db.Get().BuildFetch;
    public object provider=new GlobalChoreProvider(),driver,overrideTarget,target;
    public bool IsValid(){if(gameObject==null)throw new Exception("Invalid target");return true;}
    public virtual void Cancel(string reason){provider=null;}
}
class StandardChoreBase:Chore {
    public Action<Chore> onBegin;
    public Action<Chore> onEnd;
    public Action<Chore> onComplete;
    public int successes;
    public override void Cancel(string reason) {
        if(provider==null)return;
        provider=null;
        // Native StandardChoreBase.End returns immediately when driver == null (does NOT invoke onEnd!).
        if(driver!=null && onEnd!=null)onEnd(this);
    }
    public void Succeed(string reason){
        if(provider==null)throw new Exception("Stale success");
        provider=null;
        successes++;isComplete=true;
        if(onComplete!=null)onComplete(this);
    }
}
class FetchChore:StandardChoreBase {
    public enum MatchCriteria { MatchID, MatchTag }
    public MatchCriteria criteria;
    public static Tag material=new Tag("Granite");
    public HashSet<Tag> tags=new HashSet<Tag>{material};
    public Tag requiredTag=new Tag(),tagsFirst;
    public Tag[] forbiddenTags=new Tag[0];
    public Automatable automatable;
    public object fetcher;
    public Storage destination=new Storage();
    public float originalAmount=400,amount=400;
    public Pickupable fetchTarget;
    public float AmountWaitingToFetch(){return fetcher==null?originalAmount:amount;}
}
class ChorePreconditions {
    public static ChorePreconditions instance=new ChorePreconditions();
    public Chore.Precondition IsOperational,IsFunctional;
    public Chore.Precondition IsAllowedByAutomation=new Chore.Precondition{id="IsAllowedByAutomation"};
    public Chore.Precondition HasSkillPerk=new Chore.Precondition{id="HasSkillPerk"};
}
class Operational {public bool IsOperational,IsFunctional;}
class Deconstructable {public bool IsMarkedForDeconstruction(){return false;}}
class BuildingEnabledButton {public bool IsEnabled,WaitingForDisable;}
class Workable {
    public object worker;
    public int completed;
    public void CompleteWork(object w){completed++;}
}
class DropAllWorkable:Workable {}
class DropToUserCapacity:Workable {}
class Dumpable:Workable {}
class SolidConduitInbox {}
class Equippable {public bool isEquipped;}
class KSelectable {public string GetName(){return "";}}
class KPrefabID {
    public Tag PrefabTag=FetchChore.material;
    public bool marked;
    public bool HasTag(Tag t){return t==PrefabTag || (marked && t==GameTags.Garbage);}
}
class FetchableMonitor {
    public class Instance {public Instance sm,forceUnfetchable;public bool Get(object o){return false;}}
}
static class FetchManager {
    public static int checks;
    public static bool IsFetchablePickup(Pickupable p,FetchChore f,Storage s){
        checks++;
        return p.isChoreAllowedToPickup(f.choreType) && (f.criteria==FetchChore.MatchCriteria.MatchID?
            f.tags.Contains(p.KPrefabID.PrefabTag):p.KPrefabID.HasTag(f.tagsFirst)) &&
            (!s.ShouldOnlyTransferFromLowerPriority || p.storage==null || p.storage.masterPriority.priority_value<s.masterPriority.priority_value);
    }
}
interface IUserControlledCapacity {bool ControlEnabled();bool WholeValues{get;}float UserMaxCapacity{get;}}
class PrimaryElement { public float Units,MassPerUnit; }
class Storage:Component {
    public float capacityKg {get{return capacity;}}
    public bool allowItemRemoval,onlyMarked,ignoreSourcePriority,ShouldOnlyTransferFromLowerPriority;
    public int storageNetworkID=-1;
    public PrioritySetting masterPriority=new PrioritySetting();
    public bool GetOnlyFetchMarkedItems(){return onlyMarked;}
    public Automatable automatable;
    public float capacity=10000000;
    public List<GameObject> items=new List<GameObject>();
    public Action onRemove,onStore;
    public float MassStored(){float kg=0;foreach(var obj in items)kg+=obj.p.FetchTotalAmount;return kg;}
    public float RemainingCapacity(){return capacity-MassStored();}
    public bool IsFull(){return RemainingCapacity()<=0;}
    public void Remove(GameObject obj,bool transfer){
        if(!items.Remove(obj))throw new Exception("Double remove");
        if(onRemove!=null)onRemove();
    }
    public GameObject Store(GameObject obj,bool a,bool b,bool c,bool d){
        if(items.Contains(obj))throw new Exception("Double store");
        items.Add(obj);obj.p.storage=this;
        if(onStore!=null)onStore();
        return obj;
    }
}
class Pickupable:Component {
    public KPrefabID KPrefabID=new KPrefabID();
    public Storage storage;
    public Pickupable PrimaryElement;
    public bool IsEntombed;
    public object OnTake=new object();
    public float FetchTotalAmount,ReservedAmount,MassPerUnit=1;
    public List<ChoreType> allowedChoreTypes;
    public float UnreservedFetchAmount{get{return FetchTotalAmount-ReservedAmount;}}
    public bool isChoreAllowedToPickup(ChoreType ct){return allowedChoreTypes==null || allowedChoreTypes.Contains(ct);}
    public T GetSMI<T>() where T:class {return null;}
    public Pickupable(float kg){gameObject.p=this;PrimaryElement=this;FetchTotalAmount=kg;}
    public Pickupable Take(float kg){FetchTotalAmount-=kg;return new Pickupable(kg);}
}
class OrderChecks {
    readonly FetchChore f=new FetchChore();
    readonly Storage hold=new Storage();
    readonly Pickupable p;
    readonly OrderLease gate;
    readonly List<FetchChore> orderChores=new List<FetchChore>();
    float unfetched;
    int begins,reissued;
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
    OrderChecks(float kg,bool nativeFetchOrder2=true){
        gate=OrderLease.Claim(f);
        p=new Pickupable(kg);
        hold.Store(p.gameObject,true,false,false,false);
        if(nativeFetchOrder2) {
            orderChores.Add(f);
            f.onBegin=delegate {
                begins++;
                unfetched+=f.originalAmount-f.amount;
                Check(unfetched>=0 && unfetched<=f.originalAmount,"Native FetchOrder2 invariant");
            };
            f.onEnd=delegate {
                if(!orderChores.Contains(f))return;
                unfetched+=f.amount;
                f.Cancel("FetchChore Redistribution");
                orderChores.Remove(f);
                if(unfetched>0){reissued++;}
            };
            f.onComplete=delegate { orderChores.Remove(f); };
        }
    }
    bool Send(Pickupable item,float carried){
        return OrderLease.Deliver(f,gate,hold,item,item.FetchTotalAmount,carried);
    }
    static void Interrupt(int stage) {
        var t=new OrderChecks(600);
        var part=OrderLease.ExtractForDelivery(t.hold,null,FetchChore.material,400,t.f);
        var dest=t.f.destination;
        switch(stage){
            case 0:t.f.provider=null;break;
            case 1:t.f.gameObject=null;break;
            case 2:t.f.driver=new object();break;
            case 3:t.gate.Taken=false;break;
            case 4:t.f.onBegin+=delegate{t.f.Cancel("user");t.orderChores.Remove(t.f);};break;
            case 5:t.f.onBegin+=delegate{dest.capacity=10;};break;
            case 6:t.f.onBegin+=delegate{t.f.destination=null;};break;
            case 7:t.f.onBegin+=delegate{throw new InvalidOperationException("Injected");};break;
            case 8:t.f.GetPreconditions().Clear();break;
            case 9:t.f.originalAmount=399;break;
        }
        try {Check(!t.Send(part,400),"Cancelled delivery");Check(stage!=7,"Callback did not run");}
        catch(InvalidOperationException e){if(stage!=7 || e.Message!="Injected")throw;}
        Check(t.hold.MassStored()==600 && dest.MassStored()==0 && t.f.successes==0,"Interrupted transfer "+stage);
        // After FetchOrder2 onBegin ran and was interrupted (stages 5, 6, 7), onEnd must restore
        // UnfetchedAmount == 400 and clear Chores so the building never deadlocks!
        if(stage==5 || stage==6 || stage==7) {
            Check(t.unfetched==400 && t.orderChores.Count==0 && t.reissued==1,"FetchOrder2 deadlock on stage "+stage);
        }
    }
    static void CheckNonFetchOrder2() {
        // 1. SingleEntityReceptacle: onBegin & onEnd refresh status item without cancelling chore.
        var r=new OrderChecks(400,false);
        int statusRefreshes=0;
        r.f.onBegin=delegate{statusRefreshes++;r.f.destination.capacity=10;};
        r.f.onEnd=delegate{statusRefreshes++;};
        Check(!r.Send(r.p,400),"Receptacle interrupted");
        Check(statusRefreshes==2 && r.f.provider!=null && r.f.amount==400 && r.f.fetchTarget==null && r.hold.MassStored()==400,"Receptacle chore preserved");

        // 2. SuitLocker / BottleEmptier / Repairable: onBegin == null, onEnd == null.
        var s=new OrderChecks(400,false);
        s.hold.onRemove=delegate{s.f.destination.capacity=10;};
        Check(!s.Send(s.p,400),"Null-onBegin interrupted");
        Check(s.f.provider!=null && s.f.amount==400 && s.f.fetchTarget==null && s.hold.MassStored()==400,"Null-onBegin chore preserved");

        // 3. EmptyStorage null safety + valid execution.
        Check(!OrderLease.Empty(null,null),"Empty null guard");
        var ec=new StandardChoreBase{choreType=Db.Get().ChoreTypes.EmptyStorage,target=new DropAllWorkable()};
        var eg=OrderLease.Claim(ec);
        Check(OrderLease.Empty(ec,eg) && ((Workable)ec.target).completed==1 && ec.successes==1,"Empty valid");

        // 4. Shared Void Hold: 3 parallel wireless neutron deliveries from 1 bulk 4000 kg stack.
        var sharedHold=new Storage();
        var bulk=new Pickupable(4000);
        sharedHold.Store(bulk.gameObject,true,false,false,false);
        var chores=new FetchChore[]{new FetchChore(),new FetchChore(),new FetchChore()};
        var gates=new OrderLease[3];
        for(int i=0;i<3;i++) {
            gates[i]=OrderLease.Claim(chores[i]);
            var part=OrderLease.ExtractForDelivery(sharedHold,null,FetchChore.material,400,chores[i]);
            Check(part!=null && part.FetchTotalAmount==400,"Wireless extract #"+i);
            Check(OrderLease.Deliver(chores[i],gates[i],sharedHold,part,400,400),"Wireless deliver #"+i);
            Check(chores[i].destination.MassStored()==400 && chores[i].successes==1,"Wireless dest #"+i);
        }
        Check(sharedHold.MassStored()==2800,"Wireless hold remainder 2800");

        // 5. Non-splittable item skip in ExtractForDelivery + ClampScoop checks.
        var nsHold=new Storage();
        var big=new Pickupable(500){OnTake=null};
        var small=new Pickupable(200){OnTake=null};
        nsHold.Store(big.gameObject,true,false,false,false);
        nsHold.Store(small.gameObject,true,false,false,false);
        var nsChore=new FetchChore{originalAmount=300,amount=300};
        var nsGate=OrderLease.Claim(nsChore);
        var picked=OrderLease.ExtractForDelivery(nsHold,null,FetchChore.material,300,nsChore);
        Check(picked==small && OrderLease.Deliver(nsChore,nsGate,nsHold,picked,200,300) && nsHold.MassStored()==500,"Non-splittable skip");
        Check(OrderLease.ClampScoop(big,300)==0 && OrderLease.ClampScoop(big,500)==500 && OrderLease.ClampScoop(bulk,0)==0,"ClampScoop bounds");

        // 6. StorageFetch ("存储材料") vs Transport ("搬运/清扫") toggle truth table!
        var normalBin=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch};
        var sweepBin=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch,requiredTag=GameTags.Garbage};
        bool sw;
        // Storage ON, Transport OFF -> allows normal bin (sweepOnly=false), rejects Sweep-Only bin!
        Check(OrderLease.AllowsChore(normalBin,id=>id=="StorageFetch",out sw) && !sw,"Store ON allows normal bin");
        Check(!OrderLease.AllowsChore(sweepBin,id=>id=="StorageFetch",out sw),"Store ON rejects Sweep-Only bin");
        // Storage OFF, Transport ON -> allows normal bin ONLY for sweep items (sweepOnly=true), allows Sweep-Only bin!
        Check(OrderLease.AllowsChore(normalBin,id=>id=="Transport",out sw) && sw,"Transport ON allows normal bin sweepOnly");
        Check(OrderLease.AllowsChore(sweepBin,id=>id=="Transport",out sw) && sw,"Transport ON allows Sweep-Only bin");
        // Both OFF -> rejects both!
        Check(!OrderLease.AllowsChore(normalBin,id=>false,out sw) && !OrderLease.AllowsChore(sweepBin,id=>false,out sw),"Both OFF rejects storage");

        // 7. Duplicant manual-use gating (SolidConduitInbox / SolidConduitOutbox Automatable,
        //    non-GlobalChoreProvider rejection, and Pickupable.isChoreAllowedToPickup).
        var autoOff=new Automatable{automationOnly=true};
        var autoOn=new Automatable{automationOnly=false};
        var inboxOff=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch,automatable=autoOff};
        inboxOff.destination.automatable=autoOff;
        inboxOff.AddPrecondition(new Chore.Precondition{id="IsAllowedByAutomation"},autoOff);
        Check(!OrderLease.Ready(inboxOff,null),"Conveyor Loader manual-off must be rejected");
        var inboxDestOnly=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch};
        inboxDestOnly.destination.automatable=autoOff;
        Check(!OrderLease.Ready(inboxDestOnly,null),"Dest automatable manual-off must be rejected");
        var inboxPreOnly=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch};
        inboxPreOnly.AddPrecondition(new Chore.Precondition{id="IsAllowedByAutomation"},autoOff);
        Check(!OrderLease.Ready(inboxPreOnly,null),"IsAllowedByAutomation precondition manual-off must be rejected");
        var inboxOn=new FetchChore{choreType=Db.Get().ChoreTypes.StorageFetch,automatable=autoOn};
        inboxOn.destination.automatable=autoOn;
        inboxOn.AddPrecondition(new Chore.Precondition{id="IsAllowedByAutomation"},autoOn);
        Check(OrderLease.Ready(inboxOn,null),"Conveyor Loader manual-on must be allowed");

        // Source SolidConduitOutbox with manual use OFF must not be looted by Duplicant-equivalent supplier.
        var outbox=new Storage{allowItemRemoval=true,automatable=autoOff};
        var outItem=new Pickupable(200);
        outbox.Store(outItem.gameObject,true,false,false,false);
        Check(!OrderLease.Eligible(outItem,inboxOn,false),"Outbox manual-off Eligible must reject");
        Check(!OrderLease.EligibleSource(outItem,false,null),"Outbox manual-off EligibleSource must reject");
        outbox.automatable=autoOn;
        Check(OrderLease.Eligible(outItem,inboxOn,false),"Outbox manual-on Eligible must allow");
        Check(OrderLease.EligibleSource(outItem,false,null),"Outbox manual-on EligibleSource must allow");

        // Private / non-GlobalChoreProvider chore must be rejected.
        var privChore=new FetchChore{provider=new object()};
        Check(!OrderLease.Ready(privChore,null),"Non-GlobalChoreProvider chore must be rejected");

        // Chore-restricted pickupable (e.g. Blastshot) must be rejected by Matches when disallowed.
        var restricted=new Pickupable(100){allowedChoreTypes=new List<ChoreType>{Db.Get().ChoreTypes.Transport}};
        Check(!OrderLease.Matches(restricted,inboxOn),"Disallowed choreType must fail Matches");
        Check(OrderLease.Matches(restricted,new FetchChore{choreType=Db.Get().ChoreTypes.Transport}),"Allowed choreType must pass Matches");

        // 8. Self-reserved source regression: reserving 100% of a pile sets UnreservedFetchAmount = 0.
        //    Unreserved query must reject (don't steal), while self-reserved in-flight validation MUST pass!
        var fullReserved=new Pickupable(250){ReservedAmount=250};
        Check(!OrderLease.EligibleSource(fullReserved,false,null,false),"Other-reserved pile must reject");
        Check(OrderLease.EligibleSource(fullReserved,false,null,true),"Self-reserved pile must stay valid in flight");
        // Gather rebinding: MatchesSource must accept self-reserved pile for another valid chore
        // and still enforce Storage priority / network rules while UnreservedFetchAmount == 0.
        var binHi=new FetchChore{choreType=Db.Get().StorageFetch};
        binHi.destination.ShouldOnlyTransferFromLowerPriority=true;
        binHi.destination.masterPriority.priority_value=7;
        var binLo=new FetchChore{choreType=Db.Get().StorageFetch};
        binLo.destination.ShouldOnlyTransferFromLowerPriority=true;
        binLo.destination.masterPriority.priority_value=5;
        var srcBin=new Storage{allowItemRemoval=true};
        srcBin.masterPriority.priority_value=6;
        srcBin.Store(fullReserved.gameObject,true,false,false,false);
        Check(!OrderLease.MatchesSource(fullReserved,binHi,false,false),"Unreserved check rejects reserved pile");
        Check(OrderLease.MatchesSource(fullReserved,binHi,false,true),"Gather rebind allows self-reserved pile to higher-priority bin");
        Check(!OrderLease.MatchesSource(fullReserved,binLo,false,true),"Gather rebind rejects lower-priority bin");
        fullReserved.FetchTotalAmount=0f;
        Check(!OrderLease.EligibleSource(fullReserved,false,null,true),"Depleted self-reserved pile must fail");

        // 9. Manual(Storage) probe cache: 1000 checks on a normal storage must only call GetComponent on first probe.
        var plainStorage=new Storage();
        GameObject.ComponentLookups=0;
        for(int i=0;i<1000;i++)Check(OrderLease.Manual(plainStorage),"Plain storage manual allowed");
        Check(GameObject.ComponentLookups<=2,"Manual(Storage) must cache fallback probes (actual="+GameObject.ComponentLookups+")");
    }
    static void ManualOnly() {
        var unknown=new FetchChore{choreType=new ChoreType{Id="BuildFetch"}};
        bool sweep;
        Check(!OrderLease.AllowsChore(unknown,id=>true,out sweep) && !OrderLease.Ready(unknown,null),"Reject unrecognized chore");
        var skilled=new FetchChore();
        skilled.AddPrecondition(ChorePreconditions.instance.HasSkillPerk,new object());
        Check(!OrderLease.Ready(skilled,null),"Do not impersonate skilled workers");
        var marked=new FetchChore{choreType=Db.Get().StorageFetch};
        marked.destination.onlyMarked=true;
        Check(!OrderLease.AllowsChore(marked,id=>id=="StorageFetch",out sweep),"Live sweep-only setting");
        Check(!OrderLease.StillAllowed(new FetchChore{choreType=Db.Get().StorageFetch},id=>id=="Transport",false),"Toggle in flight");
        var cancelled=new FetchChore{choreType=Db.Get().StorageFetch};
        Check(OrderLease.GatherAllowed(cancelled,id=>true,false),"new active bin");
        cancelled.Cancel("in flight");
        Check(!OrderLease.GatherAllowed(cancelled,id=>true,false),"do not gather on stale demand");
        var restricted=new OrderChecks(400);
        var data=new Automatable{automationOnly=false};
        restricted.f.AddPrecondition(ChorePreconditions.instance.IsAllowedByAutomation,data);
        restricted.hold.onRemove=delegate {data.automationOnly=true;};
        Check(!restricted.Send(restricted.p,400) && restricted.hold.MassStored()==400,"manual precondition revoked before Store");
        var empty=new StandardChoreBase{choreType=Db.Get().EmptyStorage,target=new DropAllWorkable()};
        empty.gameObject.control=new Automatable();
        Check(!OrderLease.CanEmpty(empty,null),"Automation-only empty");
        for(int phase=0;phase<5;phase++) {
            var t=new OrderChecks(400);
            var go=t.f.destination.gameObject;
            go.loader=new SolidConduitInbox();
            var control=new Automatable{automationOnly=phase==1};
            if(phase!=0)go.control=control;
            if(phase==2)t.f.onBegin+=delegate {control.automationOnly=true;};
            if(phase==3)t.hold.onRemove=delegate {control.automationOnly=true;};
            Check(t.Send(t.p,400)==(phase==4),"Loader permission phase "+phase);
            Check(t.hold.MassStored()==(phase==4?0:400) && t.f.destination.MassStored()==(phase==4?400:0),"Loader rollback "+phase);
        }
        Console.WriteLine("OK manual work only: loader permissions, callback revocation, task whitelist, empty, sweep settings");
    }
    static void Main(){
        ManualOnly();
        SupplyDock.CheckHold();
        SupplyDock.CheckSources();
        Check(OrderLease.Supported,"OrderLease reflection supported");
        for(int stage=0;stage<10;stage++)Interrupt(stage);
        var t=new OrderChecks(400);
        t.hold.onRemove=delegate{t.f.Cancel("remove");};
        Check(!t.Send(t.p,400) && t.hold.MassStored()==400 && t.f.successes==0 && t.unfetched==400 && t.orderChores.Count==0,"Cancel on Remove restores FetchOrder2");
        t=new OrderChecks(400);
        t.f.destination.onStore=delegate{t.f.Cancel("store");};
        Check(t.Send(t.p,400) && t.hold.MassStored()==0 && t.f.destination.MassStored()==400 && t.f.successes==0,"Cancel on Store");
        CheckNonFetchOrder2();
        t=new OrderChecks(400.00006103515625f);
        Check(!t.Send(t.p,401) && t.begins==0,"Overshoot reached native callback");
        var part=OrderLease.ExtractForDelivery(t.hold,t.p.gameObject,FetchChore.material,401,t.f);
        Check(part.FetchTotalAmount==400 && t.Send(part,401) && t.f.successes==1 && t.hold.MassStored()>0 && t.orderChores.Count==0,"400kg regression");
        Check(t.f.destination.MassStored()+t.hold.MassStored()==400.00006103515625f,"Lost remainder");
        foreach(float invalid in new float[]{0,-1,float.NaN,float.PositiveInfinity}){
            t=new OrderChecks(invalid);
            Check(!t.Send(t.p,400) && t.begins==0,"Invalid kg");
        }
        var rng=new Random(132);
        for(int n=0;n<10000;n++){
            float stock=rng.Next(1,80000)/8f,load=rng.Next(1,80000)/8f;
            t=new OrderChecks(stock);
            t.f.originalAmount=rng.Next(1,80000)/8f;
            t.f.amount=t.f.originalAmount;
            t.f.destination.capacity=rng.Next(1,80000)/8f;
            float expected=Math.Min(Math.Min(stock,load),Math.Min(t.f.originalAmount,t.f.destination.capacity));
            part=OrderLease.ExtractForDelivery(t.hold,null,FetchChore.material,load,t.f);
            Check(part!=null && t.Send(part,load) && t.begins==1 && t.f.successes==1 && t.orderChores.Count==0,"Dispatch");
            Check(t.f.destination.MassStored()==expected && t.hold.MassStored()+expected==stock,"Conservation");
        }
        Console.WriteLine("OK Orders.cs: 400 kg regression, 12 FetchOrder2/rollback cases, receptacle & null-onBegin preservation, EmptyStorage guards, 4 invalid masses, 10000 randomized transfers");
    }
}
