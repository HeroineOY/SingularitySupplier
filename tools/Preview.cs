using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;

static class Preview {
    // For each row the two outermost nonzero texels bound the projection of
    // its whole span under any roll. The moving rim stays within those extents.
    static void VerifyBounds(Orbit.Pose[] poses) {
        byte[] pixels=Pixels.Read(Pixels.Art);
        int[] half=new int[Pixels.H];
        for(int j=0;j<Pixels.H;j++) for(int i=0;i<Pixels.W;i++)
            if(pixels[4*(j*Pixels.W+i)+3]>0) half[j]=Math.Max(half[j],Math.Max(768-i,i-767));
        double margin=1e6;
        foreach(var state in poses) {
            double a=state.Roll*Math.PI/180,sa=Math.Abs(Math.Sin(a)),ca=Math.Cos(a);
            double mx=0,up=0,down=0;
            for(int j=0;j<half.Length;j++) {
                if(half[j]==0) continue;
                mx=Math.Max(mx,half[j]*ca+Math.Abs(j-511.5)*sa+1);
                up=Math.Max(up,half[j]*sa+(512-j)*ca);
                down=Math.Max(down,half[j]*sa+(j-511)*ca);
            }
            if(mx/1084>=0.605 || Math.Max(up,down)/1084>=0.44) throw new Exception("Sample bounds");
            margin=Math.Min(margin,Math.Min(576-122*Math.Abs(state.X)-mx*736/1084,
                Math.Min(484+108*state.Y-up*736/1084,386-108*state.Y-down*736/1084)));
            margin=Math.Min(margin,Math.Min(384-112*Math.Abs(state.X)-mx*446/1084,
                Math.Min(285+78*state.Y-up*446/1084,255-78*state.Y-down*446/1084)));
            margin=Math.Min(margin,Math.Min(384-190*Math.Abs(state.X)-mx*192/1084,
                Math.Min(270+72*state.Y-up*192/1084,270-72*state.Y-down*192/1084)));
        }
        if(margin<=2) throw new Exception("Viewport clipping");
        Console.WriteLine("Minimum viewport clearance before filtering: {0:F2} px",margin);
    }
    static void Verify(Orbit.Pose[] poses,Sprite sprite) {
        VerifyBounds(poses);
        double lo=0,hi=0,step=0;
        for (int n=0;n<=Orbit.Frames;n++) {
            Orbit.Pose p=poses[n];
            if(n<=336 && p.Roll!=0) throw new Exception("Hover / lift must stay level");
            if(n>0) step=Math.Max(step,Math.Abs(p.Roll-poses[n-1].Roll));
            lo=Math.Min(lo,p.Roll);hi=Math.Max(hi,p.Roll);
        }
        if(lo< -18.01 || lo> -17 || hi<17 || hi>18.01 || step>1 ||
           poses[Orbit.Frames].Roll!=0 || poses[Orbit.Frames].X!=0 || poses[Orbit.Frames].Y!=0)
            throw new Exception("Pose cycle failed");
        Console.WriteLine("Roll range {0:F3} to {1:F3} degrees, max step {2:F3}/frame",lo,hi,step);
        byte[] first=(byte[])sprite.Render(0,0,true).Clone();
        byte[] last=sprite.Render(Orbit.Seconds,0,true);
        int delta=0;
        for(int i=0;i<first.Length;i++) delta=Math.Max(delta,Math.Abs(first[i]-last[i]));
        if(delta>1) throw new Exception("Lighting discontinuity");
        Console.WriteLine("Lighting wrap at t=16 vs t=0: max byte delta {0}",delta);
        for(int d=-18;d<=18;d++) {
            var p=sprite.Render(0.43,d,true);
            for(int y=-199;y<199;y++) for(int x=-199;x<199;x++) {
                int k=4*((512+y)*1536+768+x);
                if (x*x+y*y<=190*190 && p[k+3]<255) throw new Exception("Rim alpha gap "+x+" "+y+" "+p[k+3]);
            }
        }
        Console.WriteLine("Opaque horizon / disk contact from -18 to +18 degrees: OK");
    }
    public static void Movie(string name,byte[] frame,Action<int> draw,int width=1920,int height=1080,int count=Orbit.Frames) {
        string file="tools/work/"+name+".mp4";
        var ff=new ProcessStartInfo("ffmpeg.exe",
          "-y -nostdin -hide_banner -loglevel error -f rawvideo -pix_fmt bgra -s "+width+"x"+height+" -r 60 -i pipe:0 "+
          "-an -vf scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -crf 15 -preset fast "+
          "-colorspace bt709 -color_trc bt709 -color_primaries bt709 -movflags +faststart -g 120 -threads 6 "+file);
        ff.UseShellExecute=false;ff.RedirectStandardInput=true;ff.CreateNoWindow=true;
        var sw=Stopwatch.StartNew();
        using(var proc=Process.Start(ff)) {
            using(var stream=proc.StandardInput.BaseStream) {
                for(int n=0;n<count;n++) {
                    draw(n);
                    stream.Write(frame,0,frame.Length);
                    if(n%120==119) Console.WriteLine("{0}/{1} frames, {2:F1}s",n+1,count,sw.Elapsed.TotalSeconds);
                }
            }
            proc.WaitForExit();
            if(proc.ExitCode!=0) throw new Exception("ffmpeg exit "+proc.ExitCode);
        }
        File.Copy(file,"preview/"+name+".mp4",true); File.Delete(file);
    }
    public static void Main(string[] args) {
        CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
        Directory.CreateDirectory("preview");
        Directory.CreateDirectory("tools/work");
        LayerBake.Run();
        int err,alpha;
        var check=LayerBake.Check(out err,out alpha);
        Sheet.Plate(check,err,alpha);
        var sprite=new Sprite();
        var poses=Orbit.Track();
        var bg=Sheet.Backdrop();
        var frame=new byte[bg.Length];
        Verify(poses,sprite);
        if(Array.IndexOf(args,"--stills")>=0) {
            foreach(int n in new int[]{0,43,174,270,405,486,584,687}) {
                Sheet.Frame(sprite,bg,frame,n,poses[n]);
                Pixels.Write(frame,"tools/work/"+n+".png",Sheet.Width,Sheet.Height);
            }
        } else Movie("motion",frame,n=>Sheet.Frame(sprite,bg,frame,n,poses[n]));
    }
}
