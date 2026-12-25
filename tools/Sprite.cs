using System;
using System.Threading.Tasks;

// CPU reference for the material. The working frame is in disk coordinates.
// Inverse sample the independently upright horizon there, then project the result.
// Keep premultiplied RGB until after the last resampling operation.
sealed class Sprite {
    const int W=Pixels.W,H=Pixels.H;
    struct Layer {
        public float B,G,R,A; // premultiplied, units of 1/255 except alpha
        public Layer(byte[] src,int k) {
            A=src[k+3]/255f; B=A*src[k]; G=A*src[k+1]; R=A*src[k+2];
        }
    }
    struct Cell {
        public Layer Far,Near;
        public float U,V,P,Q;
    }
    readonly Cell[] field=new Cell[W*H];
    readonly Layer[] middle=new Layer[W*H];
    readonly int[] span=new int[H];
    readonly byte[][] mip={new byte[4*W*H],new byte[W*H],new byte[W*H/4],new byte[W*H/16]};
    public Sprite() {
        var a=Pixels.Read(Pixels.Parts[0]);var b=Pixels.Read(Pixels.Parts[1]);
        var c=Pixels.Read(Pixels.Parts[2]);var l=Pixels.Read(Pixels.Parts[3]);
        for(int i=0;i<field.Length;i++) {
            int k=i*4,x=i%W;
            field[i].Far=new Layer(a,k);field[i].Near=new Layer(c,k);
            middle[i]=new Layer(b,k);
            field[i].U=(l[k+2]-128)/127f;field[i].V=(l[k+1]-128)/127f;
            field[i].P=(l[k]-128)/127f;field[i].Q=(l[k+3]-128)/127f;
            if (a[k+3]+c[k+3]+b[k+3]>0)
                span[i/W]=Math.Max(span[i/W],Math.Abs(x-W/2)+1);
        }
    }
    public static void Illuminate(ref float b,ref float g,ref float r,float u,float v,float p,float q,float rim,Orbit.Phase t) {
        float outer=u*t.C0+v*t.S0, inner=p*t.C1+q*t.S1;
        float wave=0.65f*outer+0.81f*inner;
        float flare=Math.Max(0,wave);
        float heat=0.50f*wave+0.58f*flare*flare+0.075f*rim+0.035f*t.Beat;
        // Expose the existing gas, from deep orange to white gold.
        // Heating is proportional to the light already present: black stays black.
        if(heat>=0) {
            b+=heat*(0.67f*g-0.63f*b);
            g+=heat*(0.64f*r-0.55f*g);
            r+=heat*0.17f*r;
            g=Math.Min(g,r); b=Math.Min(b,g);
        } else {
            b+=heat*0.78f*b; g+=heat*0.68f*g; r+=heat*0.28f*r;
        }
    }
    public double Cos=1,Sin=0;
    static float Bilin(float a,float b,float c,float d,float u,float v) {
        a+=(b-a)*u; c+=(d-c)*u; return a+(c-a)*v;
    }
    Layer Core(double x,double y) {
        double qx=Cos*x-Sin*y+(W-1)*0.5,qy=Sin*x+Cos*y+(H-1)*0.5;
        int ix=(int)qx,iy=(int)qy,key=iy*W+ix;
        float u=(float)(qx-ix),v=(float)(qy-iy);
        Layer tl=middle[key],tr=middle[key+1],bl=middle[key+W],br=middle[key+W+1],o;
        o.A=Bilin(tl.A,tr.A,bl.A,br.A,u,v);o.B=Bilin(tl.B,tr.B,bl.B,br.B,u,v);
        o.G=Bilin(tl.G,tr.G,bl.G,br.G,u,v);o.R=Bilin(tl.R,tr.R,bl.R,br.R,u,v);
        return o;
    }
    static byte Color(float c,float a) {return (byte)(c<=0?0:c>=a?a+0.5f:c+0.5f);}
    public byte[] Render(double time,double degrees,bool lit) {
        Cos=Math.Cos(degrees*Math.PI/180);Sin=Math.Sin(degrees*Math.PI/180);
        var t=new Orbit.Phase(time);
        byte[] dest=mip[0];
        Parallel.For(0,H,j=>{
            float y=j-511.5f;
            int end=W/2+span[j];
            for(int i=W-end;i<end;i++) {
                int n=j*W+i,k=n*4;
                Cell cell=field[n];
                Layer near=cell.Near,far=cell.Far;
                float x=i-767.5f,rr=x*x+y*y,trans=1-near.A;
                float b=far.B,g=far.G,r=far.R,a=far.A;
                float rim=0;
                if (rr<204*204 && trans>0) {
                    Layer center=Core(x,y);
                    float through=1-center.A;
                    b=b*through+center.B;g=g*through+center.G;r=r*through+center.R;
                    a=a*through+center.A;
                    // Rim illumination travels independently of the two disk radii.
                    float worldX=(float)(x*Cos-y*Sin), worldY=(float)(x*Sin+y*Cos);
                    rim=center.A*trans*(worldX*t.RimC+worldY*t.RimS)/194f;
                }
                b=b*trans+near.B;g=g*trans+near.G;r=r*trans+near.R;
                a=(a*trans+near.A)*255;
                if(lit && a>0) {
                    Illuminate(ref b,ref g,ref r,cell.U,cell.V,cell.P,cell.Q,rim,t);
                }
                dest[k]=Color(b,a);dest[k+1]=Color(g,a);dest[k+2]=Color(r,a);
                dest[k+3]=(byte)(a+0.5f);
            }
        });
        for (int i=1;i<mip.Length;i++) Reduce(mip[i-1],mip[i],W>>i,H>>i);
        return dest;
    }
    static void Reduce(byte[] src,byte[] dest,int w,int h) {
        Parallel.For(0,h,j=>{
            int idx=16*w*j,row=8*w,stop=(j+1)*w*4;
            for(int k=j*w*4;k<stop;k+=4,idx+=8) {
                for(int c=0;c<4;c++) {
                    int p=idx+c;
                    dest[k+c]=(byte)((src[p]+src[p+4]+src[p+row]+src[p+4+row]+2)>>2);
                }
            }
        });
    }
    // Subpixel positioning, including when the grid view moves less than a pixel per frame.
    public void Place(byte[] frame,int fw,int fh,double cx,double cy,double visualWidth) {
        int level=visualWidth>=690 ? 0 : visualWidth>=345 ? 1 : visualWidth>=172 ? 2 : 3;
        int w=W>>level,h=H>>level;
        byte[] tex=mip[level];
        double zoom=1084.0/visualWidth/(1<<level);
        double dx=zoom*Cos,dy=zoom*Sin;
        double limitX=visualWidth*0.605,limitY=visualWidth*0.44;
        int begin=Math.Max(0,(int)(cx-limitX)),end=Math.Min(fw,(int)Math.Ceiling(cx+limitX));
        int top=Math.Max(0,(int)(cy-limitY)),bottom=Math.Min(fh,(int)Math.Ceiling(cy+limitY));
        Parallel.For(top,bottom,j=>{
            double lx=begin+0.5-cx, ly=j+0.5-cy;
            double u=(w-1)*0.5+lx*dx+ly*dy, v=(h-1)*0.5+ly*dx-lx*dy;
            int k=(j*fw+begin)*4;
            for(int i=begin;i<end;i++,u+=dx,v-=dy,k+=4) {
                if(u<0 || u>=w-1 || v<0 || v>=h-1) continue;
                int x=(int)u,y=(int)v;
                int p=4*(y*w+x),q=p+4*w;
                float a=(float)(u-x), b=(float)(v-y);
                float alpha=Bilin(tex[p+3],tex[p+7],tex[q+3],tex[q+7],a,b);
                if(alpha==0) continue;
                float tr=1-alpha/255f;
                for(int c=0;c<3;c++) {
                    float fg=Bilin(tex[p+c],tex[p+4+c],tex[q+c],tex[q+4+c],a,b);
                    frame[k+c]=Color(fg+frame[k+c]*tr,255);
                }
            }
        });
    }
}
