// Exercise the shared production selector. Replace only spatial queries and the route oracle.
using System;
using System.Collections.Generic;
namespace SingularitySupplier {
    sealed class WorldIndex {
        internal readonly Dictionary<Tag,List<Pickupable>> piles=new Dictionary<Tag,List<Pickupable>>();
        internal readonly List<Pickupable> marked=new List<Pickupable>();
        internal int Revision=1,sweepReads;
        internal List<Pickupable> Candidates(Tag t,bool byId,bool sweep) {
            if(sweep){sweepReads++;return marked;}
            List<Pickupable> list;piles.TryGetValue(t,out list);return list;
        }
        internal bool Open(int cell){return true;}
        internal static float CellDist(int a,int b){return Math.Abs(a-b);}
        internal bool Reaches(int start,int cell,int revision){return true;}
    }
    public sealed partial class SupplyDock {
        readonly WorldIndex index=new WorldIndex();
        WorldIndex field {get{return index;}}
        int SourceCell(Pickupable p){return 3;}
        static List<Pickupable> Blocked(int n) {
            var a=new List<Pickupable>();
            for(int i=0;i<n;i++)a.Add(new Pickupable(400){IsEntombed=true});
            return a;
        }
        Pickupable Choose(FetchChore f,int max,bool gather,bool sweep,out int used) {
            int budget=4096,pick;float kg;Pickupable p;
            demand.Begin(new List<FetchChore>{f},hold,taskFilter);
            bool found=PickSource(f,sweep,gather,1,5,DestMaxSourceRank(f.destination),400,400,max,
                ref budget,out p,out pick,out kg);
            used=4096-budget;
            Check(found==(p!=null) && used<=max && (!found || (kg>0 && pick==3)),"budget or selection");
            return p;
        }
        internal static void CheckSources() {
            var a=FetchChore.material;var b=new Tag("Basalt");
            int used;
            foreach(int max in new[]{256,512})foreach(bool gather in new[]{false,true}) {
                foreach(int n in new[]{max-1,max,max+1,1000}) {
                    var d=new SupplyDock();var f=new FetchChore();f.tags.Add(b);
                    var ok=new Pickupable(400);ok.KPrefabID.PrefabTag=b;
                    d.index.piles[a]=Blocked(n);
                    d.index.piles[b]=new List<Pickupable>{ok};
                    var p=d.Choose(f,max,gather,false,out used);
                    if(n<max)Check(p==ok,"last available slot");
                    else {
                        Check(p==null && used==max,"first budget");
                        Check(d.Choose(f,max,gather,false,out used)==ok,"resume at next material");
                    }
                }
                // Each tag and each order must make progress even with interleaved callers.
                var dock=new SupplyDock();var one=new FetchChore();var two=new FetchChore();
                one.tags.Add(b);two.tags.Add(b);
                dock.index.piles[a]=Blocked(max*2);
                dock.index.piles[b]=Blocked(max*2);
                var tail=new Pickupable(400);tail.KPrefabID.PrefabTag=b;
                dock.index.piles[b].Add(tail);
                for(int k=0;k<6;k++)foreach(var f in new[]{one,two}) {
                    var p=dock.Choose(f,max,gather,false,out used);
                    Check(k==5?p==tail:p==null,"independent cursors");
                }
                dock.index.piles[a].Clear();dock.index.piles[b].Clear();
                var small=new Pickupable(1);var large=new Pickupable(400);
                dock.index.piles[a].AddRange(new[]{small,large});
                Check(dock.Choose(one,max,gather,false,out used)==large,"prefer useful same-cell quantity");
                large.ReservedAmount=400;
                Check(dock.Choose(one,max,gather,false,out used)==small,"do not starve tail amounts");
                small.KPrefabID.marked=true;one.requiredTag=GameTags.Garbage;
                dock.index.marked.AddRange(Blocked(max));dock.index.marked.Add(small);
                Check(dock.Choose(one,max,gather,true,out used)==null,"marked first page");
                Check(dock.Choose(one,max,gather,true,out used)==small && dock.index.sweepReads==2,"single marked list");
            }
            var probe=new SupplyDock();var bin=Bin(6);
            var net=new Pickupable(400){storage=new Storage{allowItemRemoval=true,storageNetworkID=7}};
            net.storage.masterPriority.priority_value=5;
            probe.index.piles[a]=new List<Pickupable>{net};
            Check(probe.Choose(bin,512,true,false,out used)==null,"rank 10 cannot enter ordinary bin");
            Check(!OrderLease.Eligible(net,bin,false) && !OrderLease.MatchesSource(net,bin,false,true),"batch and rebind");
            var machine=new FetchChore();
            probe.demand.Begin(new List<FetchChore>{machine,bin},probe.hold,probe.taskFilter);
            Check(probe.demand.Total(net,false)==400,"do not inflate compatible machine demand");
            Check(probe.Choose(machine,256,false,false,out used)==net,"rank 10 still serves machine");
            net.ReservedAmount=400;
            Check(OrderLease.MatchesSource(net,machine,false,true),"own reservation");
            machine.destination.storageNetworkID=7;
            Check(!OrderLease.MatchesSource(net,machine,false,true),"network changed in flight");
            Console.WriteLine("OK sources: material rotation, per-pile resume, changed lists, same-cell quantity, sweep, rank and rebind");
        }
    }
}
