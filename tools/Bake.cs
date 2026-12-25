using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using SingularitySupplier;

// Build-time only. Register the 2B master in the same coordinate space as 2A.
static class Bake {
    const int Cols=4,Frames=32;
    static readonly int[] Width={752,240,752},Height={288,240,112};
    const string Out="SingularitySupplier/", Name="singularity_dock";
    const string Anim=Out+"anim/assets/"+Name+"/";
    static readonly string[] clips={"idle","ui","place","off","on","working","looping","closed"};
    static readonly string[] layers={"lens","horizon","disk"};
    static int Hash(string s) {
        int h=0;foreach(char c in s) h=unchecked(65599*h+char.ToLowerInvariant(c));return h;
    }
    static void Str(BinaryWriter b,string s) { b.Write(s.Length);b.Write(Encoding.ASCII.GetBytes(s)); }
    static void Entry(BinaryWriter b,string s) {b.Write(Hash(s));Str(b,s);}
    static Rectangle Bounds(byte[] data,int w,int h) {
        int l=w,r=0,t=h,b=0;
        for(int y=0;y<h;y++) for(int x=0;x<w;x++) if(data[4*(y*w+x)+3]>=128) {
            l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
        }
        return Rectangle.FromLTRB(l,t,r+1,b+1);
    }
    static void KAnim(Rectangle bounds,int worldSize,int sheetW,int sheetH,Rectangle uiRect) {
        // 200 KAnim units per cell. Use the silhouette, not the PNG margins, for placement.
        float scale=588f/Math.Max(bounds.Width,bounds.Height);
        float w=scale*worldSize, h=scale*worldSize;
        float x=scale*(worldSize/2f-bounds.Left-bounds.Width/2f),y=scale*(worldSize/2f-bounds.Bottom);
        const string symbol="singularity_cradle";
        float wu1=(float)worldSize/sheetW, wv1=(float)worldSize/sheetH;
        float uu0=(float)uiRect.Left/sheetW, uv0=(float)uiRect.Top/sheetH;
        float uu1=(float)uiRect.Right/sheetW, uv1=(float)uiRect.Bottom/sheetH;
        using(var b=new BinaryWriter(File.Create(Anim+Name+"_build.bytes"))) {
            b.Write(Encoding.ASCII.GetBytes("BILD"));b.Write(10);b.Write(2);b.Write(2);Str(b,Name);
            // World building symbol: crisp 1024x1024 region on left of atlas.
            b.Write(Hash(symbol));b.Write(Hash(symbol));b.Write(0);b.Write(0);b.Write(1);
            b.Write(0);b.Write(1);b.Write(0);
            foreach(float value in new float[]{0,0,w,h,0,0,wu1,wv1}) b.Write(value);
            // Dedicated UI symbol: 216x216 sub-rect so PlanBuildingToggle (SetNativeSize / 3.25) renders at ~66.5 px.
            b.Write(Hash("ui"));b.Write(Hash("ui"));b.Write(0);b.Write(0);b.Write(1);
            b.Write(0);b.Write(1);b.Write(0);
            foreach(float value in new float[]{0,0,uiRect.Width,uiRect.Height,uu0,uv0,uu1,uv1}) b.Write(value);
            b.Write(2);Entry(b,symbol);Entry(b,"ui");
        }
        using(var b=new BinaryWriter(File.Create(Anim+Name+"_anim.bytes"))) {
            b.Write(Encoding.ASCII.GetBytes("ANIM"));b.Write(5);
            b.Write(clips.Length);b.Write(clips.Length);b.Write(clips.Length);
            foreach(string clip in clips) {
                bool isUi=clip=="ui";
                int part=Hash(isUi?"ui":symbol);
                float cw=isUi?uiRect.Width:w, ch=isUi?uiRect.Height:h;
                float cx=isUi?0:x, cy=isUi?0:y;
                Str(b,clip);b.Write(part);b.Write(30f);b.Write(1);
                b.Write(cx);b.Write(cy);b.Write(cw);b.Write(ch);b.Write(1);
                b.Write(part);b.Write(0);b.Write(part);b.Write(0);
                foreach(float value in new float[]{1,1,1,1,1,0,0,1,cx,cy,0}) b.Write(value);
            }
            b.Write(1);b.Write(clips.Length+1);Entry(b,symbol);
            foreach(string clip in clips) Entry(b,clip);
        }
    }
    // Expand only the colour of fully transparent texels. Alpha remains untouched.
    static void Bleed(byte[] p,int w,int h,int stride,int start) {
        for(int y=1;y<h-1;y++) for(int x=1;x<w-1;x++) {
            int k=start+4*(y*stride+x);
            if(p[k+3]!=0)continue;
            int best=k;
            for(int j=-1;j<=1;j++) for(int i=-1;i<=1;i++) {
                int q=k+4*(j*stride+i);
                if(p[q+3]>p[best+3])best=q;
            }
            if(best!=k) {p[k]=p[best];p[k+1]=p[best+1];p[k+2]=p[best+2];}
        }
    }
    static void Atlas(int layer,byte[] lut,byte[] input) {
        int W=Width[layer],H=Height[layer];
        byte[] dest=new byte[W*H*Frames*4];
        Parallel.For(0,Frames,n=>{
            var t=new Orbit.Phase(n*Orbit.Seconds/(double)Frames,1,3,1,1);
            int stride=W*Cols,start=4*(n/Cols*H*stride+n%Cols*W);
            for(int j=0;j<H;j++)for(int i=0;i<W;i++) {
                float total=0,red=0,green=0,blue=0;
                int y0=512-H+2*j,x0=768-W+2*i;
                for(int y=y0;y<y0+2;y++)for(int x=x0;x<x0+2;x++) {
                    int k=4*(y*Pixels.W+x);
                    float a=input[k+3];if(a==0)continue;
                    float b=input[k],g=input[k+1],r=input[k+2];
                    if(layer==1) {
                        float rim=((x-767.5f)*t.RimC+(y-511.5f)*t.RimS)/220f;
                        Sprite.Illuminate(ref b,ref g,ref r,0,0,0,0,rim,t);
                    } else Sprite.Illuminate(ref b,ref g,ref r,(lut[k+2]-128)/127f,(lut[k+1]-128)/127f,
                          (lut[k]-128)/127f,(lut[k+3]-128)/127f,0,t);
                    blue+=Math.Min(255,b)*a;green+=Math.Min(255,g)*a;red+=Math.Min(255,r)*a;total+=a;
                }
                if(total==0) continue;
                int to=start+4*(j*stride+i);
                dest[to]=Pixels.Quant(blue/total);dest[to+1]=Pixels.Quant(green/total);
                dest[to+2]=Pixels.Quant(red/total); dest[to+3]=Pixels.Quant(total/4);
            }
            Bleed(dest,W,H,stride,start);
        });
        Pixels.Write(dest,Out+"art/"+layers[layer]+".png",W*Cols,H*Frames/Cols);
    }
    static void NeutronAtlas() {
        const int Size=160,GridCols=4,Count=16;
        byte[] raw;
        using(var srcImg=new Bitmap("source/neutron_pulsar.png"))
        using(var resized=new Bitmap(Size,Size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(resized)) {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.SmoothingMode=SmoothingMode.HighQuality;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.Clear(Color.Transparent);
            // Discard the faint matte around the magnetic arcs before filtering.
            var full=Pixels.Read(srcImg);
            for(int k=3;k<full.Length;k+=4)
                full[k]=Pixels.Quant((full[k]-12)*255.0/228);
            using(var clean=Pixels.BitmapOf(full,srcImg.Width,srcImg.Height)){
                clean.Save("textures/ink/neutron.png",ImageFormat.Png);
                g.DrawImage(clean,new Rectangle(0,0,Size,Size));
            }
            raw=Pixels.Read(resized);
        }
        byte[] dest=new byte[Size*GridCols*Size*(Count/GridCols)*4];
        int stride=Size*GridCols;
        Parallel.For(0,Count,n=>{
            double ph=2*Math.PI*n/Count;
            int start=4*(n/GridCols*Size*stride+n%GridCols*Size);
            for(int y=0;y<Size;y++) for(int x=0;x<Size;x++) {
                int s=4*(y*Size+x),to=start+4*(y*stride+x);
                byte a=raw[s+3];
                if(a==0)continue;
                float b=raw[s],g0=raw[s+1],r=raw[s+2];
                // Keep dark indigo-aubergine cartoon ink outlines crisp and untouched.
                float lum=(0.2f*r+0.55f*g0+0.25f*b)/255f;
                float glowMask=(float)Pixels.S(0.28,0.62,lum);
                double dx=(x-79.5)/79.5,dy=(y-79.5)/79.5;
                double rad=Math.Sqrt(dx*dx+dy*dy);
                double jetMask=Math.Exp(-dx*dx/(0.14*0.14))*Pixels.S(0.29,0.47,Math.Abs(dy));
                double arcMask=(1.0-jetMask)*Pixels.S(0.34,0.41,rad);
                double jetWave=Math.Sin(Math.Abs(dy)*13.0-ph*2.0);
                double theta=Math.Atan2(dy,dx);
                double arcWave=Math.Sin(2*theta+ph);
                double corePulse=(1-jetMask-arcMask)*(0.50*Math.Sin(ph)+
                    0.50*Pixels.S(0.03,0.20,rad)*Math.Sin(3*theta-11*rad+ph));
                float boost=glowMask*(float)(0.30*jetMask*jetWave+0.23*arcMask*arcWave+0.19*corePulse);
                if(boost>=0) {
                    r+=boost*(255f-r)*0.75f;
                    g0+=boost*(255f-g0)*0.85f;
                    b+=boost*(255f-b)*0.95f;
                } else {
                    float d=-boost;
                    r*=1f-0.36f*d; g0*=1f-0.22f*d; b*=1f-0.10f*d;
                }
                dest[to]=Pixels.Quant(b);dest[to+1]=Pixels.Quant(g0);
                dest[to+2]=Pixels.Quant(r);dest[to+3]=a;
            }
            Bleed(dest,Size,Size,stride,start);
        });
        Pixels.Write(dest,Out+"art/neutron.png",Size*GridCols,Size*(Count/GridCols));
    }
    // Both disk surfaces come from a single registered painting. Only the shadow
    // and its photon rim are carried forward unchanged from the approved build.
    static byte[][] InkLayers(out byte[] src) {
        var gas=Pixels.Read("source/singularity_flow.png");
        var horizon=Pixels.Read("source/horizon_121.png");
        src=new byte[gas.Length];
        var parts=new[]{new byte[src.Length],horizon,new byte[src.Length],new byte[src.Length]};
        for(int j=0;j<Pixels.H;j++)for(int i=0;i<Pixels.W;i++) {
            int k=4*(Pixels.W*j+i);
            // The right tip of the new master sits two texels inside the
            // registered edge. Restore the same width around the original pivot.
            int d=4*(Pixels.W*j+Math.Max(i,Pixels.W-1-i)-2);
            byte a=Pixels.Quant((gas[d+3]-10)*255.0/226);
            if(a==0)continue;
            double x=i-767.5,y=j-511.5,u=Math.Abs(x),r=Math.Sqrt(x*x+y*y);
            double upper=55-13*Pixels.S(0,233,u)-30*Pixels.S(233,690,u);
            double lower=96-9*Pixels.S(0,233,u)-60*Pixels.S(233,723,u);
            // Keep the lensed rim behind the front stream. At each crossing
            // the edge feather follows the change in slope of the near arc.
            double neck=Pixels.S(118,168,u)*(1-Pixels.S(201,280,u));
            double top=upper-12+13*neck;
            double bottom=lower+9-10*neck;
            double f=Pixels.S(top,top+8-5*neck,y)*(1-Pixels.S(bottom-9+5*neck,bottom,y));
            double hidden=Pixels.S(top+13,top+19,y)*(1-Pixels.S(bottom-19,bottom-13,y));
            byte fa=Pixels.Quant(f*a);
            byte ba=fa==255?Pixels.Quant((1-hidden)*a):Pixels.Quant(255.0*(a-fa)/(255-fa));
            if(r<182)ba=0;
            src[k+3]=a;parts[0][k+3]=ba;parts[2][k+3]=fa;
            double occlusion=(1-fa/255.0)*horizon[k+3]/255.0;
            for(int c=0;c<3;c++){
                byte v=gas[d+c];
                if(v<=2)v=0;
                if(ba>0)parts[0][k+c]=v;
                if(fa>0)parts[2][k+c]=v;
                src[k+c]=Pixels.Quant(v+occlusion*(horizon[k+c]-v));
            }
            Orbit.Pack(parts[3],k,x*0.74,y*1.18,r*0.91,f,a);
        }
        Directory.CreateDirectory("textures/ink");
        Pixels.Write(src,"textures/ink/singularity.png");
        int worst=0;
        for(int k=0;k<src.Length;k+=4) {
            double f=parts[2][k+3]/255d,m=parts[1][k+3]/255d,b=parts[0][k+3]/255d;
            double a=f+(1-f)*(m+(1-m)*b);
            worst=Math.Max(worst,Math.Abs(src[k+3]-Pixels.Quant(a*255)));
            if(a==0)continue;
            for(int c=0;c<3;c++) {
                double value=(f*parts[2][k+c]+(1-f)*(m*parts[1][k+c]+(1-m)*b*parts[0][k+c]))/a;
                worst=Math.Max(worst,Math.Abs(src[k+c]-Pixels.Quant(value)));
            }
        }
        Console.WriteLine("Registered 3-layer composite max error = "+worst);
        if(worst>1)throw new Exception("Alpha mismatch");
        for(int n=0;n<3;n++) Pixels.Write(parts[n],"textures/ink/"+layers[n]+".png");
        return parts;
    }
    static void ModPreview(Bitmap docked) {
        // Keep the in-game mod list thumbnail in sync with the packaged atlas.
        using(var card=new Bitmap(512,512,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(card))
        using(var path=new GraphicsPath())
        using(var line=new Pen(Color.FromArgb(22,190,191,215))) {
            g.Clear(Color.FromArgb(16,18,29));
            path.AddEllipse(-130,-205,772,772);
            using(var glow=new PathGradientBrush(path)) {
                glow.CenterPoint=new PointF(256,181);
                glow.CenterColor=Color.FromArgb(97,78,59);
                glow.SurroundColors=new[]{Color.FromArgb(16,18,29)};
                glow.InterpolationColors=new ColorBlend {
                    Positions=new[]{0f,0.53f,1f},
                    Colors=new[]{Color.FromArgb(16,18,29),Color.FromArgb(32,35,50),Color.FromArgb(97,78,59)}
                };
                g.FillRectangle(glow,0,0,512,512);
            }
            for(int i=32;i<512;i+=64){g.DrawLine(line,i,0,i,512);g.DrawLine(line,0,i,512,i);}
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(docked,34,34,444,444);
            card.Save(Out+"preview.png",ImageFormat.Png);
        }
    }
    static void Main() {
        Directory.CreateDirectory(Anim);Directory.CreateDirectory(Out+"art");
        byte[] src;
        var ink=InkLayers(out src);
        Rectangle body=Bounds(src,Pixels.W,Pixels.H);
        Console.WriteLine("Accepted silhouette width = "+body.Width+" px");
        File.WriteAllText(Out+"art/width.txt",body.Width.ToString(),Encoding.ASCII);
        for(int i=0;i<3;i++) Atlas(i,ink[3],ink[i]);
        NeutronAtlas();
        using(var dock=new Bitmap("source/dock.png"))
        using(var preview=new Bitmap(768,768,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(preview)) {
            var box=Bounds(Pixels.Read(dock),dock.Width,dock.Height);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;
            float s=752.64f/Math.Max(box.Width,box.Height);
            g.DrawImage(dock,new RectangleF(384-(box.Left+box.Width/2f)*s,768-box.Bottom*s,dock.Width*s,dock.Height*s));
            for(int n=0;n<3;n++) using(var a=new Bitmap(Out+"art/"+layers[n]+".png")) {
                int W=Width[n],H=Height[n];
                float sw=768f*W/body.Width,sh=768f*H/body.Width;
                if(n==1){sw*=Balance.HorizonScale;sh*=Balance.HorizonScale;}
                g.DrawImage(a,new RectangleF(384-sw/2,256-sh/2,sw,sh),new RectangleF(0,0,W,H),GraphicsUnit.Pixel);
            }
            preview.Save("preview/docked.png",ImageFormat.Png);
            ModPreview(preview);

            // Pack compact 1280x1024 KAnim atlas: 1024x1024 world dock + 216x216 dedicated UI icon
            // (so PlanScreen SetNativeSize / 3.25 renders cleanly inside the 72x72 build button!).
            const int WorldSz=1024,SheetW=1280,SheetH=1024;
            var uiRect=new Rectangle(1044,20,216,216);
            using(var sheet=new Bitmap(SheetW,SheetH,PixelFormat.Format32bppArgb))
            using(var sg=Graphics.FromImage(sheet)) {
                sg.InterpolationMode=InterpolationMode.HighQualityBicubic;
                sg.SmoothingMode=SmoothingMode.HighQuality;
                sg.PixelOffsetMode=PixelOffsetMode.Half;
                sg.Clear(Color.Transparent);
                sg.DrawImage(dock,new Rectangle(0,0,WorldSz,WorldSz));
                // Frame docked preview (dock + floating singularity) inside the 216x216 UI tile with 6px margin.
                sg.DrawImage(preview,new Rectangle(uiRect.X+6,uiRect.Y+6,uiRect.Width-12,uiRect.Height-12));
                var worldBox=new Rectangle(
                    (int)Math.Round((double)box.Left*WorldSz/dock.Width),
                    (int)Math.Round((double)box.Top*WorldSz/dock.Height),
                    (int)Math.Round((double)box.Width*WorldSz/dock.Width),
                    (int)Math.Round((double)box.Height*WorldSz/dock.Height));
                KAnim(worldBox,WorldSz,SheetW,SheetH,uiRect);
                sheet.Save(Anim+Name+".png",ImageFormat.Png);
            }
        }
    }
}
