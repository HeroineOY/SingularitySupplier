using System;
using System.Collections.Generic;

namespace SingularitySupplier {
    // One synchronous planning pass. No permission or reservation is carried between passes.
    internal sealed class DemandIndex {
        struct Need {
            internal FetchChore Order;
            internal bool Sweep;
            internal float Kg;
            internal int MaxRank;
        }
        readonly Dictionary<Tag,List<Need>> byId=new Dictionary<Tag,List<Need>>();
        readonly List<List<Need>> populated=new List<List<Need>>();
        readonly List<Need> categories=new List<Need>();
        readonly Dictionary<Pickupable,float> regular=new Dictionary<Pickupable,float>(),marked=new Dictionary<Pickupable,float>();
        List<FetchChore> orders;
        Storage exclude;
        Func<string,bool> enabled;
        bool built;

        internal void Begin(List<FetchChore> jobs,Storage hold,Func<string,bool> filter) {
            orders=jobs;exclude=hold;enabled=filter;
            Reset();
        }
        internal void Reset() {
            if(!built)return;
            foreach(var list in populated)list.Clear();
            populated.Clear();categories.Clear();regular.Clear();marked.Clear();
            built=false;
        }
        void Build() {
            built=true;
            foreach(var f in orders) {
                bool sweep;
                if(f==null || f.destination==exclude || !OrderLease.AllowsChore(f,enabled,out sweep) || !OrderLease.Ready(f,null))continue;
                float kg=Math.Min(OrderLease.Room(f.destination),Math.Min(f.AmountWaitingToFetch(),f.originalAmount));
                if(!(kg>0.0005f))continue;
                var row=new Need{Order=f,Sweep=sweep,Kg=kg,MaxRank=SupplyDock.DestMaxSourceRank(f.destination)};
                // A bin accepting hundreds of IDs is cheaper to test once as a broad order.
                if(f.criteria!=FetchChore.MatchCriteria.MatchID || f.tags.Count>16) {categories.Add(row);continue;}
                foreach(Tag tag in f.tags) {
                    List<Need> list;
                    if(!byId.TryGetValue(tag,out list))byId[tag]=list=new List<Need>();
                    if(list.Count==0)populated.Add(list);
                    list.Add(row);
                }
            }
        }
        static float Sum(List<Need> rows,Pickupable p,bool sweep,int rank) {
            float kg=0;
            foreach(var row in rows) {
                if(row.Sweep!=sweep || rank>row.MaxRank)continue;
                var f=row.Order;
                if(p.storage!=f.destination && FetchManager.IsFetchablePickup(p,f,f.destination))kg+=row.Kg;
            }
            return kg;
        }
        // Caller has already checked EligibleSource. Two stacks of the same prefab can
        // have different forbidden tags, allowed chores, source priorities or networks.
        internal float Total(Pickupable p,bool sweep) {
            if(!built)Build();
            var cache=sweep?marked:regular;
            float kg;
            if(cache.TryGetValue(p,out kg))return kg;
            int rank=SupplyDock.SourcePriorityRank(p);
            kg=Sum(categories,p,sweep,rank);
            List<Need> rows;
            if(byId.TryGetValue(p.KPrefabID.PrefabTag,out rows))kg+=Sum(rows,p,sweep,rank);
            cache[p]=kg;
            return kg;
        }
    }
}
