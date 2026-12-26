using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace SingularitySupplier {
    // A single gate per active native chore. Only the gate state is read by
    // worker threads. Neither global chore collection nor dupe navigation is patched.
    internal sealed class OrderLease {
        const string GateId="SingularitySupplier.Assigned";
        public volatile bool Taken;
        static bool Free(ref Chore.Precondition.Context context,object data) {
            return !((OrderLease)data).Taken;
        }
        static readonly Chore.Precondition Condition=new Chore.Precondition {
            id=GateId,description="Singularity Supplier",fn=Free,canExecuteOnAnyThread=true,sortOrder=-1
        };
        public static OrderLease Claim(Chore order) {
            foreach(var p in order.GetPreconditions()) if(p.condition.id==GateId) {
                var gate=(OrderLease)p.data;
                if(gate.Taken)return null;
                gate.Taken=true;return gate;
            }
            var lease=new OrderLease{Taken=true};
            order.AddPrecondition(Condition,lease);
            return lease;
        }
        static readonly MethodInfo Succeed=AccessTools.Method(typeof(StandardChoreBase),"Succeed",new Type[]{typeof(string)});
        static readonly FieldInfo Begin=AccessTools.Field(typeof(StandardChoreBase),"onBegin");
        static readonly FieldInfo End=AccessTools.Field(typeof(StandardChoreBase),"onEnd");
        static readonly object[] DeliverArgs=new object[]{"SingularityDelivery"};
        static readonly object[] EmptyArgs=new object[]{"SingularityEmpty"};
        internal static readonly bool Supported=Succeed!=null && Begin!=null && End!=null;
        internal static string StripMarkup(string text) {
            if(string.IsNullOrEmpty(text))return "";
            if(text.IndexOf('<')<0)return text;
            var sb=new System.Text.StringBuilder(text.Length);
            bool inside=false;
            for(int i=0;i<text.Length;i++) {
                char c=text[i];
                if(c=='<'){inside=true;continue;}
                if(c=='>'){inside=false;continue;}
                if(!inside)sb.Append(c);
            }
            return sb.ToString();
        }
        internal static string ObjectName(Component comp) {
            if(comp==null)return "";
            var sel=comp.GetComponent<KSelectable>();
            if(sel!=null) {
                string n=StripMarkup(sel.GetName());
                if(!string.IsNullOrEmpty(n))return n;
            }
            var id=comp.GetComponent<KPrefabID>();
            if(id!=null)return StripMarkup(id.PrefabTag.ProperName());
            return comp.name;
        }
        internal static string ChoreTitle(Chore chore) {
            if(chore==null || chore.choreType==null)return "";
            var types=Db.Get().ChoreTypes;
            var fetch=chore as FetchChore;
            if((chore.choreType==types.StorageFetch || chore.choreType==types.Fetch) &&
               fetch!=null && fetch.requiredTag==GameTags.Garbage)
                return StripMarkup(types.Transport.Name);
            return StripMarkup(chore.choreType.Name);
        }
        internal static bool Matches(Pickupable pickup,FetchChore f) {
            if(pickup==null || pickup.KPrefabID==null || f==null)return false;
            if(!pickup.isChoreAllowedToPickup(f.choreType))return false;
            var id=pickup.KPrefabID;
            if(f.criteria==FetchChore.MatchCriteria.MatchID ? !f.tags.Contains(id.PrefabTag) : !id.HasTag(f.tagsFirst))return false;
            // Storing the item clears the original sweep mark.
            if(f.requiredTag.IsValid && f.requiredTag!=GameTags.Garbage && !id.HasTag(f.requiredTag))return false;
            foreach(var tag in f.forbiddenTags)if(tag!=GameTags.Stored && tag!=GameTags.StoredPrivate && id.HasTag(tag))return false;
            return true;
        }
        // Categorize FetchChore for display/status; StorageFetch with Sweep-Only belongs to Transport,
        // while regular StorageFetch/Fetch belongs to the dedicated StorageFetch ("存储材料") toggle.
        public static string Kind(FetchChore f) {
            var types=Db.Get().ChoreTypes;
            if(f.choreType==types.StorageFetch || f.choreType==types.Fetch)
                return f.requiredTag==GameTags.Garbage?types.Transport.Id:types.StorageFetch.Id;
            return f.choreType.Id;
        }
        // Use the native chore objects, not a mod's display name or Hauling group membership.
        internal static bool SupportedFetch(ChoreType type) {
            if(type==null)return false;
            var t=Db.Get().ChoreTypes;
            return type==t.Fetch || type==t.StorageFetch || type==t.Transport || type==t.FetchCritical ||
                type==t.RepairFetch || type==t.MachineFetch || type==t.ResearchFetch || type==t.FarmFetch ||
                type==t.FabricateFetch || type==t.CookFetch || type==t.PowerFetch || type==t.BuildFetch ||
                type==t.RanchingFetch || type==t.FoodFetch || type==t.DoctorFetch || type==t.EquipmentFetch;
        }
        public static bool AllowsChore(FetchChore f,Func<string,bool> enabled,out bool sweepOnly) {
            sweepOnly=false;
            if(f==null || !SupportedFetch(f.choreType))return false;
            var types=Db.Get().ChoreTypes;
            if(f.choreType==types.StorageFetch || f.choreType==types.Fetch) {
                if(f.requiredTag==GameTags.Garbage || (f.destination!=null && f.destination.GetOnlyFetchMarkedItems())) {
                    sweepOnly=true;
                    return enabled(types.Transport.Id);
                }
                if(enabled(types.StorageFetch.Id)) {
                    sweepOnly=false;
                    return true;
                }
                if(enabled(types.Transport.Id)) {
                    sweepOnly=true;
                    return true;
                }
                return false;
            }
            sweepOnly=f.requiredTag==GameTags.Garbage || (f.destination!=null && f.destination.GetOnlyFetchMarkedItems());
            return enabled(f.choreType.Id);
        }
        static bool Live(Chore f) {
            return f!=null && !f.isNull && !f.isComplete && f.provider is GlobalChoreProvider && f.choreType!=null &&
                   f.gameObject!=null && f.driver==null && f.overrideTarget==null;
        }
        sealed class ManualProbe {
            internal Automatable Control;
            internal bool IsLoader;
        }
        static readonly ConditionalWeakTable<Storage,ManualProbe> manualProbes=new ConditionalWeakTable<Storage,ManualProbe>();
        // Duplicant mode only. Cache fallback GetComponent lookups per Storage instance so the
        // 99.5% of normal storages without Automatable pay zero GetComponent calls in hot loops,
        // while a loader with a missing automation component still fails closed.
        internal static bool Manual(Storage storage) {
            if(storage==null)return false;
            var control=storage.automatable;
            if(control!=null)return control.AllowedByAutomation(false);
            ManualProbe probe;
            if(!manualProbes.TryGetValue(storage,out probe)) {
                control=storage.GetComponent<Automatable>();
                probe=new ManualProbe {
                    Control=control,
                    IsLoader=control==null && storage.GetComponent<SolidConduitInbox>()!=null
                };
                manualProbes.Add(storage,probe);
            }
            if(probe.Control!=null)return probe.Control.AllowedByAutomation(false);
            return !probe.IsLoader;
        }
        internal static bool Manual(FetchChore f) {
            return f!=null && SupportedFetch(f.choreType) && (f.automatable==null || f.automatable.AllowedByAutomation(false)) && Manual(f.destination);
        }
        internal static bool StillAllowed(FetchChore f,Func<string,bool> enabled,bool originalSweep) {
            bool sweep;
            return AllowsChore(f,enabled,out sweep) && sweep==originalSweep;
        }
        internal static bool GatherAllowed(FetchChore f,Func<string,bool> enabled,bool sweepOnly) {
            return StillAllowed(f,enabled,sweepOnly) && Ready(f,null) && Room(f.destination)>0.0005f;
        }
        // Validates that a pickupable satisfies a FetchChore both before reservation (via native
        // FetchManager.IsFetchablePickup) and mid-flight while our own reservation sets
        // UnreservedFetchAmount == 0 (allowing Gather to rebind seamlessly without self-aborting).
        internal static bool MatchesSource(Pickupable p,FetchChore f,bool sweepOnly,bool alreadyReserved) {
            if(!alreadyReserved)return Eligible(p,f,sweepOnly);
            if(!FitsRank(p,f))return false;
            if(!EligibleSource(p,sweepOnly,f.destination,true) || !Matches(p,f))return false;
            var id=p.KPrefabID;
            if(f.requiredTag.IsValid && !id.HasTag(f.requiredTag))return false;
            if(f.forbiddenTags!=null) {
                for(int i=0;i<f.forbiddenTags.Length;i++)if(id.HasTag(f.forbiddenTags[i]))return false;
            }
            float unit=p.PrimaryElement.MassPerUnit;
            if(unit!=1f && f.originalAmount<unit*0.999f && f.originalAmount<p.FetchTotalAmount)return false;
            var src=p.storage;
            if(src!=null) {
                var dst=f.destination;
                if(!src.ignoreSourcePriority && dst.ShouldOnlyTransferFromLowerPriority) {
                    var dp=dst.masterPriority;
                    var sp=src.masterPriority;
                    if(dp.priority_class<sp.priority_class ||
                       (dp.priority_class==sp.priority_class && dp.priority_value<=sp.priority_value))return false;
                }
                if(dst.storageNetworkID!=-1 && dst.storageNetworkID==src.storageNetworkID)return false;
            }
            return true;
        }
        public static bool Ready(Chore f,OrderLease owner) {
            if(!Live(f) || !f.IsValid())return false;
            var fetch=f as FetchChore;
            if(fetch!=null) {
                if(fetch.destination==null || fetch.fetcher!=null ||
                   fetch.destination.IsFull() || !Positive(fetch.AmountWaitingToFetch()))return false;
                // Strictly enforce Duplicant manual-use gating (e.g. Conveyor Loader "Allow Manual Use" off).
                if(!Manual(fetch))return false;
            }
            return Preconditions(f,owner);
        }
        static bool Preconditions(Chore f,OrderLease owner) {
            var cp=ChorePreconditions.instance;
            bool owned=owner==null;
            foreach(var p in f.GetPreconditions()) {
                string id=p.condition.id;
                if(id==GateId) {
                    var gate=(OrderLease)p.data;
                    if(gate!=owner && gate.Taken)return false;
                    if(gate==owner && gate.Taken)owned=true;
                }
                var auto=p.data as Automatable;
                if(id==cp.HasSkillPerk.id || (id==cp.IsAllowedByAutomation.id && auto==null))return false;
                if(auto!=null && !auto.AllowedByAutomation(false))return false;
                var op=p.data as Operational;
                if(op!=null && ((id==cp.IsOperational.id && !op.IsOperational) ||
                    (id==cp.IsFunctional.id && !op.IsFunctional)))return false;
                var decon=p.data as Deconstructable;
                if(decon!=null && decon.IsMarkedForDeconstruction())return false;
                var enabled=p.data as BuildingEnabledButton;
                if(enabled!=null && (!enabled.IsEnabled || enabled.WaitingForDisable))return false;
            }
            return owned;
        }
        public static bool CanEmpty(Chore c,OrderLease owner) {
            if(!Live(c) || c.choreType!=Db.Get().ChoreTypes.EmptyStorage || c is FetchChore)return false;
            var control=c.gameObject.GetComponent<Automatable>();
            if(control!=null && !control.AllowedByAutomation(false))return false;
            var work=c.target as Workable;
            // Restrict instant completion to the vanilla storage actions that accept
            // no worker. Story objects and skill-gated pipe operations share this ID.
            return work!=null && work.worker==null && (work.GetType()==typeof(DropAllWorkable) ||
                work.GetType()==typeof(DropToUserCapacity) || work.GetType()==typeof(Dumpable)) && Ready(c,owner);
        }
        public static bool Empty(Chore c,OrderLease owner) {
            if(!CanEmpty(c,owner))return false;
            var work=c.target as Workable;
            if(work==null || work.worker!=null)return false;
            var begin=Begin.GetValue(c) as Action<Chore>;
            bool started=false;
            if(begin!=null){started=true;begin(c);}
            if(!CanEmpty(c,owner) || work==null || work.worker!=null) {
                if(started && c!=null && !c.isComplete) {
                    var end=End.GetValue(c) as Action<Chore>;
                    if(end!=null)end(c);
                }
                return false;
            }
            work.CompleteWork(null);
            if(Live(c))Succeed.Invoke(c,EmptyArgs);
            return true;
        }
        internal static float Room(Storage target) {
            float kg=target.RemainingCapacity();
            var cap=target.GetComponent<IUserControlledCapacity>();
            if(cap!=null && cap.ControlEnabled() && !cap.WholeValues)
                kg=Math.Min(kg,cap.UserMaxCapacity-target.MassStored());
            return kg;
        }
        internal static bool FitsRank(Pickupable p,FetchChore f) {
            return p!=null && f!=null && f.destination!=null &&
                SupplyDock.SourcePriorityRank(p)<=SupplyDock.DestMaxSourceRank(f.destination);
        }
        internal static bool Eligible(Pickupable p,FetchChore f,bool sweepOnly) {
            return EligibleForRank(p,f,sweepOnly,f!=null?SupplyDock.DestMaxSourceRank(f.destination):-1);
        }
        internal static bool EligibleForRank(Pickupable p,FetchChore f,bool sweepOnly,int maxRank) {
            return f!=null && f.destination!=null && EligibleSource(p,sweepOnly,f.destination) &&
                SupplyDock.SourcePriorityRank(p)<=maxRank &&
                FetchManager.IsFetchablePickup(p,f,f.destination);
        }
        internal static bool Eligible(Pickupable p,FetchChore f) {
            bool sweepOnly=f!=null && (f.requiredTag==GameTags.Garbage || f.choreType==Db.Get().ChoreTypes.StorageFetch);
            return Eligible(p,f,sweepOnly);
        }
        internal static bool EligibleSource(Pickupable p,bool sweep,Storage excludeHold,bool alreadyReserved=false) {
            if(p==null || p.KPrefabID==null || p.IsEntombed || p.PrimaryElement==null ||
                (alreadyReserved?p.FetchTotalAmount<=0.0005f:p.UnreservedFetchAmount<=0f) ||
                (excludeHold!=null && p.storage==excludeHold))return false;
            var id=p.KPrefabID;
            if(sweep && !id.HasTag(GameTags.Garbage))return false;
            if(id.HasTag(GameTags.StoredPrivate)||id.HasTag(GameTags.Creatures.ReservedByCreature)||
                id.HasTag(GameTags.Creature)||id.HasTag(GameTags.BaseMinion)||id.HasTag(GameTags.MarkedForMove))return false;
            if(p.storage!=null && (!p.storage.allowItemRemoval || !Manual(p.storage) ||
                p.storage.GetComponent<SupplyDock>()!=null))return false;
            var eq=p.GetComponent<Equippable>();
            if(eq!=null && eq.isEquipped)return false;
            var sm=p.GetSMI<FetchableMonitor.Instance>();
            return sm==null || !sm.sm.forceUnfetchable.Get(sm);
        }
        static bool Positive(float kg) { return kg>0 && !float.IsInfinity(kg); }
        internal static float ClampScoop(Pickupable p,float maxKg) {
            if(p==null || p.PrimaryElement==null || !Positive(maxKg))return 0f;
            float amount=Math.Min(maxKg,p.UnreservedFetchAmount);
            float unit=p.PrimaryElement.MassPerUnit;
            if(unit>0 && unit!=1 && amount<p.FetchTotalAmount)amount=(float)Math.Floor(amount/unit)*unit;
            if(!Positive(amount) || !Positive(unit) || !Positive(p.FetchTotalAmount) || amount<=0.0005f ||
                (p.OnTake==null && amount<p.FetchTotalAmount))return 0f;
            return amount;
        }
        internal static float Quantity(Pickupable p,FetchChore f,float kg) {
            float limit=Math.Min(f.AmountWaitingToFetch(),f.originalAmount);
            float amount=Math.Min(Math.Min(kg,p.UnreservedFetchAmount),limit);
            float unit=p.PrimaryElement.MassPerUnit;
            if(unit>0 && unit!=1 && amount<p.FetchTotalAmount)amount=(float)Math.Floor(amount/unit)*unit;
            if(!Positive(amount) || !Positive(unit) || !Positive(p.FetchTotalAmount) ||
                (p.OnTake==null && amount<p.FetchTotalAmount))return 0;
            return amount;
        }
        // Safely extract exact cargo mass from shared hold even if Storage.Store merged stacks
        // from concurrent black-hole / neutron-star workers.
        internal static Pickupable ExtractForDelivery(Storage hold,GameObject preferred,Tag cargoTag,float maxMass,FetchChore order) {
            if(hold==null || !Live(order) || order.destination==null || !Positive(maxMass))return null;
            float room=Math.Min(Math.Min(Room(order.destination),order.AmountWaitingToFetch()),order.originalAmount);
            if(room<=0.0005f)return null;
            float cap=Math.Min(maxMass,room);
            Pickupable cand=null;
            if(preferred!=null && hold.items.Contains(preferred)) {
                var p=preferred.GetComponent<Pickupable>();
                if(p!=null && p.PrimaryElement!=null && Positive(p.FetchTotalAmount) && Matches(p,order) &&
                   (p.OnTake!=null || p.FetchTotalAmount<=cap+0.0001f))cand=p;
            }
            if(cand==null) {
                for(int i=0;i<hold.items.Count;i++) {
                    var go=hold.items[i]; if(go==null)continue;
                    var p=go.GetComponent<Pickupable>();
                    if(p==null || p.KPrefabID==null || p.PrimaryElement==null || !Positive(p.FetchTotalAmount))continue;
                    if(cargoTag.IsValid && p.KPrefabID.PrefabTag!=cargoTag)continue;
                    if(!Matches(p,order))continue;
                    if(p.OnTake==null && p.FetchTotalAmount>cap+0.0001f)continue;
                    cand=p;break;
                }
            }
            if(cand==null)return null;
            float want=Math.Min(cap,cand.FetchTotalAmount);
            float unit=cand.PrimaryElement.MassPerUnit;
            if(unit>0f && unit!=1f && want<cand.FetchTotalAmount)want=(float)Math.Floor(want/unit)*unit;
            if(!Positive(want) || !Positive(unit) || want<=0.0005f)return null;
            if(want<cand.FetchTotalAmount) {
                if(cand.OnTake==null)return null;
                return cand.Take(want);
            }
            return cand;
        }
        // Take, onBegin, Remove and Store can all invoke other mods synchronously.
        // StandardChoreBase.End skips onEnd when driver == null, so rollbacks after
        // onBegin must invoke onEnd directly (restoring FetchOrder2._UnfetchedAmount)
        // without killing healthy chores whose onBegin was null or non-FetchOrder2.
        internal static bool Deliver(FetchChore order,OrderLease owner,Storage hold,Pickupable pickup,float kg,float carried,
            Func<bool> authorized=null) {
            if(hold==null || pickup==null)return false;
            var item=pickup.gameObject;
            bool started=false,handedOff=false,mutated=false;
            float prevAmount=0f;
            Pickupable prevTarget=null;
            try {
                if(owner==null || order==null || !Ready(order,owner) || (authorized!=null && !authorized()) || !Matches(pickup,order) ||
                   pickup.PrimaryElement==null || (pickup.storage!=null && pickup.storage!=hold))return false;
                Storage dest=order.destination;
                float limit=Math.Min(carried,Math.Min(Room(dest),Math.Min(order.originalAmount,order.AmountWaitingToFetch())));
                if(dest==hold || !Positive(kg) || !Positive(limit) || kg>limit || kg!=pickup.FetchTotalAmount)return false;
                var begin=Begin.GetValue(order) as Action<Chore>;
                prevAmount=order.amount;
                prevTarget=order.fetchTarget;
                mutated=true;
                order.amount=kg;
                order.fetchTarget=pickup;
                if(!Live(order) || dest==null || pickup==null || order.amount!=kg || !(kg<=order.originalAmount))return false;
                if(begin!=null){started=true;begin(order);}
                if(!Live(order) || dest==null || hold==null || pickup==null || item==null ||
                   order.destination!=dest || !Manual(order) || !Preconditions(order,owner) || (authorized!=null && !authorized()))return false;
                if(pickup.storage!=null && pickup.storage!=hold)return false;
                if(hold.items.Contains(item))hold.Remove(item,true);
                // Storage.Remove removes the list entry but may leave pickup.storage set until Store.
                if(!Live(order) || dest==null || hold==null || pickup==null || item==null ||
                   (pickup.storage!=null && pickup.storage!=hold) || hold.items.Contains(item) ||
                   order.destination!=dest || pickup.PrimaryElement==null || kg!=pickup.FetchTotalAmount ||
                   !(kg<=Room(dest)) || !Manual(order) || !Preconditions(order,owner) || (authorized!=null && !authorized()))return false;
                handedOff=true;
                var stored=dest.Store(item,true,false,true,false);
                if(Live(order) && dest!=null) {
                    if(stored!=null)order.fetchTarget=stored.GetComponent<Pickupable>();
                    if(Live(order))Succeed.Invoke(order,DeliverArgs);
                }
                return true;
            } finally {
                if(!handedOff) {
                    try {
                        if(started && order!=null && !order.isComplete) {
                            var end=End.GetValue(order) as Action<Chore>;
                            if(end!=null) end(order);
                            else if(Live(order)) order.Cancel("SingularityDeliveryInterrupted");
                        }
                        if(mutated && Live(order)) {
                            order.amount=prevAmount;
                            order.fetchTarget=prevTarget;
                        }
                    } finally {
                        if(hold!=null && pickup!=null && item!=null && (pickup.storage==null || pickup.storage==hold) && !hold.items.Contains(item))
                            hold.Store(item,true,false,false,false);
                    }
                }
            }
        }
    }
}
