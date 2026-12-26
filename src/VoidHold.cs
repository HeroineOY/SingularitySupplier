using System;
using System.Collections.Generic;
using UnityEngine;
using KSerialization;

namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        [Serialize] List<int> sweepRanks=new List<int>();
        readonly Dictionary<Tag,HoldStock> balances=new Dictionary<Tag,HoldStock>();
        readonly HoldStock.Claim cargoClaim=new HoldStock.Claim(),batchClaim=new HoldStock.Claim();

        // Priority ranks mirror ONI's Storage.ShouldOnlyTransferFromLowerPriority rule so the
        // shared hold can never transfer high-priority bin contents into equal/lower-priority bins:
        //   0     = ground debris or ignoreSourcePriority storage
        //   1..9  = basic priority 1..9 storage
        //   10    = topPriority (> basic) or linked storageNetworkID
        internal static int SourcePriorityRank(Pickupable p) {
            if(p==null || p.storage==null || p.storage.ignoreSourcePriority)return 0;
            if(p.storage.storageNetworkID!=-1)return 10;
            var mp=p.storage.masterPriority;
            if(mp.priority_class<PriorityScreen.PriorityClass.basic)return 0;
            if(mp.priority_class==PriorityScreen.PriorityClass.basic)return Mathf.Clamp(mp.priority_value,1,9);
            return 10;
        }
        internal static int DestMaxSourceRank(Storage dest) {
            if(dest==null || !dest.ShouldOnlyTransferFromLowerPriority)return 10;
            var mp=dest.masterPriority;
            if(mp.priority_class<PriorityScreen.PriorityClass.basic)return -1;
            if(mp.priority_class==PriorityScreen.PriorityClass.basic)return Mathf.Clamp(mp.priority_value,1,9)-1;
            return 9;
        }

        HoldStock Stock(Tag tag) {
            HoldStock stock;
            if(!balances.TryGetValue(tag,out stock))balances[tag]=stock=new HoldStock();
            return stock;
        }
        double ReservedForTag(Tag tag) {
            HoldStock stock;
            return balances.TryGetValue(tag,out stock)?stock.Reserved:0d;
        }
        float TotalReservedInHold() {
            float total=0f;
            foreach(var stock in balances.Values)total+=(float)stock.Reserved;
            return total;
        }
        void RecordHoldIn(Tag tag,int srcRank,float kg,bool sweep) {
            if(!tag.IsValid || kg<=0.0005f)return;
            itemsDirty=true;
            Stock(tag).Add(srcRank,kg,sweep);
            ledgerDirty=true;
        }
        void ClampTagStock(Tag tag) {
            double kg=HoldMassForTag(tag);
            if(kg<=0.0005f)balances.Remove(tag);
            else Stock(tag).Reconcile(kg);
        }
        // KSerialization invokes this no-argument hook immediately before writing fields.
        [System.Runtime.Serialization.OnSerializing]
        void SyncHoldLists() {
            if(!ledgerDirty)return;
            ledgerDirty=false;
            sweepKeys.Clear();sweepVals.Clear();sweepRanks.Clear();
            rankKeys.Clear();rankBuckets.Clear();rankVals.Clear();
            foreach(var kv in balances) {
                for(int r=0;r<HoldStock.Ranks;r++) {
                    double marked=kv.Value.At(r,true);
                    double total=marked+kv.Value.At(r,false);
                    if(total>0.0005) {rankKeys.Add(kv.Key.Name);rankBuckets.Add(r);rankVals.Add((float)total);}
                    if(marked>0.0005) {sweepKeys.Add(kv.Key.Name);sweepRanks.Add(r);sweepVals.Add((float)marked);}
                }
            }
        }
        void LoadHoldLists() {
            balances.Clear();itemsDirty=true;
            if(sweepKeys==null)sweepKeys=new List<string>();
            if(sweepVals==null)sweepVals=new List<float>();
            if(sweepRanks==null)sweepRanks=new List<int>();
            if(rankKeys==null)rankKeys=new List<string>();
            if(rankBuckets==null)rankBuckets=new List<int>();
            if(rankVals==null)rankVals=new List<float>();
            int count=Math.Min(rankKeys.Count,Math.Min(rankBuckets.Count,rankVals.Count));
            for(int i=0;i<count;i++) {
                if(!string.IsNullOrEmpty(rankKeys[i]))
                    Stock(new Tag(rankKeys[i])).Add(rankBuckets[i],rankVals[i],false);
            }
            count=Math.Min(sweepKeys.Count,sweepVals.Count);
            for(int i=0;i<count;i++) {
                if(string.IsNullOrEmpty(sweepKeys[i]))continue;
                // Old saves only record a sweep total. Never promote unverified high-rank stock.
                Stock(new Tag(sweepKeys[i])).MarkSweep(i<sweepRanks.Count?sweepRanks[i]:0,sweepVals[i]);
            }
            var tags=new HashSet<Tag>(balances.Keys);
            foreach(var obj in hold.items) {
                var p=obj!=null?obj.GetComponent<Pickupable>():null;
                if(p!=null && p.KPrefabID!=null)tags.Add(p.KPrefabID.PrefabTag);
            }
            foreach(var t in tags)ClampTagStock(t);
            ledgerDirty=true;
        }
        sealed class ItemGroup {
            internal readonly List<Pickupable> Items=new List<Pickupable>();
            internal double Mass;
        }
        readonly Dictionary<Tag,ItemGroup> groups=new Dictionary<Tag,ItemGroup>();
        readonly List<ItemGroup> populated=new List<ItemGroup>();
        readonly List<Pickupable> contents=new List<Pickupable>();
        bool itemsDirty=true,ledgerDirty;
        double physicalKg;
        // Native MassStored rounds through a signed 32-bit gram count. At 40,000 t
        // even subtracting two float totals can hide kilograms of available space.
        internal float HoldMass {get{if(hold==null)return 0f;IndexItems();return (float)physicalKg;}}
        internal float HoldRoom {
            get {
                if(hold==null)return 0f;
                IndexItems();
                return LimitKg((double)hold.capacityKg-physicalKg);
            }
        }
        static float LimitKg(double amount) {
            if(!(amount>0))return 0f;
            float kg=(float)amount;
            // Round a positive request down to a representable mass, including at powers of two.
            return kg>amount?kg-kg*(1f/16777216f):kg;
        }
        void InvalidateItems(object data) {itemsDirty=true;}
        void IndexItems() {
            if(!itemsDirty)return;
            for(int i=0;i<populated.Count;i++) {
                populated[i].Items.Clear();
                populated[i].Mass=0f;
            }
            populated.Clear();contents.Clear();physicalKg=0;
            for(int i=0;i<hold.items.Count;i++) {
                var go=hold.items[i];
                var p=go!=null?go.GetComponent<Pickupable>():null;
                if(p==null || p.PrimaryElement==null) {
                    var element=go!=null?go.GetComponent<PrimaryElement>():null;
                    if(element!=null)physicalKg+=(double)element.Units*element.MassPerUnit;
                    continue;
                }
                float kg=p.FetchTotalAmount;
                physicalKg+=kg;
                if(p.KPrefabID==null)continue;
                Tag tag=p.KPrefabID.PrefabTag;
                ItemGroup group;
                if(!groups.TryGetValue(tag,out group))groups[tag]=group=new ItemGroup();
                if(group.Items.Count==0)populated.Add(group);
                group.Items.Add(p);group.Mass+=kg;contents.Add(p);
            }
            itemsDirty=false;
        }
        double HoldMassForTag(Tag tag) {
            IndexItems();
            ItemGroup group;
            return groups.TryGetValue(tag,out group)?group.Mass:0f;
        }
        float FreeHoldMassForTag(Tag tag,bool sweepOnly,int maxRank) {
            HoldStock stock;
            if(maxRank<0 || !balances.TryGetValue(tag,out stock))return 0f;
            return Math.Min(stock.Free(maxRank,sweepOnly),LimitKg(HoldMassForTag(tag)-stock.Reserved));
        }
        bool ReserveStock(HoldStock.Claim claim,Tag tag,float kg,FetchChore f,bool sweep) {
            HoldStock stock;
            return balances.TryGetValue(tag,out stock) && f.destination!=null &&
                claim.Reserve(stock,kg,DestMaxSourceRank(f.destination),sweep);
        }
        bool AllowedDelivery(HoldStock.Claim claim,FetchChore f,bool sweep) {
            return f!=null && f.destination!=null && OrderLease.StillAllowed(f,taskFilter,sweep) &&
                claim.Allows(DestMaxSourceRank(f.destination),sweep);
        }
        bool SendFromHold(FetchChore f,OrderLease gate,HoldStock.Claim claim,GameObject item,Tag tag,float kg,
            bool sweep,out GameObject itemRef,out float delivered) {
            itemRef=null;delivered=0;
            if(!OrderLease.Ready(f,gate) || !AllowedDelivery(claim,f,sweep))return false;
            var extracted=OrderLease.ExtractForDelivery(hold,item,tag,kg,f);
            if(extracted==null)return false;
            delivered=extracted.FetchTotalAmount;
            itemRef=extracted.gameObject;
            itemsDirty=true;
            if(!OrderLease.Deliver(f,gate,hold,extracted,delivered,kg,
                delegate {return AllowedDelivery(claim,f,sweep);}))return false;
            claim.Release(delivered);
            ClampTagStock(tag);
            ledgerDirty=true;
            return true;
        }
        // Try to match an active FetchChore against unreserved stock inside the Black Hole's void hold.
        internal bool TryMatchInHold(FetchChore f,float maxKg,bool sweepOnly,out Tag matchTag,out GameObject matchGo,out float takeKg,out string itemName) {
            matchTag=Tag.Invalid;matchGo=null;takeKg=0f;itemName=null;
            if(hold==null || hold.items.Count==0 || f==null || f.destination==null || f.destination==hold)return false;
            int maxRank=DestMaxSourceRank(f.destination);
            if(maxRank<0)return false;
            float choreRoom=Math.Min(maxKg,Math.Min(OrderLease.Room(f.destination),Math.Min(f.AmountWaitingToFetch(),f.originalAmount)));
            if(choreRoom<=0.0005f)return false;
            IndexItems();
            var choices=contents;
            if(f.criteria==FetchChore.MatchCriteria.MatchID && f.tags.Count==1) {
                foreach(Tag t in f.tags) {
                    ItemGroup group;
                    if(!groups.TryGetValue(t,out group))return false;
                    choices=group.Items;
                }
            }
            for(int i=0;i<choices.Count;i++) {
                var p=choices[i];
                if(p==null || p.storage!=hold || p.KPrefabID==null || p.PrimaryElement==null || p.FetchTotalAmount<=0.0005f)continue;
                if(!OrderLease.Matches(p,f))continue;
                Tag tag=p.KPrefabID.PrefabTag;
                float free=FreeHoldMassForTag(tag,sweepOnly,maxRank);
                if(free<=0.0005f)continue;
                float cap=Math.Min(choreRoom,Math.Min(free,p.FetchTotalAmount));
                if(p.OnTake==null) {
                    if(p.FetchTotalAmount>choreRoom+0.0001f || p.FetchTotalAmount>free+0.0001f)continue;
                    cap=p.FetchTotalAmount;
                } else {
                    float unit=p.PrimaryElement.MassPerUnit;
                    if(unit>0f && unit!=1f && cap<p.FetchTotalAmount)cap=(float)Math.Floor(cap/unit)*unit;
                }
                if(cap<=0.0005f)continue;
                matchTag=tag;matchGo=p.gameObject;takeKg=cap;itemName=OrderLease.ObjectName(p);
                return true;
            }
            return false;
        }
    }
}
