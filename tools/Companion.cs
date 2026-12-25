using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using SingularitySupplier;

// Preview idle orbit at a stationary host. Sample the actual packed game sprites.
static partial class Verify {
    const double Tau=2*Math.PI;
    static void Companion(Graphics g,Bitmap[] stars,float x,float y,float pixelsPerCell,
                          double phase,int slot,int tick,bool foreground) {
        double sin=Math.Sin(phase),cos=Math.Cos(phase),depth=-sin;
        if((depth>=0)!=foreground)return;
        float cx=x+pixelsPerCell*Balance.OrbitRadiusX*(float)cos;
        float cy=y-pixelsPerCell*Balance.OrbitRadiusY*(float)sin;
        float size=pixelsPerCell*Balance.NeutronSizeCells*(float)(0.98+0.06*depth);
        double dx=Balance.OrbitRadiusX*sin,dy=Balance.OrbitRadiusY*cos;
        float speed=(float)(Math.Sqrt(dx*dx+dy*dy)*Balance.OrbitOmega/Balance.NeutronSpeed);
        float height=size*(1+0.08f*speed);
        // Periodic solution to the angle smoothing in NeutronView.Render.
        double k=Math.Exp(-12.0/60),delta=Balance.OrbitOmega/60;
        double rotation=22-14*(1-k)*(cos-k*Math.Cos(phase+delta))/(1-2*k*Math.Cos(delta)+k*k);
        g.TranslateTransform(cx,cy);
        g.RotateTransform((float)rotation);
        g.DrawImage(stars[(tick+slot*5)%16],new RectangleF(-size/2,-height/2,size,height));
        g.ResetTransform();
    }

    static void CompanionProof(bool video) {
        const int W=1280,H=720;
        const float ppc=592;
        const double start=-0.92;
        var stars=new Bitmap[16];
        using(var sheet=new Bitmap(Art+"neutron.png"))
            for(int i=0;i<16;i++)
                stars[i]=sheet.Clone(new Rectangle(160*(i%4),160*(i/4),160,160),PixelFormat.Format32bppArgb);
        using(var dock=new Bitmap("preview/docked.png")){
            using(var g=Sheet.Open(dock))Companion(g,stars,384,256,256,start,0,0,true);
            dock.Save("preview/companion_docked.png",ImageFormat.Png);
        }
        int count=(int)Math.Round(2*Tau*60/Balance.OrbitOmega);
        using(var back=new Bitmap(W,H,PixelFormat.Format32bppArgb))
        using(var canvas=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(back))
            using(var path=new GraphicsPath()){
                path.AddEllipse(-255,-415,1790,1550);
                using(var light=new PathGradientBrush(path)){
                    light.CenterColor=Color.FromArgb(49,39,58);
                    light.SurroundColors=new[]{Color.FromArgb(12,15,28)};
                    g.FillRectangle(light,0,0,W,H);
                }
            }
            Action<int,int> paint=delegate(int n,int companions) {
                double progress=(n%count)/(double)count;
                // Round both animations to whole cycles over two revolutions.
                int starTick=(int)(96*progress),hostTick=(int)(128*progress);
                double phase=(companions==1?start:0.35)+2*Tau*progress;
                using(var g=Sheet.Open(canvas)){
                    g.DrawImageUnscaled(back,0,0);
                    for(int i=0;i<companions;i++)
                        Companion(g,stars,W/2,H/2,ppc,phase+Tau*i/companions,i,starTick,false);
                    Draw(g,hostTick%32,W/2,H/2,ppc*1.5,0);
                    for(int i=0;i<companions;i++)
                        Companion(g,stars,W/2,H/2,ppc,phase+Tau*i/companions,i,starTick,true);
                }
            };
            paint(0,3);
            canvas.Save("preview/companion_three.png",ImageFormat.Png);
            paint(0,1);
            canvas.Save("preview/companion.png",ImageFormat.Png);
            byte[] frame=Pixels.Read(canvas);
            paint(count,1);
            byte[] last=Pixels.Read(canvas);
            for(int i=0;i<frame.Length;i++)Require(frame[i]==last[i],"companion loop");
            Console.WriteLine("OK companion orbit: {0} frames per two orbits, 60 fps",count);
            if(video)Preview.Movie("companion",frame,delegate(int n) {
                paint(n,1);
                var bits=canvas.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,frame,0,frame.Length);
                canvas.UnlockBits(bits);
            },W,H,count);
        }
        foreach(var s in stars)s.Dispose();
    }
}
