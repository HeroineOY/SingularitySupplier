// Minimal ONI types for exercising the real VoidHold and HoldStock implementations.
using System;
using System.Collections.Generic;
using UnityEngine;

#pragma warning disable 0649
namespace KSerialization { sealed class Serialize:Attribute{} }
class PriorityScreen { public enum PriorityClass {low,basic,high} }
class PrioritySetting {
    public PriorityScreen.PriorityClass priority_class=PriorityScreen.PriorityClass.basic;
    public int priority_value=6;
}
class Mathf { public static int Clamp(int n,int a,int b){return Math.Min(b,Math.Max(a,n));} }

namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        List<string> sweepKeys=new List<string>(),rankKeys=new List<string>();
        List<float> sweepVals=new List<float>(),rankVals=new List<float>();
        List<int> rankBuckets=new List<int>();
        readonly Storage hold=new Storage();
        bool store=true;
        readonly Func<string,bool> taskFilter;
        SupplyDock(){taskFilter=Enabled;}
        bool Enabled(string id){return store || id!="StorageFetch";}
        static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
        void Add(float kg,int rank,bool marked) {
            var p=new Pickupable(kg);
            hold.Store(p.gameObject,true,false,false,false);
            RecordHoldIn(FetchChore.material,rank,kg,marked);
        }
        static FetchChore Bin(int rank) {
            var f=new FetchChore{choreType=Db.Get().StorageFetch};
            f.destination.ShouldOnlyTransferFromLowerPriority=true;
            f.destination.masterPriority.priority_value=rank;
            return f;
        }
        internal static void CheckHold() {
            CheckIndex();
            var d=new SupplyDock();
            var t=FetchChore.material;
            d.Add(400,8,false);d.SyncHoldLists();d.LoadHoldLists();
            var f=Bin(6);
            Tag tag;GameObject item;float kg;string name;
            Check(!d.TryMatchInHold(f,400,false,out tag,out item,out kg,out name),"Load 8 -> 6");
            d=new SupplyDock();d.Add(400,5,false);
            Check(d.TryMatchInHold(f,400,false,out tag,out item,out kg,out name),"5 -> 6");
            var gate=OrderLease.Claim(f);
            Check(d.ReserveStock(d.cargoClaim,t,kg,f,false),"reserve");
            f.destination.masterPriority.priority_value=4;
            GameObject sent;float delivered;
            Check(!d.SendFromHold(f,gate,d.cargoClaim,item,t,kg,false,out sent,out delivered),"priority drop during flight");
            f.destination.masterPriority.priority_value=6;
            d.store=false;
            Check(!d.SendFromHold(f,gate,d.cargoClaim,item,t,kg,false,out sent,out delivered),"storage disabled during flight");
            d.store=true;
            d.hold.onRemove=delegate {f.destination.masterPriority.priority_value=4;};
            Check(!d.SendFromHold(f,gate,d.cargoClaim,item,t,kg,false,out sent,out delivered) &&
                d.hold.MassStored()==400 && f.destination.MassStored()==0,"priority changed in Remove");
            d.cargoClaim.Release();
            d=new SupplyDock();
            d.Add(20,0,true);d.Add(80,7,false);
            f=Bin(2);gate=OrderLease.Claim(f);
            Check(d.ReserveStock(d.cargoClaim,t,10,f,false),"normal use of swept stock");
            Check(d.SendFromHold(f,gate,d.cargoClaim,null,t,10,false,out sent,out delivered),"merged transfer");
            d.SyncHoldLists();d.LoadHoldLists();
            Check(d.FreeHoldMassForTag(t,true,8)==10 && d.FreeHoldMassForTag(t,false,8)==90,"sweep accounting across load");
            var c=new HoldStock.Claim();
            Check(d.ReserveStock(c,t,10,Bin(2),true),"reserve sweep");
            Check(!d.ReserveStock(d.batchClaim,t,1,Bin(2),false),"cannot reserve twice");
            Check(d.ReserveStock(d.cargoClaim,t,80,Bin(9),false),"reserve high rank");
            Check(!d.cargoClaim.Allows(6,false) && d.TotalReservedInHold()==90,"independent ranks");
            c.Release();d.cargoClaim.Release();
            Check(d.TotalReservedInHold()==0 && d.FreeHoldMassForTag(t,true,8)==10,"release without drift");
            Console.WriteLine("OK VoidHold: save/load, priority, filter changes, concurrent reservations, mixed sweep stock");
        }
        static void CheckIndex() {
            var d=new SupplyDock();
            var orders=new List<FetchChore>();
            for(int n=0;n<200;n++) {
                var bin=Bin(6);
                if(n>0)bin.tags=new HashSet<Tag>{new Tag("other"+n)};
                orders.Add(bin);
            }
            var index=new DemandIndex();
            var source=new Pickupable(400){storage=new Storage{allowItemRemoval=true}};
            source.storage.masterPriority.priority_value=5;
            index.Begin(orders,d.hold,d.Enabled);
            FetchManager.checks=0;
            for(int n=0;n<1000;n++)Check(index.Total(source,false)==400,"cached demand");
            Check(FetchManager.checks==1,"index must skip unrelated IDs and cache repeated lookups");
            var high=new Pickupable(400){storage=new Storage{allowItemRemoval=true}};
            Check(index.Total(high,false)==0,"same tag, different source priority");
            orders[0].destination.automatable=new Automatable();
            index.Begin(orders,d.hold,d.Enabled);
            Check(index.Total(source,false)==0,"refresh after manual access revoked");
            var category=Bin(7);
            category.criteria=FetchChore.MatchCriteria.MatchTag;category.tagsFirst=FetchChore.material;
            orders.Add(category);index.Begin(orders,d.hold,d.Enabled);
            Check(index.Total(source,false)==400 && index.Total(source,true)==0,"category and sweep isolation");
            d.Add(30,0,false);
            Check(d.HoldMassForTag(FetchChore.material)==30 && d.rankKeys.Count==0,"defer save lists");
            d.hold.items[0].p.FetchTotalAmount=25;
            d.InvalidateItems(null);
            Check(d.HoldMassForTag(FetchChore.material)==25,"storage event invalidates mass");
            Console.WriteLine("OK demand index: 200 distinct IDs, 1000 repeated lookups, 1 native match; priority and toggle isolation");
        }
    }
}
