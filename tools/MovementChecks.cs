// Exercise the real per-tick controller without loading Unity.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine {
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) {this.x=x;this.y=y;this.z=z;}
        public static Vector3 operator-(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
        public float sqrMagnitude {get{return x*x+y*y+z*z;}}
    }
    static class Mathf {
        public static float Sqrt(float n){return (float)Math.Sqrt(n);}
        public static float Min(float a,float b){return Math.Min(a,b);}
        public static float Max(float a,float b){return Math.Max(a,b);}
        public static float Clamp(float n,float a,float b){return Min(b,Max(n,a));}
        public static float Lerp(float a,float b,float k){return a+(b-a)*k;}
    }
}
static class Grid {
    public static int PosToCell(Vector3 p){return (int)Math.Floor(p.y)*20+(int)Math.Floor(p.x);}
}
namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        const float TaskArriveRadius=0.42f,HomeArriveRadius=0.05f;
        Vector3 home;
        SupplyDock index;
        RouteField field;
        HashSet<int> walls=new HashSet<int>();
        int Revision=1;
        Vector3 Point(int c){return new Vector3(c%20+0.5f,c/20+0.5f,0);}
        bool Open(int c){return c>=0 && c<200 && !walls.Contains(c);}
        static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
        void Run(bool neutron,bool docking,int change) {
            index=this;
            field=new RouteField(20,10,0,20,Open);
            for(int y=0;y<7;y++)walls.Add(8+y*20);
            var path=new List<int>();
            Check(field.BuildSmooth(62,77,Revision,path) && path.Count>=3,"initial route");
            Vector3 pos=Point(62);home=Point(77);
            int next=0,version=Revision;
            float vx=0,vy=0,ax,travel;
            for(int tick=0;tick<1200;tick++) {
                if(tick==12 && change!=0) {
                    if(change==1)walls.Add(path[1]);
                    else for(int y=7;y<10;y++)walls.Add(8+y*20);
                    Revision++;
                }
                var result=AdvanceFlight(1f/60,neutron,docking,77,path,ref next,ref version,ref pos,ref vx,ref vy,out ax,out travel);
                Check(Open(Grid.PosToCell(pos)) && travel>=0 && travel<0.25f,"illegal step");
                if(result==FlightResult.Moving)continue;
                Check(change==2?result==FlightResult.Blocked:result==FlightResult.Arrived && Grid.PosToCell(pos)==77,"wrong outcome");
                return;
            }
            throw new Exception("flight timed out");
        }
        void RandomRoutes(bool neutron) {
            index=this;
            var random=new Random(111);
            var path=new List<int>();
            int reached=0;
            for(int caseId=0;caseId<2000;caseId++) {
                walls.Clear();
                for(int i=0;i<200;i++)
                    if(i%20==0 || i%20==19 || i<20 || i>=180 || random.Next(100)<22)walls.Add(i);
                walls.Remove(22);walls.Remove(177);
                field=new RouteField(20,10,0,20,Open);
                if(!field.BuildSmooth(22,177,Revision,path))continue;
                Vector3 pos=Point(22);
                int next=0,version=Revision;
                float vx=0,vy=0,ax,travel;
                for(int tick=0;tick<1200;tick++) {
                    int prev=Grid.PosToCell(pos);
                    var result=AdvanceFlight(1f/60,neutron,false,177,path,ref next,ref version,ref pos,ref vx,ref vy,out ax,out travel);
                    int cell=Grid.PosToCell(pos);
                    Check(Open(cell) && result!=FlightResult.Blocked,"blocked on static map");
                    if(cell%20!=prev%20 && cell/20!=prev/20)
                        Check(Open(prev/20*20+cell%20) && Open(cell/20*20+prev%20),"inertial corner cut");
                    if(result==FlightResult.Arrived){Check(cell==177,"arrival");reached++;break;}
                    Check(tick<1199,"random route timed out");
                }
            }
            Check(reached==1702,"random map coverage");
            Console.WriteLine("OK "+(neutron?"neutron":"main")+": "+reached+" reachable routes, no corner cuts");
        }
        static void Main() {
            CheckJumps();
            new SupplyDock().RandomRoutes(false);
            new SupplyDock().RandomRoutes(true);
            for(int change=0;change<3;change++) {
                new SupplyDock().Run(false,false,change);
                new SupplyDock().Run(false,true,change);
                new SupplyDock().Run(true,false,change);
            }
            Console.WriteLine("OK 9 movement cases: direct task, docking, neutron, later obstruction, no route");
        }
    }
}
