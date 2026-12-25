using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Offline texture packing. Every coordinate is measured at the texel centre.
// CPU buffers use BGRA. PNGs are straight-alpha, never premultiplied on disk.
static class Pixels {
    public const int W=1536, H=1024;
    public const string Art="textures/black_hole.png";
    public static readonly string[] Parts={
        "textures/layers/01_lens.png", "textures/layers/02_horizon.png",
        "textures/layers/03_disk.png", "textures/flow/orbit.png"
    };
    public static byte Quant(double x) {return (byte)(x<=0?0:x>=255?255:(int)(x+0.5));}
    public static double Clamp(double x) {return x<0?0:x>1?1:x;}
    public static double S(double lo,double hi,double x) {
        double a=Clamp((x-lo)/(hi-lo)); return a*a*(3-2*a);
    }
    public static byte[] Read(Bitmap b) {
        byte[] data=new byte[4*b.Width*b.Height];
        var bits=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        Marshal.Copy(bits.Scan0,data,0,data.Length);
        b.UnlockBits(bits);
        return data;
    }
    public static byte[] Read(string path) {
        using(var b=new Bitmap(path)) {
            if(b.Width!=W || b.Height!=H) throw new InvalidDataException(path);
            return Read(b);
        }
    }
    public static Bitmap BitmapOf(byte[] data,int w,int h) {
        var b=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        var bits=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        Marshal.Copy(data,0,bits.Scan0,data.Length);
        b.UnlockBits(bits);
        return b;
    }
    public static void Write(byte[] data,string path,int w=W,int h=H) {
        using(var b=BitmapOf(data,w,h)) b.Save(path,ImageFormat.Png);
    }
}

static class LayerBake {
    const int W=Pixels.W,H=Pixels.H;
    static double S(double a,double b,double x) {return Pixels.S(a,b,x);}
    static byte Q(double x) {return Pixels.Quant(x);}
    static double Residual(double a,double top) {
        return top>=255 ? 255 : Math.Max(0,(a-top)*255/(255-top));
    }
    // The front component spans a projected band. Only under full occlusion
    // can a layer switch to the matching, unobstructed far-side rim sample.
    public static void Run() {
        Directory.CreateDirectory("textures/layers");
        Directory.CreateDirectory("textures/flow");
        byte[] src=Pixels.Read(Pixels.Art);
        byte[][] dst=new byte[4][];
        for(int n=0;n<4;n++) dst[n]=new byte[src.Length];
        var back=dst[0];var mid=dst[1];var disk=dst[2];var map=dst[3];
        for(int j=0;j<H;j++) for(int i=0;i<W;i++) {
            int k=4*(j*W+i);
            double x=i+0.5-W/2,y=j+0.5-H/2,u=Math.Abs(x),r=Math.Sqrt(x*x+y*y);
            double atRing=S(147,197,r);
            double top=39-11*S(0,180,u)-S(180,550,u)+atRing*(1-S(170,310,u))*15;
            double bottom=144-14*S(85,200,u)-76*S(220,580,u)-atRing*(1-S(170,290,u))*12;
            double f=S(top-17,top,y)*(1-S(bottom-4,bottom+12,y))*(1-S(476,590,u));
            double hidden=S(top,top+9,y)*(1-S(bottom-13,bottom-4,y))*(1-S(386,476,u));
            double m=1-S(187,201,r);
            // Divide out transmittance rather than multiplying each layer by a mask.
            // Hidden overlap protects full coverage under bilinear filtering and mipmaps.
            byte a=src[k+3];
            byte af=Q(a*f);
            double rem=Residual(a,af);
            byte am=Q(rem*m);
            byte ab=Q(Residual(rem,am)*S(157,179,r)*(1-(af==255?hidden:0)));
            // At the tips, split the remaining transmission on the back side
            // before rounding. This avoids a hard notch at alpha 254 -> 255.
            if (r>201 && f>=0.70) {
                ab=Q(Residual(a,0.70*a)*(1-S(0.70,1,f)));
                af=Q(Residual(a,ab));
            }
            disk[k+3]=af;mid[k+3]=am;back[k+3]=ab;
            int clear=4*((H-1-j)*W+i);
            for(int ch=0;ch<3;ch++) {
                byte c=src[k+ch];
                if (f>0 || (y>=top-24 && y<=bottom+20 && u<610)) disk[k+ch]=c;
                if (r<208) mid[k+ch]=Q(c+hidden*(src[clear+ch]-c));
                if (r>150) back[k+ch]=c;
            }
            // Inside the opaque shadow, factor the emission out of the black
            // underlay. Solve the smallest valid front coverage for each RGB
            // channel, so the disk can cross the horizon without a black patch.
            if(r<177 && am==255 && af>0 && a==255) {
                double least=0;
                for(int ch=0;ch<3;ch++) {
                    int c=src[k+ch],under=mid[k+ch];
                    if(under>c && under-c<=3) {under=c;mid[k+ch]=(byte)c;}
                    if(c>under) least=Math.Max(least,255.0*(c-under)/(255-under));
                    if(c<under) least=Math.Max(least,255.0*(under-c)/under);
                }
                af=Q(Math.Ceiling(least+(af-least)*S(149,177,r)));
                disk[k+3]=af;
                for(int ch=0;ch<3;ch++) {
                    double under=mid[k+ch];
                    disk[k+ch]=af==0?(byte)0:Q(under+255*(src[k+ch]-under)/af);
                }
            }
            Orbit.Pack(map,k,x,y,r,f,a);
        }
        for(int n=0;n<4;n++) Pixels.Write(dst[n],Pixels.Parts[n]);
    }
    // Verify the PNGs after a lossless round trip. RGB with alpha zero is immaterial.
    public static byte[] Check(out int maxError,out int alphaError) {
        byte[] src=Pixels.Read(Pixels.Art);
        var parts=new byte[3][];
        for(int n=0;n<3;n++) parts[n]=Pixels.Read(Pixels.Parts[n]);
        byte[] result=new byte[src.Length];
        alphaError=maxError=0;
        int mismatches=0;
        for(int k=0;k<src.Length;k+=4) {
            double a=0,b=0,g=0,r=0;
            for(int n=0;n<3;n++){
                var p=parts[n]; double t=p[k+3]/255.0;
                b=b*(1-t)+p[k]*t;g=g*(1-t)+p[k+1]*t;r=r*(1-t)+p[k+2]*t;a=a*(1-t)+t;
            }
            if(a>0) {
                result[k]=Q(b/a); result[k+1]=Q(g/a); result[k+2]=Q(r/a); result[k+3]=Q(255*a);
            }
            int d=Math.Abs(result[k+3]-src[k+3]); alphaError=Math.Max(d,alphaError);
            if (src[k+3]>0 || a>0)
                for(int ch=0;ch<3;ch++) d=Math.Max(d,Math.Abs(result[k+ch]-src[k+ch]));
            maxError=Math.Max(maxError,d);
            if(d>0) mismatches++;
        }
        Console.WriteLine("Recomposite: max RGB/A error {0}, alpha {1}, differing visible pixels {2}",maxError,alphaError,mismatches);
        if(maxError>1 || alphaError>0) throw new InvalidDataException("Lossy layer composition");
        return result;
    }
}
