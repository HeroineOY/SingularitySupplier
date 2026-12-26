using System;

namespace SingularitySupplier {
    // One balance per prefab. Each reservation owns exact source ranks, including
    // the sweep flag that native Storage strips when stacks are merged.
    internal sealed class HoldStock {
        internal const int Ranks=11;
        const int Buckets=Ranks*2;
        readonly double[] stock=new double[Buckets],reserved=new double[Buckets];
        internal double Reserved {get;private set;}
        internal double Total {get;private set;}

        internal void Add(int rank,double kg,bool sweep) {
            if(rank<0 || rank>=Ranks || !(kg>0) || double.IsInfinity(kg))return;
            stock[rank+(sweep?Ranks:0)]+=kg;
            Total+=kg;
        }
        internal double At(int rank,bool sweep){return stock[rank+(sweep?Ranks:0)];}
        internal void MarkSweep(int rank,double kg) {
            if(rank<0 || rank>=Ranks || !(kg>0))return;
            kg=Math.Min(kg,stock[rank]);
            stock[rank]-=kg;stock[rank+Ranks]+=kg;
        }
        internal float Free(int maxRank,bool sweepOnly) {
            double free=0;
            for(int r=Math.Min(maxRank,10);r>=0;r--) {
                if(!sweepOnly)free+=stock[r]-reserved[r];
                free+=stock[r+Ranks]-reserved[r+Ranks];
            }
            return (float)Math.Max(0,free);
        }
        // Partial flushes must retain every outstanding claim. Unknown stock from
        // old saves can serve machines, never a priority-restricted storage bin.
        internal void Reconcile(double physical) {
            if(physical>Total) {Add(10,physical-Total,false);return;}
            double excess=Total-physical;
            for(int i=0;i<Buckets && excess>0;i++) {
                int k=i<Ranks?i+Ranks:i-Ranks;
                double cut=Math.Min(excess,stock[k]-reserved[k]);
                stock[k]-=cut;Total-=cut;excess-=cut;
            }
        }

        internal sealed class Claim {
            readonly double[] parts=new double[Buckets];
            HoldStock owner;
            internal bool Reserve(HoldStock from,float kg,int maxRank,bool sweepOnly) {
                if(owner!=null || from==null || !(kg>0.0005f) || float.IsInfinity(kg))return false;
                owner=from;
                double need=kg;
                for(int pass=sweepOnly?1:0;pass<2;pass++) {
                    for(int r=Math.Min(maxRank,10);r>=0 && need>0;r--) {
                        int i=pass*Ranks+r;
                        double part=Math.Min(need,from.stock[i]-from.reserved[i]);
                        parts[i]=part;from.reserved[i]+=part;from.Reserved+=part;need-=part;
                    }
                }
                if(need<=0.00001)return true;
                Release();return false;
            }
            internal bool Allows(int maxRank,bool sweepOnly) {
                if(owner==null)return false;
                for(int i=0;i<Buckets;i++)
                    if(parts[i]>0 && (i%Ranks>maxRank || (sweepOnly && i<Ranks)))return false;
                return true;
            }
            internal void Release(double delivered=0) {
                if(owner==null)return;
                for(int pass=0;pass<2;pass++)for(int r=10;r>=0;r--) {
                    int i=pass*Ranks+r;
                    double part=parts[i];
                    if(part<=0)continue;
                    double used=Math.Min(delivered,part);
                    owner.stock[i]-=used;owner.Total-=used;delivered-=used;
                    owner.reserved[i]-=part;owner.Reserved-=part;
                    parts[i]=0;
                }
                owner=null;
            }
        }
    }
}
