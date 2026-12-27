using System;
using System.Collections.Generic;
using UnityEngine;

// Compiled with the same grid, flight and vector stubs as MovementChecks.
namespace SingularitySupplier {
    public sealed partial class SupplyDock {
        enum Leg { Gather, Deliver }
        Leg leg;
        sealed class NeutronUnit {
            public bool valid=true;
            public bool ValidJob(){return valid;}
        }
        int id=2;
        float tonnes=10f;
        bool teleportEnabled=true,working=true,waiting=false,tripped=false,flushRequested=false,allowed=true;
        double joules=50000,unpaid=0;
        int debits;
        bool EnabledByBuilding(){return working;}
        bool ValidJob(){return allowed;}
        bool ValidGather(int world){return allowed && world==id;}
        SupplyDock gameObject {get{return this;}}
        int GetMyParentWorldId(){return id;}
        void Debit(double cost){debits++;joules-=cost;}

        void Trial(int scenario,bool star) {
            index=this;
            leg=scenario%2==0?Leg.Gather:Leg.Deliver;
            field=new RouteField(20,10,0,20,Open);
            int target=scenario==2?64:78;
            Vector3 pos=Point(62),vis=pos,damp=Point(1);
            var unit=star?new NeutronUnit():null;
            var path=new List<int>();
            if(scenario==12)walls.Add(68);
            Check(field.BuildSmooth(62,target,Revision,path),"initial jump route");
            double route=0;
            Vector3 prev=pos;
            foreach(int cell in path){route+=Math.Sqrt((Point(cell)-prev).sqrMagnitude);prev=Point(cell);}
            const float dt=1f/60;
            if(scenario==1)teleportEnabled=false;
            if(scenario==3)waiting=true;
            if(scenario==4)joules=1;
            for(int tick=1;tick<=120;tick++) {
                var state=StepJump(jump,unit,dt,target,path,0,10,ref pos,ref vis,ref damp);
                if(tick<120 || (scenario>=1 && scenario<=4))Check(state==JumpResult.Fly,"premature jump");
                else Check(state==JumpResult.Winding,"did not wind");
            }
            if(scenario>=1 && scenario<=4) {
                Check(!jump.active && debits==0 && Grid.PosToCell(pos)==62,"should keep flying");
                return;
            }
            JumpResult result=JumpResult.Winding;
            int frames=0;
            while(result==JumpResult.Winding && frames<100) {
                if(++frames==12)switch(scenario) {
                    case 5: teleportEnabled=false;break;
                    case 6: walls.Add(68);break;
                    case 7: walls.Add(target);break;
                    case 8: allowed=false;if(star)unit.valid=false;break;
                    case 9: waiting=true;break;
                    case 10: id++;break;
                    case 11: joules=0.1;break;
                    case 13: unpaid=1;break;
                    case 14: tonnes=0;break;
                    case 15: working=false;break;
                    case 16: flushRequested=true;break;
                    case 17: tripped=true;break;
                }
                Check(Grid.PosToCell(pos)==62 && debits==0,"moved before commit");
                result=StepJump(jump,unit,dt,target,path,0,10,ref pos,ref vis,ref damp);
            }
            Check(!jump.active && jump.flying==0,"leftover clock");
            if(scenario==0 || scenario==12) {
                Check(result==JumpResult.Landed && Grid.PosToCell(pos)==target && (vis-pos).sqrMagnitude==0 &&
                    damp.sqrMagnitude==0 && jump.snap && debits==1,"landing");
                Check(Math.Abs(50000-joules-Balance.Travel(route)*Balance.Rate(10))<0.001,"travel charge");
                Check(frames==(star?36:51),"duration");
            } else {
                bool invalid=scenario==7 || scenario==8 || scenario==10;
                Check(result==(invalid?JumpResult.Invalid:JumpResult.Fly) && debits==0 && Grid.PosToCell(pos)==62,"cancel "+scenario);
            }
        }
        internal static void CheckJumps() {
            for(int i=0;i<3;i++) {
                var spin=new Balance.Spin();spin.Init(i);
                float initial=spin.pole;
                for(int tick=0;tick<60;tick++)spin.Advance(1f/60f,0f,i,false,0,0);
                Check(Math.Abs(initial-spin.pole-150-i*9)<0.001f,"independent spin");
                float saved=spin.surface;
                spin.Advance(0f,0f,i,false,0,0);
                Check(saved==spin.surface,"pause");
                foreach(float bearing in new[]{-179f,-90f,0f,90f,179f}) {
                    float before=spin.pole;
                    spin.Advance(0.01f,0,i,true,0.32f,bearing);
                    Check(Math.Abs(before-spin.pole)<=180.001f && Math.Abs(Math.Sin((spin.pole-bearing)*Math.PI/360))<0.0001,"north lock");
                    float fixedPole=spin.pole,inner=spin.surface;
                    spin.Advance(0.1f,0,i,true,0.74f,bearing);
                    Check(fixedPole==spin.pole && inner!=spin.surface,"surface must rotate while locked");
                    spin.Advance(0.01f,0,i,false,0,0);
                    Check(spin.pole!=fixedPole,"resume spin");
                }
            }
            Console.WriteLine("OK independent spin: 3 slots, 5 headings, pause, rotating core during lock, release");
            for(int i=0;i<18;i++)foreach(bool star in new[]{false,true})new SupplyDock().Trial(i,star);
            Check(Jump.HoleScale(0)==1 && Jump.HoleScale(0.6f)==0 && Jump.HoleScale(1)==1,"collapse");
            Check(Jump.HoleScale(0.11f)>1.04f && Jump.HoleScale(0.42f)<0.21f,"swell and pinch");
            for(int tick=0;tick<=1000;tick++) {
                float p=tick/1000f,value=Jump.HoleScale(p);
                Check(value>=0f && value<=1.0671f,"collapse bounds");
                if(tick>120 && tick<=480)Check(value<=Jump.HoleScale((tick-1)/1000f),"collapse direction");
                if(tick>=480)Check(value==Jump.Ease(0.73f,0.98f,p),"original exit scale");
            }
            Console.WriteLine("OK 1001 collapse samples: bounded swell, inward motion and unchanged exit");
            Check(Jump.Alignment(0.3f)==1 && Jump.StarTravel(0.3f)==0 && Jump.StarTravel(0.8f)==1 && Jump.Streak(1)==0,"polar transit");
            Console.WriteLine("OK 36 jump cases: timing, off, approach, charge, detour, cancellation, obstruction, world, order, energy, one landing");
        }
    }
}
