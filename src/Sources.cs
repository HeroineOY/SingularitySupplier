using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        // Only truncated searches need state. Keep offsets, never permissions, items or
        // reservations. All four ships advance the same order without pinning dead chores.
        sealed class SourceCursor {
            internal int NextTag,SweepOffset;
            internal Dictionary<Tag,int> offsets;
            internal int Offset(Tag tag,bool sweep) {
                if(sweep)return SweepOffset;
                int value;
                return offsets!=null && offsets.TryGetValue(tag,out value)?value:0;
            }
            internal void Save(Tag tag,bool sweep,int next,int offset) {
                if(sweep){SweepOffset=offset;return;}
                NextTag=next;
                if(offset!=0) {
                    if(offsets==null)offsets=new Dictionary<Tag,int>();
                    offsets[tag]=offset;
                } else if(offsets!=null)offsets.Remove(tag);
            }
        }
        readonly ConditionalWeakTable<FetchChore,SourceCursor> cursors=new ConditionalWeakTable<FetchChore,SourceCursor>();

        readonly DemandIndex demand=new DemandIndex();
        float Deficit(Pickupable p,bool sweepOnly,int maxRank,float orderNeed) {
            Tag tag=p.KPrefabID.PrefabTag;
            float amount=demand.Total(p,sweepOnly)-FreeHoldMassForTag(tag,sweepOnly,10);
            if(maxRank<10)amount=Math.Max(amount,orderNeed-FreeHoldMassForTag(tag,sweepOnly,maxRank));
            return amount;
        }

        bool PickSource(FetchChore f,bool sweep,bool gather,int start,int to,int maxRank,float limit,
            float need,int perOrder,ref int budget,out Pickupable best,out int pick,out float quantity) {
            best=null;pick=-1;quantity=0f;
            int count=f.tags.Count;
            if(count==0 || budget<=0 || limit<=0.0005f || maxRank<0)return false;
            SourceCursor cursor;
            cursors.TryGetValue(f,out cursor);
            int first=cursor==null || sweep?0:cursor.NextTag%count;
            int remaining=Math.Min(perOrder,budget);
            float bestCost=float.MaxValue;
            // Resume in the middle of the native tag set and wrap once, without copying it.
            for(int pass=0;pass<(first==0?1:2);pass++) {
                int ordinal=-1;
                foreach(Tag tag in f.tags) {
                    ordinal++;
                    if(pass==0 && ordinal<first)continue;
                    if(pass==1 && ordinal>=first)break;
                    var choices=index.Candidates(tag,f.criteria==FetchChore.MatchCriteria.MatchID,sweep);
                    int size=choices==null?0:choices.Count;
                    if(size>0) {
                        int offset=cursor==null?0:cursor.Offset(tag,sweep)%size;
                        int checks=Math.Min(size,remaining);
                        for(int i=0;i<checks;i++) {
                            var p=choices[(offset+i)%size];
                            if(p==null || !OrderLease.EligibleForRank(p,f,sweep,maxRank))continue;
                            int cell=SourceCell(p);
                            if(!index.Open(cell))continue;
                            float cost=WorldIndex.CellDist(start,cell)+WorldIndex.CellDist(to,cell)*(gather?0.25f:1f);
                            if(cost>bestCost || (cost==bestCost && cell!=pick))continue;
                            if(cell==pick && (quantity>=limit || p.UnreservedFetchAmount<=quantity))continue;
                            float kg=gather?OrderLease.ClampScoop(p,Math.Min(limit,Deficit(p,sweep,maxRank,need))):
                                OrderLease.Quantity(p,f,limit);
                            if(kg<=0.0005f || (cell==pick && kg<=quantity))continue;
                            if(cell!=pick && !field.Reaches(start,cell,index.Revision))continue;
                            best=p;pick=cell;quantity=kg;bestCost=cost;
                        }
                        remaining-=checks;budget-=checks;
                        if(remaining==0) {
                            if(checks<size || (!sweep && count>1)) {
                                if(cursor==null){cursor=new SourceCursor();cursors.Add(f,cursor);}
                                cursor.Save(tag,sweep,(ordinal+1)%count,checks<size?(offset+checks)%size:0);
                            }
                            return best!=null;
                        }
                    }
                    // All sweep tags share the same list of marked items.
                    if(sweep)return best!=null;
                }
            }
            return best!=null;
        }
    }
}
