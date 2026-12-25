using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// Layout shared by the video and the inspection plate. No text is baked into the sprites.
static class Sheet {
    public const int Width=1920,Height=1080;
    const string White="#FAF8F4",Dim="#BAB8CC",Gold="#FFC56B",Bg="#181723",Muted="#625F72";
    const string Cn="Microsoft YaHei",En="Segoe UI";
    static readonly double[] marks={0,2,5.6,8.4,12.4,16};
    static readonly string[] stops={"悬停","升降","右飞","左飞","返回"};
    public static Graphics Open(Bitmap b) {
        Graphics g=Graphics.FromImage(b);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        return g;
    }
    static Color Col(string hex) { return ColorTranslator.FromHtml(hex); }
    static void Fill(Graphics g,string hex,int x,int y,int w,int h) {
        using(var b=new SolidBrush(Col(hex))) g.FillRectangle(b,x,y,w,h);
    }
    static void Line(Graphics g,string hex,float width,float x1,float y1,float x2,float y2) {
        using(var p=new Pen(Col(hex),width)) g.DrawLine(p,x1,y1,x2,y2);
    }
    static void Text(Graphics g,string label,float x,float y,float size,string color,bool strong=false,
                     int align=0,string family=Cn) {
        using(var format=StringFormat.GenericTypographic) 
        using(var b=new SolidBrush(Col(color)))
        using(var f=new Font(family,size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)) {
            format.Alignment=(StringAlignment)align;format.LineAlignment=StringAlignment.Center;
            format.FormatFlags|=StringFormatFlags.NoClip;
            g.DrawString(label,f,b,new PointF(x,y),format);
        }
    }
    static void Name(Graphics g,string subtitle) {
        Fill(g,Gold,60,55,6,44);
        Text(g,"奇点供应",88,75,44,White,true);
        Line(g,Muted,1,295.5f,60,295.5f,93);
        Text(g,subtitle,326,76,28,Dim);
    }
    public static byte[] Backdrop() {
        using(var b=new Bitmap(Width,Height,PixelFormat.Format32bppArgb))
        using(var g=Open(b)) {
            g.Clear(Col(Bg));
            using (var wash=new LinearGradientBrush(new Rectangle(0,0,1152,870),Col("#141420"),Col("#282436"),72)) 
                g.FillRectangle(wash,0,0,1152,870);
            Name(g,"分件动效");
            Text(g,"60 FPS",1092,77,25,Dim,true,2,En);
            Fill(g,"#F2EFE7",1152,0,768,540);
            Text(g,"浅色背景",1196,57,25,"#625A5B");
            Fill(g,"#2C293D",1152,540,768,540);
            for(int i=1;i<6;i++) Line(g,"#454156",1,1152.5f+i*128,540,1152.5f+i*128,1080);
            for(int i=-2;i<=2;i++) Line(g,"#454156",1,1152,810.5f+i*128,1920,810.5f+i*128);
            Text(g,"比例图",1188,604,24,Dim);
            Line(g,Gold,2,1440,957,1632,957);
            Line(g,Gold,2,1440,948,1440,966);
            Line(g,Gold,2,1632,948,1632,966);
            Fill(g,"#2C293D",1478,972,116,54);
            Text(g,"1.5 格",1536,996,26,Gold,true,1);
            return Pixels.Read(b);
        }
    }
    public static byte[] Footer(int n,Orbit.Pose state) {
        using(var b=new Bitmap(1152,210,PixelFormat.Format32bppArgb))
        using(var g=Open(b)) {
            g.Clear(Col(Bg));
            double time=n/60.0;
            Text(g,state.Label,60,57,32,White,true);
            double a=state.Roll*Math.PI/180.0;
            float dx=(float)(31*Math.Cos(a)),dy=(float)(31*Math.Sin(a));
            Line(g,Muted,1,850,57.5f,936,57.5f);
            Line(g,Gold,3,893-dx,57-dy,893+dx,57+dy);
            using (var pen=new SolidBrush(Col(Gold))) g.FillEllipse(pen,888,52,10,10);
            Text(g,"倾角",957,56,23,Dim);
            Text(g,Math.Abs(state.Roll).ToString("0.0")+"°",1092,56,29,Gold,true,2,En);
            for(int s=0;s<stops.Length;s++) {
                int lo=60+(int)Math.Round(1032*marks[s]/16),hi=60+(int)Math.Round(1032*marks[s+1]/16)-6;
                double frac=Pixels.Clamp((time-marks[s])/(marks[s+1]-marks[s]));
                bool live=time>=marks[s] && time<marks[s+1];
                Fill(g,"#464356",lo,112,hi-lo,4);
                if(frac>0) Fill(g,Gold,lo,112,(int)Math.Round((hi-lo)*frac),4);
                Text(g,stops[s],lo,155,23,live?Gold:Dim,live);
            }
            return Pixels.Read(b);
        }
    }
    public static void Frame(Sprite sprite,byte[] bg,byte[] frame,int n,Orbit.Pose state) {
        Buffer.BlockCopy(bg,0,frame,0,frame.Length);
        sprite.Render((double)n/Orbit.FPS,state.Roll,true);
        sprite.Place(frame,Width,Height,576+122*state.X,484+108*state.Y,736);
        sprite.Place(frame,Width,Height,1536+112*state.X,285+78*state.Y,446);
        sprite.Place(frame,Width,Height,1536+190*state.X,810+72*state.Y,192);
        byte[] stripe=Footer(n,state);
        for(int y=0;y<210;y++) Buffer.BlockCopy(stripe,1152*4*y,frame,(Width*(870+y))*4,1152*4);
    }
    static void Picture(Graphics g,Bitmap p,float cx,float cy,float display) {
        float w=p.Width*display/1084f,h=p.Height*display/1084f;
        g.DrawImage(p,new RectangleF(cx-w/2,cy-h/2,w,h));
    }
    public static void Plate(byte[] check,int max,int alpha) {
        using(var b=new Bitmap(1920,1250,PixelFormat.Format32bppArgb))
        using(var g=Open(b))
        using(var src=new Bitmap(Pixels.Art))
        using(var dst=Pixels.BitmapOf(check,1536,1024)) {
            g.Clear(Col(Bg));
            Name(g,"静态合成校验");
            Text(g,"1536 × 1024    /    RGBA PNG",1860,77,26,Dim,false,2,En);
            Fill(g,"#242233",0,148,1920,400);
            string[] labels={"后层    引力透镜与盘背","中层    视界与光子环","前层    吸积盘前带"};
            for(int i=0;i<3;i++) {
                if(i>0) Line(g,"#3E3B50",1,i*640+0.5f,192,i*640+0.5f,504);
                Text(g,"0"+(i+1),60+i*640,209,24,Gold,true,0,En);
                Text(g,labels[i],112+i*640,208,25,White);
                using(var p=new Bitmap(Pixels.Parts[i])) Picture(g,p,320+640*i,390,454);
            }
            Fill(g,"#F1EEE7",0,548,1920,555);
            Line(g,"#D0CBC3",1,960.5f,588,960.5f,1064);
            Text(g,"阶段 1 原图",60,617,29,"#514A48",true);
            Text(g,"三层合成",1020,617,29,"#514A48",true);
            Picture(g,src,480,854,710);
            Picture(g,dst,1440,854,710);
            Text(g,"0° 静止，关闭流光",60,1176,27,Dim);
            Text(g,"可见像素最大通道误差   "+max+"     /     Alpha 最大误差   "+alpha,1860,1176,27,Gold,true,2);
            b.Save("preview/layers.png",ImageFormat.Png);
        }
    }
}
