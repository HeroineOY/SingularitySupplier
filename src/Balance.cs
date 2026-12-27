using System;

namespace SingularitySupplier {
    internal static class Balance {
        public const float DefaultPower=1000,MaxPower=10000,DefaultTonnes=10,MaxTonnes=10000;
        public const int DefaultNeutrons=1,MaxNeutrons=3;
        public const float Capacity=3*1000000f,Speed=8.5f,Accel=22f,Brake=18f,MaxTilt=30f;
        public const float NeutronSpeed=11.5f,NeutronAccel=30f,NeutronBrake=24f;
        public const float BlackHoleRange=6.5f,NeutronRange=5.5f,NeutronGatherRange=4.0f;
        public const int BlackHoleMaxGatherBatch=12,BlackHoleMaxDeliverBatch=10;
        public const int NeutronMaxDeliverBatch=8,NeutronMaxGatherBatch=4;
        public const float OrbitRadiusX=0.78f,OrbitRadiusY=0.34f,OrbitOmega=1.45f,NeutronSizeCells=0.40f;
        public const float HorizonScale=0.966f;
        // White-gold crest on the horizon atlas, as a fraction of one frame's width.
        internal const float PhotonRimRatio=109f/240f;
        // Project the rotating magnetic axis separately from the faster surface markings.
        // The visible pole slews once, then stays locked. The surface never stops spinning.
        internal struct Spin {
            internal float pole,surface;
            float start,step;
            bool locked;
            internal void Init(int slot) {
                pole=slot*120f;surface=slot*73f;
            }
            internal void Advance(float dt,float speed,int slot,bool jumping,float progress,float north) {
                surface=(surface-dt*(312f+slot*11f+66f*speed))%360f;
                if(jumping) {
                    if(!locked) {
                        locked=true;start=pole;
                        step=((north-start)%360f+540f)%360f-180f;
                    }
                    float u=Math.Min(1f,progress/0.29f);
                    pole=start+step*u*u*(3f-2f*u);
                    // Resume from the locked bearing; never rewind to a hidden phase.
                    if(progress>0.82f)pole-=11f*(progress-0.82f)*(progress-0.82f)/0.0324f;
                } else {
                    locked=false;
                    pole=(pole-dt*(150f+slot*9f+54f*speed))%360f;
                }
            }
        }
        // Prism 1.1, normal mode. One source stack per trip, one destination.
        public static double Gather(double kg) {return Math.Max(300,Math.Min(14000,180+0.2*kg));}
        public static double Deliver() {return 220+160;}
        public const double Empty=240;
        public static double Travel(double cells) {return 12*cells;}
        public static double Rate(float tonnes) {return tonnes/(3.0*DefaultTonnes);}
        public static double Total(double kg,double cells,float tonnes) {
            return (Gather(kg)+Deliver()+Travel(cells))*Rate(tonnes);
        }
        // Critically damped reference step (used by offline 2A verification).
        public static void Tilt(ref float angle,ref float velocity,float target,float dt) {
            const float omega=12;
            float d=angle-target, s=velocity+omega*d, e=(float)Math.Exp(-omega*dt);
            angle=target+(d+s*dt)*e; velocity=(velocity-omega*s*dt)*e;
            if(target==0 && Math.Abs(angle)<0.001f && Math.Abs(velocity)<0.02f)angle=velocity=0;
        }
        // Smooth classic flying-saucer spring (gentle inertial banking without jittery rebound).
        public static void SaucerTilt(ref float angle,ref float velocity,float target,float dt) {
            if(dt<=0)return;
            if(dt>0.05f)dt=0.05f;
            const float omega=9.5f, zeta=0.84f;
            float x=angle-target;
            float acc=-omega*omega*x-2f*zeta*omega*velocity;
            velocity+=acc*dt;
            angle+=velocity*dt;
            if(angle>MaxTilt){angle=MaxTilt;if(velocity>0)velocity=0;}
            else if(angle<-MaxTilt){angle=-MaxTilt;if(velocity<0)velocity=0;}
            if(Math.Abs(target)<0.01f && Math.Abs(angle)<0.02f && Math.Abs(velocity)<0.05f){angle=0;velocity=0;}
        }
    }
}
