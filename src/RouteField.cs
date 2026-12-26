using System;
using System.Collections.Generic;

namespace SingularitySupplier {
    // Lazily expanded, bounded 8-way breadth-first tree. Internal coordinates use
    // the current world's rectangle; external cell IDs always use the global stride.
    internal sealed class RouteField {
        readonly int width,height,origin,stride;
        readonly int[] parent,queue,stamp;
        readonly Func<int,bool> open;
        int root=-1,serial,head,tail,version;
        public RouteField(int width,int height,int origin,int stride,Func<int,bool> open) {
            this.width=width;this.height=height;this.origin=origin;this.stride=stride;this.open=open;
            parent=new int[width*height];queue=new int[parent.Length];stamp=new int[parent.Length];
        }
        int Local(int c) {
            int n=c-origin;
            if(n<0 || n%stride>=width || n/stride>=height)return -1;
            return n/stride*width+n%stride;
        }
        int Cell(int i){return origin+i/width*stride+i%width;}
        public void Invalidate(){root=-1;}
        public bool PathOpen(int start,List<int> route,int waypoint) {
            if(!open(start))return false;
            for(int i=waypoint;i<route.Count;i++) {
                if(!LineOpen(start,route[i]))return false;
                start=route[i];
            }
            return true;
        }
        public bool LineOpen(int start,int goal) {
            if(Local(start)<0 || Local(goal)<0 || !open(goal))return false;
            int dx=goal%stride-start%stride,dy=goal/stride-start/stride;
            int steps=Math.Max(Math.Abs(dx),Math.Abs(dy)),last=start;
            for(int i=1;i<=steps;i++) {
                int next=start+(int)Math.Round((double)dx*i/steps)+stride*(int)Math.Round((double)dy*i/steps);
                int sx=next%stride-last%stride,sy=next/stride-last/stride;
                if(!open(next))return false;
                if(sx!=0 && sy!=0 && (!open(last+sx) || !open(last+sy*stride)))return false;
                last=next;
            }
            return true;
        }
        public bool Reaches(int start,int goal,int revision) {
            int a=Local(start),b=Local(goal);
            if(a<0 || b<0 || !open(goal))return false;
            if(start==goal)return true;
            // A BFS prefix certifies connectivity for every pair of visited cells.
            // Only Build needs parent pointers rooted at this particular start.
            bool visited=root>=0 && version==revision && stamp[a]==serial && open(Cell(root));
            if(visited) {
                if(stamp[b]==serial)return true;
                if(head==tail)return false;
            }
            if(LineOpen(start,goal))return true;
            return Search(visited?root:a,b,revision);
        }
        bool Search(int a,int b,int revision) {
            if(root!=a || version!=revision) {
                version=revision;root=a;
                if(++serial==int.MaxValue){Array.Clear(stamp,0,stamp.Length);serial=1;}
                stamp[a]=serial;parent[a]=-1;queue[0]=a;head=0;tail=1;
            }
            while(stamp[b]!=serial && head<tail) {
                int i=queue[head++],x=i%width,y=i/width;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++) {
                    if(x+dx<0 || x+dx>=width || y+dy<0 || y+dy>=height)continue;
                    int next=i+dy*width+dx;
                    if(stamp[next]==serial || !open(Cell(next)))continue;
                    if(dx!=0 && dy!=0 && (!open(Cell(i+dx)) || !open(Cell(i+dy*width))))continue;
                    parent[next]=i;stamp[next]=serial;queue[tail++]=next;
                }
            }
            return stamp[b]==serial;
        }
        public bool Build(int start,int goal,int revision,List<int> result) {
            result.Clear();
            // Keep unobstructed horizontal and vertical flight level. In open
            // spaces a BFS tie would otherwise introduce unnecessary diagonals.
            if(Local(start)<0 || Local(goal)<0 || !open(goal))return false;
            int dx=goal%stride-start%stride,dy=goal/stride-start/stride;
            int steps=Math.Max(Math.Abs(dx),Math.Abs(dy)),last=start;
            for(int i=1;i<=steps;i++) {
                int next=start+(int)Math.Round((double)dx*i/steps)+stride*(int)Math.Round((double)dy*i/steps);
                int sx=next%stride-last%stride,sy=next/stride-last/stride;
                if(!open(next) || (sx!=0 && sy!=0 && (!open(last+sx) || !open(last+sy*stride))))break;
                result.Add(next);last=next;
            }
            if(last==goal)return true;
            result.Clear();
            if(!Search(Local(start),Local(goal),revision))return false;
            for(int i=Local(goal);parent[i]>=0;i=parent[i]) result.Add(Cell(i));
            result.Reverse();
            return true;
        }
        // String-pulled waypoints for smooth classic-UFO flight arcs without grid stair-stepping.
        // Uses direct-goal check + exponential/binary lookahead to stay O(L log L) on long detours.
        public bool BuildSmooth(int start,int goal,int revision,List<int> result) {
            result.Clear();
            if(LineOpen(start,goal)) {
                if(start!=goal)result.Add(goal);
                return true;
            }
            int a=Local(start),b=Local(goal);
            if(a<0 || b<0 || !open(goal) || !Search(a,b,revision))return false;
            for(int i=b;parent[i]>=0;i=parent[i])result.Add(Cell(i));
            result.Reverse();
            int write=0,anchor=start,idx=0,count=result.Count;
            while(idx<count) {
                int far=idx;
                if(idx>0 && LineOpen(anchor,result[count-1])) {
                    far=count-1;
                } else {
                    int lo=idx,hi=count-1;
                    // Quick exponential probe followed by binary search on the open horizon.
                    int step=1;
                    while(lo+step<hi && LineOpen(anchor,result[lo+step])) { lo+=step; step<<=1; }
                    hi=Math.Min(hi,lo+step);
                    while(lo<hi) {
                        int mid=(lo+hi+1)>>1;
                        if(LineOpen(anchor,result[mid]))lo=mid;
                        else hi=mid-1;
                    }
                    far=lo;
                }
                int pick=result[far];
                result[write++]=pick;
                anchor=pick;
                idx=far+1;
            }
            if(write<count)result.RemoveRange(write,count-write);
            return true;
        }
    }
}
