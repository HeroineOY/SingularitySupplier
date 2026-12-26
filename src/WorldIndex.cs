using System;
using System.Collections.Generic;
using UnityEngine;

namespace SingularitySupplier {
    // Scene partitioner queries include ground items that a dupe cannot currently reach.
    // Snapshots contain no worker-specific path data. Revalidate every selection on use.
    internal sealed class WorldIndex {
        static readonly Dictionary<int,WorldIndex> worlds=new Dictionary<int,WorldIndex>();
        readonly GameScenePartitioner partition;
        RouteField field;
        readonly int ox,oy,w,h;
        internal readonly int id;
        int clients;
        public int Revision {get;private set;}
        readonly Dictionary<Tag,List<Pickupable>> byId=new Dictionary<Tag,List<Pickupable>>();
        readonly Dictionary<Tag,List<Pickupable>> byTag=new Dictionary<Tag,List<Pickupable>>();
        readonly Dictionary<Tag,int> tagEpoch=new Dictionary<Tag,int>();
        readonly List<Pickupable> all=new List<Pickupable>();
        readonly List<Pickupable> marked=new List<Pickupable>();
        readonly List<ScenePartitionerEntry> buffer=new List<ScenePartitionerEntry>();
        readonly List<FetchChore> orders=new List<FetchChore>();
        readonly List<Chore> emptyOrders=new List<Chore>();
        double nextEmpty=-1;
        int parentId=-1,itemEpoch=1;
        double nextSources=-1,nextJobs=-1,queryTime;
        internal static float CellDist(int a,int b) {
            int w=Grid.WidthInCells;
            int dx=a%w-b%w,dy=a/w-b/w;
            return Mathf.Sqrt(dx*dx+dy*dy);
        }
        internal static WorldIndex Attach(int id) {
            WorldIndex index;
            if(!worlds.TryGetValue(id,out index) || index.partition!=GameScenePartitioner.Instance)
                worlds[id]=index=new WorldIndex(id);
            index.clients++;
            return index;
        }
        WorldIndex(int worldId) {
            id=worldId;
            var world=ClusterManager.Instance.GetWorld(id);
            ox=world.WorldOffset.x;oy=world.WorldOffset.y;w=world.WorldSize.x;h=world.WorldSize.y;
            partition=GameScenePartitioner.Instance;
            partition.AddGlobalLayerListener(partition.solidChangedLayer,Changed);
            partition.AddGlobalLayerListener(partition.fogOfWarChangedLayer,Changed);
            partition.AddGlobalLayerListener(partition.placeableChangedLayer,Changed);
            partition.AddGlobalLayerListener(partition.pickupablesChangedLayer,PickupChanged);
        }
        void Changed(int cell,object data){
            if(!Grid.IsValidCell(cell)||Grid.WorldIdx[cell]==id)Revision++;
        }
        void PickupChanged(int cell,object data){
            if(!Grid.IsValidCell(cell)||Grid.WorldIdx[cell]==id)dirty=true;
        }
        internal static void MarkSweepDirty(Clearable c) {
            if(c==null)return;
            int cell=Grid.PosToCell(c);
            if(!Grid.IsValidCell(cell))return;
            WorldIndex index;
            if(worlds.TryGetValue(Grid.WorldIdx[cell],out index)){index.dirty=true;index.earliest=0;}
        }
        bool dirty;
        double earliest;
        public void Detach(){
            if(--clients>0)return;
            WorldIndex current;
            if(worlds.TryGetValue(id,out current)&&current==this)worlds.Remove(id);
            if(partition!=null && partition==GameScenePartitioner.Instance) {
                partition.RemoveGlobalLayerListener(partition.solidChangedLayer,Changed);
                partition.RemoveGlobalLayerListener(partition.fogOfWarChangedLayer,Changed);
                partition.RemoveGlobalLayerListener(partition.placeableChangedLayer,Changed);
                partition.RemoveGlobalLayerListener(partition.pickupablesChangedLayer,PickupChanged);
            }
        }
        public bool Open(int c) {
            return Grid.IsValidCell(c) && Grid.WorldIdx[c]==id && Grid.Visible[c]>0 &&
                (!Grid.Solid[c] || Grid.Foundation[c] || Grid.HasDoor[c] ||
                 Grid.Objects[c,(int)ObjectLayer.FoundationTile]!=null ||
                 Grid.Objects[c,(int)ObjectLayer.Building]!=null);
        }
        public RouteField Routes {
            get {
                if(field==null)field=new RouteField(w,h,oy*Grid.WidthInCells+ox,Grid.WidthInCells,Open);
                return field;
            }
        }
        void Gather(ScenePartitionerLayer layer) {
            buffer.Clear();
            partition.GatherEntries(ox,oy,w,h,layer,buffer);
        }
        void GatherLocal(int center,float radius,ScenePartitionerLayer layer) {
            int x=center%Grid.WidthInCells,y=center/Grid.WidthInCells,r=Mathf.CeilToInt(radius);
            int left=Math.Max(ox,x-r),bottom=Math.Max(oy,y-r);
            int width=Math.Min(ox+w,x+r+1)-left,height=Math.Min(oy+h,y+r+1)-bottom;
            buffer.Clear();
            if(width>0 && height>0)partition.GatherEntries(left,bottom,width,height,layer,buffer);
        }
        internal void NearbySources(int center,float radius,List<Pickupable> found) {
            found.Clear();
            for(int layer=0;layer<2;layer++) {
                GatherLocal(center,radius,layer==0?partition.pickupablesLayer:partition.storedPickupablesLayer);
                for(int i=0;i<buffer.Count;i++) {
                    var p=buffer[i].obj as Pickupable;
                    if(p==null || p.KPrefabID==null)continue;
                    int c=p.storage!=null?Grid.PosToCell(p.storage):p.GetCell();
                    if(Open(c) && CellDist(center,c)<=radius)found.Add(p);
                }
            }
            buffer.Clear();
        }
        internal void NearbyOrders(int center,float radius,List<FetchChore> found) {
            found.Clear();
            GatherLocal(center,radius,partition.fetchChoreLayer);
            for(int i=0;i<buffer.Count;i++) {
                var f=buffer[i].obj as FetchChore;
                if(f==null || f.isNull || f.isComplete || f.destination==null || !(f.provider is GlobalChoreProvider))continue;
                int c=Grid.PosToCell(f.destination);
                if(Open(c) && CellDist(center,c)<=radius && OrderLease.Manual(f))found.Add(f);
            }
            buffer.Clear();
            found.Sort(Compare);
        }
        internal static int Compare(Chore a,Chore b) {
            int cmp=b.masterPriority.priority_class.CompareTo(a.masterPriority.priority_class);
            if(cmp==0)cmp=b.masterPriority.priority_value.CompareTo(a.masterPriority.priority_value);
            if(cmp==0)cmp=b.choreType.priority.CompareTo(a.choreType.priority);
            return cmp==0?a.id.CompareTo(b.id):cmp;
        }
        public List<Chore> EmptyOrders(int parent) {
            double now=GameClock.Instance.GetTimeAsDouble();
            if(parent!=parentId || now>=nextEmpty) {
                nextEmpty=now+0.65;parentId=parent;
                emptyOrders.Clear();
                var provider=GlobalChoreProvider.Instance;
                List<Chore> chores;
                if(provider!=null && provider.choreWorldMap.TryGetValue(parent,out chores)) {
                    var type=Db.Get().ChoreTypes.EmptyStorage;
                    foreach(var c in chores) {
                        if(c==null || c.choreType!=type || c.isNull || c.isComplete || c.gameObject==null)continue;
                        int cell=Grid.PosToCell(c.gameObject);
                        if(Grid.IsValidCell(cell) && Grid.WorldIdx[cell]==id)emptyOrders.Add(c);
                    }
                    emptyOrders.Sort(Compare);
                }
            }
            return emptyOrders;
        }
        public List<FetchChore> Orders(int parentWorldId=-1) {
            double now=GameClock.Instance.GetTimeAsDouble();
            if(now>=nextJobs){
                orders.Clear();
                // Use this world's native fetch layer, then restrict it to global manual orders.
                Gather(partition.fetchChoreLayer);
                for(int i=0;i<buffer.Count;i++) {
                    var f=buffer[i].obj as FetchChore;
                    if(f!=null && !f.isNull && !f.isComplete && f.destination!=null && f.provider is GlobalChoreProvider &&
                       OrderLease.Manual(f))
                        orders.Add(f);
                }
                buffer.Clear();
                orders.Sort(Compare);nextJobs=now+0.65;
            }
            queryTime=now;
            return orders;
        }
        void RefreshSources(double now) {
            if(now>=nextSources || (dirty && now>=earliest)) {
                nextSources=now+4;earliest=now+1;dirty=false;
                all.Clear();marked.Clear();
                foreach(var list in byId.Values)list.Clear();
                // Lazy per-tag invalidation avoids rescanning all world items for inactive tags.
                itemEpoch++;
                AddItems(partition.pickupablesLayer); AddItems(partition.storedPickupablesLayer);
                buffer.Clear();
            }
        }
        void AddItems(ScenePartitionerLayer layer) {
            Gather(layer);
            for(int i=0;i<buffer.Count;i++){
                var p=buffer[i].obj as Pickupable;
                if(p==null || p.KPrefabID==null)continue;
                List<Pickupable> list;
                Tag tag=p.KPrefabID.PrefabTag;
                if(!byId.TryGetValue(tag,out list))byId[tag]=list=new List<Pickupable>();
                list.Add(p);all.Add(p);
                if(p.KPrefabID.HasTag(GameTags.Garbage))marked.Add(p);
            }
        }
        void Collect(Tag tag,List<Pickupable> list) {
            list.Clear();
            for(int i=0;i<all.Count;i++) {
                var p=all[i];
                if(p!=null && p.KPrefabID!=null && p.KPrefabID.HasTag(tag))list.Add(p);
            }
        }
        public List<Pickupable> Candidates(Tag tag,bool matchId,bool sweep){
            RefreshSources(queryTime);
            if(sweep)return marked;
            List<Pickupable> list;
            if(matchId) {byId.TryGetValue(tag,out list);return list;}
            int ep;
            if(!byTag.TryGetValue(tag,out list)) {
                byTag[tag]=list=new List<Pickupable>();
                Collect(tag,list);
                tagEpoch[tag]=itemEpoch;
            } else if(!tagEpoch.TryGetValue(tag,out ep) || ep!=itemEpoch) {
                Collect(tag,list);
                tagEpoch[tag]=itemEpoch;
            }
            return list;
        }
    }
}
