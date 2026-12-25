using System;

// Project circular near and far streams into azimuths in the disk plane.
// RG, BA are signed cosine/sine pairs. This is data (linear), not artwork.
// Two radii have a 1.75 speed ratio, close to (1.45)^(3/2).
static class Orbit {
    const double Tau=2*Math.PI;
    public const int Seconds=16,FPS=60,Frames=Seconds*FPS;
    static double S(double a,double b,double t) {return Pixels.S(a,b,t);}
    static byte Enc(double x) {return Pixels.Quant(128+127*x);}
    public static void Pack(byte[] lut,int offset,double x,double y,double r,double f,int a) {
        if (a==0) {
            lut[offset]=lut[offset+1]=lut[offset+2]=lut[offset+3]=128; return;
        }
        double u=Math.Abs(x);
        // The outer ellipse has its nodes at the disk tips. For the far image,
        // blend the two lens arcs into the outer ellipse without an angle wrap.
        double dy=y-24;
        double azNear=Math.Atan2(x,dy*5.1);
        double azFar=Math.Atan2(x,-Math.Abs(y)*1.18-20);
        double azOuter=Math.Atan2(x,dy*5.7);
        double flat=S(215,465,u);
        double frontAz=azNear+(azOuter-azNear)*flat;
        double backAz=azFar+(azOuter-azFar)*flat;
        double nearDepth=(y-24)/74;
        double stream=Math.Sqrt(x*x/(505*505)+nearDepth*nearDepth);
        double edge=S(130,245,r);
        double diskEnvelope = S(4,32,y)*(1-S(111,154,y))*(1-S(505,605,u));
        double bow=S(178,210,r)*(1-S(238,328,r));
        double weight= Math.Max(bow*(1-flat),Math.Max(diskEnvelope,S(205,305,u)*(1-S(46,113,Math.Abs(dy)))));
        weight*=S(0,205,a);
        double outer=Math.Min(1,0.67*edge+0.24);
        double inner=1-0.57*S(235,505,u);
        // Mix the complex phases (rather than wrapped angles) through the contact line.
        for(int lane=0;lane<2;lane++) {
            int lobes=2+lane;
            double radial=lane==0?2.1:3.35;
            double pNear=lobes*frontAz+radial*stream+lane*1.6+0.26*Math.Sin(22*stream+frontAz*3);
            double farDepth=(r-205)/73*(1-flat)+stream*flat;
            double pBack=lobes*backAz+radial*farDepth+lane*1.6
                         +0.16*Math.Sin(farDepth*8+backAz*4);
            double near=0.78+0.22*Math.Sin(37*stream+frontAz*3+lane*2);
            double far=0.86+0.14*Math.Cos(13.7*farDepth+lane*3+3*backAz);
            double scale=weight*(lane==0?outer:inner);
            double ca=(f*near*Math.Cos(pNear)+(1-f)*far*Math.Cos(pBack))*scale;
            double sa=(f*near*Math.Sin(pNear)+(1-f)*far*Math.Sin(pBack))*scale;
            lut[offset+(lane==0?2:0)]=Enc(ca);
            lut[offset+(lane==0?1:3)]=Enc(sa);
        }
    }
    public struct Phase {
        public readonly float C0,S0,C1,S1,Beat,RimC,RimS;
        public Phase(double time) : this(time,8,21,5,6) { }
        public Phase(double time,int outer,int inner,int pulse,int ring) {
            double t=Tau*time/Seconds;
            C0=(float)Math.Cos(t*outer); S0=(float)Math.Sin(t*outer);
            C1=(float)Math.Cos(t*inner); S1=(float)Math.Sin(t*inner);
            Beat=(float)Math.Sin(t*pulse);
            RimC=(float)Math.Cos(t*ring);RimS=(float)Math.Sin(t*ring);
        }
    }
    public struct Pose {
        public double X,Y,Roll;
        public string Label;
    }
    // Unit ramp with a sinusoidal acceleration profile and a constant speed cruise.
    static double Travel(double t,double duration,double ramp,out double velocity) {
        if(t<=0 || t>=duration) {velocity=0; return t<=0?0:1;}
        bool braking=t>duration*0.5;
        double q=braking?duration-t:t;
        double inv=1/(duration-ramp);
        velocity=inv*(q<ramp ? 0.5-0.5*Math.Cos(Math.PI*q/ramp):1);
        double s=inv*(q<ramp ? (q-ramp/Math.PI*Math.Sin(Math.PI*q/ramp))*0.5 : q-ramp*0.5);
        return braking?1-s:s;
    }
    static double Path(double t,out double x,out double y) {
        double v0,v1,v2,z;
        double a=Travel(t-5.60,1.80,0.60,out v0);
        double b=Travel(t-8.40,3.00,0.60,out v1);
        double c=Travel(t-12.40,1.80,0.60,out v2);
        x=a-2*b+c;
        y=-Travel(t-2.0,0.9,0.4,out z)+2*Travel(t-2.9,1.6,0.6,out z)-Travel(t-4.5,0.9,0.4,out z);
        return 1.2*(v0-2*v1+v2);
    }
    public static Pose[] Track() {
        var track=new Pose[Frames+1];
        double roll=0,rate=0;
        const int steps=4;
        const double omega=12,dt=1.0/(FPS*steps);
        double fall=Math.Exp(-omega*dt);
        for (int n=0;n<=Frames*steps;n++){
            double time=n*dt,x,y;
            double vx=Path(time,out x,out y);
            if(n%steps==0) {
                string label=time<2?"水平悬停":time<2.9?"垂直上升":time<4.5?"垂直下降":time<5.4?"垂直上升":
                    time<5.6?"水平悬停":time<6.8?"向右飞行":time<8.4?"减速回正":
                    time<10.8?"向左飞行":time<12.4?"减速回正":time<13.6?"向右飞行":
                    time<15.1?"减速回正":"水平悬停";
                track[n/steps]=new Pose{ X=x,Y=y,Roll=roll,Label=label };
            }
            // Exact critically damped spring step under a piecewise constant target.
            double tx,ty;
            double target=18*Path(time+0.5*dt,out tx,out ty);
            double error=roll-target, delta=rate+omega*error;
            roll=target+(error+delta*dt)*fall; rate=(rate-omega*delta*dt)*fall;
            if (vx==0 && target==0 && Math.Abs(roll)<0.001 && Math.Abs(rate)<0.02) {roll=0; rate=0;}
        }
        return track;
    }
}
