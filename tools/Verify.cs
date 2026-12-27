using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Globalization;
using SingularitySupplier;

static partial class Verify {
    const string Art="SingularitySupplier/art/";
    static readonly Bitmap[,] sprites=new Bitmap[3,32];
    static float width;
    static void Require(bool condition,string message) {
        if(!condition)throw new InvalidDataException(message);
    }
    static string Name(BinaryReader r) {
        int n=r.ReadInt32();Require(n>0 && n<128,"KAnim name length");
        return System.Text.Encoding.ASCII.GetString(r.ReadBytes(n));
    }
    static void Table(BinaryReader r,Dictionary<string,int> keys) {
        int count=r.ReadInt32();
        for(int i=0;i<count;i++){int hash=r.ReadInt32();keys.Add(Name(r),hash);}
        Require(r.BaseStream.Position==r.BaseStream.Length,"trailing KAnim data");
    }
    static void Cradle() {
        const string root="SingularitySupplier/anim/assets/singularity_dock/singularity_dock";
        var keys=new Dictionary<string,int>();
        var parts=new HashSet<int>();
        using(var r=new BinaryReader(File.OpenRead(root+"_build.bytes"))) {
            Require(new string(r.ReadChars(4))=="BILD" && r.ReadInt32()==10,"build header");
            Require(r.ReadInt32()==2 && r.ReadInt32()==2 && Name(r)=="singularity_dock","build counts");
            for(int i=0;i<2;i++) {
                int hash=r.ReadInt32();
                parts.Add(hash);r.ReadBytes(12);
                Require(r.ReadInt32()==1 && r.ReadInt32()==0 && r.ReadInt32()==1 && r.ReadInt32()==0,"sprite index");
                float bx=r.ReadSingle(),by=r.ReadSingle(),bw=r.ReadSingle(),bh=r.ReadSingle();
                float u0=r.ReadSingle(),v0=r.ReadSingle(),u1=r.ReadSingle(),v1=r.ReadSingle();
                Require(u0>=0 && v0>=0 && u1<=1 && v1<=1 && u1>u0 && v1>v0,"UVs");
                if(i==1) Require(bw>=180 && bw<=240 && bh>=180 && bh<=240,"ui icon size");
            }
            Table(r,keys);
            Require(parts.Contains(keys["ui"]) && parts.Contains(keys["singularity_cradle"]),"dock symbols");
        }
        using(var r=new BinaryReader(File.OpenRead(root+"_anim.bytes"))) {
            Require(new string(r.ReadChars(4))=="ANIM" && r.ReadInt32()==5,"animation header");
            int count=r.ReadInt32();Require(count==8 && r.ReadInt32()==count && r.ReadInt32()==count,"clips");
            for(int i=0;i<count;i++) {
                string clip=Name(r);
                int part=r.ReadInt32();
                Require(part==keys[clip=="ui"?"ui":"singularity_cradle"] && r.ReadSingle()==30 && r.ReadInt32()==1,"clip root");
                r.ReadBytes(16);
                Require(r.ReadInt32()==1 && r.ReadInt32()==part && r.ReadInt32()==0,"element");
                r.ReadBytes(52);
            }
            Require(r.ReadInt32()==1,"visible count");keys.Clear();Table(r,keys);
            Require(keys.ContainsKey("idle") && keys.ContainsKey("place") && keys.ContainsKey("ui"),"dock clips");
        }
        Console.WriteLine("OK dock BILD 10 / ANIM 5, 2 symbols, 8 clips");
    }
    static void Logic() {
        var blocked=new HashSet<int>();
        var path=new List<int>();
        var map=new RouteField(6,5,102,20,c=>!blocked.Contains(c));
        Require(map.Build(102,187,0,path) && path.Count==5,"diagonal");
        Require(!map.Reaches(102,108,0) && !map.Reaches(102,101,0),"world boundary");
        blocked.Add(103); blocked.Add(122);
        Require(!map.Build(102,123,1,path) && path.Count==0,"corner");
        blocked.Remove(122);map.Invalidate();
        Require(map.Build(102,104,1,path) && path.Count==4 && !path.Contains(103),"detour");
        blocked.Clear();
        Require(map.Reaches(102,104,2) && map.Build(102,104,2,path) && path.Count==2 && path[0]==103,"dirty cache");
        Require(map.Build(102,182,2,path) && path.Count==4 && path[1]==142,"vertical");
        // Verify string-pulled smooth UFO path shortcuts open lines to 1 waypoint and detours cleanly.
        Require(map.BuildSmooth(102,187,2,path) && path.Count==1 && path[0]==187,"smooth direct");
        blocked.Add(103);
        Require(map.BuildSmooth(102,104,3,path) && path.Count>=2 && path[path.Count-1]==104 && !path.Contains(103),"smooth detour");
        var dynamicMap=new RouteField(20,10,0,20,c=>!blocked.Contains(c));
        blocked.Clear();
        for(int y=0;y<7;y++)blocked.Add(8+y*20);
        Require(dynamicMap.BuildSmooth(62,77,1,path) && path.Count>=3,"multi-turn route");
        blocked.Add(path[1]);
        Require(dynamicMap.LineOpen(62,path[0]) && !dynamicMap.PathOpen(62,path,0),"blocked later waypoint");
        Require(dynamicMap.BuildSmooth(62,77,2,path) && dynamicMap.PathOpen(62,path,0),"reroute after distant blockage");
        // Interleave multiple docks. Cached reachability must not change the parent
        // chain used to build a flight from a different starting point.
        var rng=new Random(160);
        int probes=0;
        var shared=new RouteField(20,10,0,20,c=>{probes++;return !blocked.Contains(c);});
        var fresh=new RouteField(20,10,0,20,c=>!blocked.Contains(c));
        for(int revision=0;revision<20;revision++) {
            blocked.Clear();
            for(int i=0;i<45;i++)blocked.Add(rng.Next(200));
            for(int i=0;i<100;i++) {
                int a=rng.Next(200),b=rng.Next(200);
                if(blocked.Contains(a))continue;
                fresh.Invalidate();
                bool expected=fresh.Build(a,b,revision,path);
                Require(shared.Reaches(a,b,revision)==expected,"cross-root connectivity");
                if(i%4==0) {
                    Require(shared.BuildSmooth(a,b,revision,path)==expected,"cross-root route");
                    if(expected)Require(shared.PathOpen(a,path,0) && (a==b || path[path.Count-1]==b),"cross-root endpoints");
                }
            }
        }
        blocked.Clear();for(int y=0;y<10;y++)blocked.Add(8+y*20);
        Require(!shared.Reaches(62,77,21),"disconnected component");
        probes=0;
        for(int a=0;a<8;a++)Require(!shared.Reaches(a,77,21),"reuse exhausted component");
        Require(probes<=16,"unexpected repeated BFS");
        blocked.Clear();
        Require(Balance.Capacity==3000000 && Math.Abs(Balance.Total(10000,20,10)-2800/3d)<1e-6 &&
            Math.Abs(Balance.Total(10000,20,10000)-2800000/3d)<1e-5 &&
            Balance.Total(100,40,0)==0 && Balance.Gather(5)==300 && Balance.Gather(1000000)==14000,"energy");
        float roll=0,speed=0;
        foreach(int target in new int[]{18,-18,0}) {
            for(int i=0;i<120;i++) {
                Balance.Tilt(ref roll,ref speed,target,1f/60);
                Require(Math.Abs(roll)<=18.001,"roll overshoot");
            }
            Require(Math.Abs(roll-target)<0.0001,"roll convergence");
        }
        float sRoll=0,sVel=0;
        foreach(int target in new int[]{24,-24,0}) {
            for(int i=0;i<180;i++) {
                Balance.SaucerTilt(ref sRoll,ref sVel,target,1f/60);
                Require(Math.Abs(sRoll)<=Balance.MaxTilt+0.001,"saucer roll bound");
            }
            Require(Math.Abs(sRoll-target)<0.05,"saucer roll convergence");
        }
        Console.WriteLine("OK routes, string-pulling, world bounds, revision, corner, energy and UFO damping");
    }
    static void Load() {
        width=int.Parse(File.ReadAllText(Art+"width.txt"))/2f;
        string[] names={"lens","horizon","disk"};
        for(int i=0;i<3;i++)using(var sheet=new Bitmap(Art+names[i]+".png")) {
            int w=sheet.Width/4,h=sheet.Height/8;
            Require(sheet.Width==w*4 && sheet.Height==h*8,"sheet size");
            byte[] mask=null;
            int changed=0;
            for(int n=0;n<32;n++){
                var frame=sprites[i,n]=sheet.Clone(new Rectangle(n%4*w,n/4*h,w,h),PixelFormat.Format32bppArgb);
                var p=Pixels.Read(frame);
                if(i==1) {
                    double radius=w*Balance.PhotonRimRatio;
                    for(int deg=0;deg<360;deg++) {
                        double angle=deg*Math.PI/180;
                        int x=(int)(w/2.0+radius*Math.Cos(angle)),y=(int)(h/2.0+radius*Math.Sin(angle));
                        int pixel=4*(y*w+x);
                        Require(p[pixel+3]>=200 && p[pixel+2]>=180 && p[pixel+1]>=80,"filament missed bright rim");
                    }
                }
                if(n==0)mask=p;
                bool different=false;
                for(int j=0;j<w*h;j++){
                    int k=4*j;
                    Require(p[k+3]==mask[k+3],"unstable alpha");
                    if(j%w==0 || j%w==w-1 || j<w || j>=w*(h-1))Require(p[k+3]==0,"frame touches edge");
                    if(p[k+3]>0 && (p[k]!=mask[k] || p[k+1]!=mask[k+1] || p[k+2]!=mask[k+2]))different=true;
                }
                if(different)changed++;
            }
            Console.WriteLine("{0}  {1} x {2}  stable alpha, animated frames: {3}/31",names[i],w,h,changed);
            Require(changed==31,"static atlas");
        }
        using(var ns=new Bitmap(Art+"neutron.png")) {
            int w=ns.Width/4,h=ns.Height/4;
            Require(ns.Width==w*4 && ns.Height==h*4 && w==160 && h==160,"neutron sheet size");
            byte[] mask=null; int changed=0;
            for(int n=0;n<16;n++) using(var frame=ns.Clone(new Rectangle(n%4*w,n/4*h,w,h),PixelFormat.Format32bppArgb)) {
                var p=Pixels.Read(frame);
                if(n==0)mask=p;
                bool diff=false;
                for(int j=0;j<w*h;j++) {
                    int k=4*j;
                    Require(p[k+3]==mask[k+3],"unstable neutron alpha");
                    if(j%w==0 || j%w==w-1 || j<w || j>=w*(h-1))Require(p[k+3]==0,"neutron touches edge");
                    if(p[k+3]>0 && (p[k]!=mask[k] || p[k+1]!=mask[k+1] || p[k+2]!=mask[k+2]))diff=true;
                }
                if(diff)changed++;
            }
            Console.WriteLine("neutron  {0} x {1}  stable alpha, animated frames: {2}/15",w,h,changed);
            Require(changed==15,"static neutron atlas");
        }
    }
    static void Draw(Graphics g,int frame,double x,double y,double display,double angle,
                     float vx=0,float vy=0,float pulse=0) {
        float sx=1+0.055f*Math.Abs(vx)+0.03f*Math.Abs(vy);
        float sy=1-0.035f*Math.Abs(vx)-0.045f*Math.Abs(vy);
        for(int layer=0;layer<3;layer++) {
            var b=sprites[layer,frame];
            float s=(float)display/width;
            g.ResetTransform();
            g.TranslateTransform((float)x,(float)y);
            if(layer==1)s*=Balance.HorizonScale*(1+0.008f*pulse);
            else {
                g.TranslateTransform(0,-vy*0.01f*(float)display/1.5f);
                g.RotateTransform((float)angle);
                g.ScaleTransform(sx,sy);
            }
            g.DrawImage(b,new RectangleF(-s*b.Width/2,-s*b.Height/2,s*b.Width,s*b.Height));
        }
        g.ResetTransform();
    }
    static void Inspect() {
        int min=255;
        using(var b=new Bitmap(800,700,PixelFormat.Format32bppArgb))
        using(var g=Sheet.Open(b)){
            g.InterpolationMode=InterpolationMode.Bilinear;
            for(int roll=-30;roll<=30;roll++){
                g.Clear(Color.Transparent);
                Draw(g,0,400,350,width,roll);
                var p=Pixels.Read(b);
                for(int y=-118;y<118;y++)for(int x=-118;x<118;x++)
                    if(x*x+y*y<118*118)min=Math.Min(min,(int)p[4*((y+350)*800+x+400)+3]);
                if(roll==0) {
                    b.Save("preview/level.png",ImageFormat.Png);
                    int w=0,r=0;
                    while(p[4*(350*800+400+w)+2]<128)w++;
                    while(p[4*((349-r)*800+400)+3]>=128)r++;
                    double ratio=(width/2-w)/(2*w);
                    Console.WriteLine("Body {0}px, horizon {1}px, one side / diameter {2:F3}, top radius / horizon {3:F3}",width,w*2,ratio,(double)r/w);
                    Require(width==729 && w==101 && Math.Abs(ratio-1.3)<0.015,"disk proportion");
                }
            }
            // Flight.Render applies a nonuniform scale and vertical lag before
            // the two disk surfaces meet the independently breathing horizon.
            float[,] states={{1,0,0},{0,1,0},{0,-1,0},{0.7071f,0.7071f,0},{0.7071f,-0.7071f,0},{0,0,-1},{0,0,1}};
            for(int t=0;t<states.GetLength(0);t++)for(int roll=-30;roll<=30;roll+=5) {
                g.Clear(Color.Transparent);
                Draw(g,(30+roll+t)%32,400,350,width,roll,states[t,0],states[t,1],states[t,2]);
                var p=Pixels.Read(b);
                for(int y=-118;y<118;y++)for(int x=-118;x<118;x++)
                    if(x*x+y*y<118*118)min=Math.Min(min,(int)p[4*((y+350)*800+x+400)+3]);
            }
        }
        Console.WriteLine("Min alpha through +/-30 degrees including thrust, lag and pulse, radius 118 = {0}",min);
        Require(min>=253,"gap");
    }
    static void Main(string[] args){
        try { Run(args); } catch(Exception e){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
    }
    static void Run(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Logic();Cradle();Load();Inspect();
        CompanionProof(Array.IndexOf(args,"--companion")>=0);
        var poses=Orbit.Track();
        var bg=Sheet.Backdrop();
        var bytes=new byte[bg.Length];
        using(var b=Pixels.BitmapOf(bg,Sheet.Width,Sheet.Height))
        using(var back=Pixels.BitmapOf(bg,Sheet.Width,Sheet.Height)) {
            Action<int> render=delegate(int n) {
                var s=poses[n];
                int f=n*16/60%32;
                using(var g=Sheet.Open(b)){
                    g.DrawImageUnscaled(back,0,0);
                    Draw(g,f,576+122*s.X,484+108*s.Y,736,s.Roll);
                    Draw(g,f,1536+112*s.X,285+78*s.Y,446,s.Roll);
                    Draw(g,f,1536+190*s.X,810+72*s.Y,192,s.Roll);
                }
                var bits=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);
                b.UnlockBits(bits);
                var stripe=Sheet.Footer(n,s);
                for(int y=0;y<210;y++)Buffer.BlockCopy(stripe,1152*4*y,bytes,Sheet.Width*(870+y)*4,1152*4);
            };
            render(0);
            var initial=(byte[])bytes.Clone();
            render(Orbit.Frames);
            for(int i=0;i<870*Sheet.Width*4;i++)Require(initial[i]==bytes[i],"loop");
            Console.WriteLine("OK 16 second loop");
            render(394);
            Pixels.Write(bytes,"preview/bank.png",Sheet.Width,Sheet.Height);
            if(Array.IndexOf(args,"--video")>=0)Preview.Movie("flight",bytes,render);
        }
        foreach(var sprite in sprites)sprite.Dispose();
    }
}
