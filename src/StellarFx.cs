using UnityEngine;

namespace SingularitySupplier {
    internal sealed partial class TransferFx {
        static readonly Color32 Ink=new Color32(51,25,53,255),Violet=new Color32(176,92,232,255),
            Gold=new Color32(255,157,44,255),Cream=new Color32(255,243,195,255),
            Blue=new Color32(35,117,248,255),Ice=new Color32(99,236,255,255),White=new Color32(246,255,255,255);
        const float Tau=2f*Mathf.PI;

        static Vector2 Dir(float t){return new Vector2(Mathf.Cos(t),Mathf.Sin(t));}
        static Vector2 Normal(Vector2 v){return new Vector2(-v.y,v.x);}
        void Flat(Vector2 pt,float z,Color32 color) {
            verts.Add(new Vector3(pt.x,pt.y,z));cols.Add(color);uvs.Add(UvBeam.center);
        }
        void Disc(Vector2 at,float z,float radius,float ratio,Color32 color,int n=40) {
            int k=verts.Count;
            Flat(at,z,color);
            for(int i=0;i<n;i++) {
                Vector2 v=Dir(Tau*i/n);
                Flat(at+new Vector2(v.x*radius,v.y*radius*ratio),z,color);
                tris.Add(k);tris.Add(k+1+(i+1)%n);tris.Add(k+1+i);
            }
        }
        // Each pair ends one strip segment. Smooth falloff across the ribbon, tapered tips.
        void Pair(Vector2 at,Vector2 off,float z,Color32 tint,bool first) {
            int k=verts.Count;
            verts.Add(new Vector3(at.x-off.x,at.y-off.y,z));verts.Add(new Vector3(at.x+off.x,at.y+off.y,z));
            cols.Add(tint);cols.Add(tint);
            uvs.Add(new Vector2(UvBeam.center.x,UvBeam.yMin));uvs.Add(new Vector2(UvBeam.center.x,UvBeam.yMax));
            if(first)return;
            tris.Add(k-2);tris.Add(k);tris.Add(k-1);tris.Add(k-1);tris.Add(k);tris.Add(k+1);
        }
        void Arc(Vector2 center,float z,float radius,float ratio,float start,float sweep,float width,Color32 tint) {
            int samples=Mathf.Abs(sweep)>3.5f?32:20;
            for(int i=0;i<=samples;i++) {
                float u=(float)i/samples,t=start+sweep*u;
                Vector2 v=Dir(t),n=new Vector2(v.x*ratio,v.y).normalized;
                Vector2 at=center+new Vector2(v.x*radius,v.y*radius*ratio);
                Pair(at,n*(width*Mathf.Sin(Mathf.PI*u)),z,tint,i==0);
            }
        }
        void Ray(Vector2 a,Vector2 b,float z,float half,Color32 tint) {
            Vector2 n=Normal((b-a).normalized)*half;
            for(int i=0;i<=10;i++) {
                float t=i*0.1f;
                Pair(Vector2.Lerp(a,b,t),n*(0.24f+0.76f*t),z,
                    WithAlpha(tint,(tint.a/255f)*Jump.Ease(0f,0.44f,t)*(1f-Jump.Ease(0.85f,1f,t))),i==0);
            }
        }
        // Keep the silhouette open. Both accents grow out of the painted jets.
        void PolarFlash(Vector2 center,Vector2 axis,float z,float strength) {
            if(strength<=0f)return;
            Vector2 north=center+axis*0.17f,south=center-axis*0.15f;
            EmitQuad(north,z,0.16f+0.07f*strength,UvOrb,WithAlpha(Ice,0.91f*strength));
            EmitQuad(north,z,0.14f,UvStar,WithAlpha(White,strength));
            EmitQuad(south,z,0.14f,UvOrb,WithAlpha(Ice,0.8f*strength));
            Ray(center+axis*(0.20f+0.115f*strength),center+axis*0.09f,z,0.034f,WithAlpha(White,strength));
            Ray(center-axis*(0.17f+0.077f*strength),center-axis*0.08f,z,0.029f,WithAlpha(Ice,strength));
        }

        // One unmodified silhouette per pickup. Uniform scale only, no stretching or rotation.
        void Intake(Effect e,float z,float p) {
            Vector2 at=e.to,axis=Vector2.right;
            if(e.carrier!=null) {
                at=e.carrier.CurrentPos;axis=Dir(e.carrier.CurrentRoll*Mathf.Deg2Rad);
            }
            Vector2 offset=e.from-e.to;
            float side=Vector2.Dot(offset,axis)>0f?1f:-1f;
            bool near=offset.sqrMagnitude<0.44f*0.44f;
            float delay=0.023f*(e.lane%5);
            float u=Mathf.Clamp01((p-delay)/(0.90f-delay));
            Vector2 start=near?e.from+axis*(side*0.22f)-Normal(axis)*0.34f:e.from;
            Vector2 rim=at+axis*(side*0.18f);
            // A short lift keeps co-located resources legible against the dark center.
            Vector2 ctrl=near?at+axis*(side*0.80f)-Normal(axis)*0.32f:
                Vector2.Lerp(start,rim,0.54f)+Normal(axis)*(0.31f+0.06f*(e.lane%3));
            Vector2 pos=EvalQuad(start,ctrl,rim,u*u*(1.65f-0.65f*u));
            float width=(0.32f+0.1f*e.weight)*(1f-Jump.Ease(0.50f,1f,u));
            float alpha=Jump.Ease(0,0.075f,u)*(1f-Jump.Ease(0.8f,1f,u));
            DrawItem(e,pos,z,width,alpha);
            if(e.lane==0 && p>0.70f) {
                float t=Jump.Ease(0.70f,1f,p);
                Arc(at,z,0.345f-0.12f*t,1f,3.6f*t,5.6f,0.045f,WithAlpha(Cream,0.8f*Mathf.Sin(t*Mathf.PI)));
            }
        }

        // Sample each filament once for its dim outer sheath and bright, tapered inner strand.
        // The leading edge stops on the shrinking photon rim, keeping the shadow clear.
        void Filament(Vector2 center,float z,float angle,float sweep,float outer,float inner,
                      float width,float alpha,int seed) {
            if(alpha<=0.001f || outer<=inner)return;
            const int segments=20;
            int start=verts.Count;
            Vector2 last=Vector2.zero;
            for(int i=0;i<=segments;i++) {
                float u=(float)i/segments,v=1f-u;
                float t=angle+sweep*u*(0.73f+0.27f*u);
                float r=inner+(outer-inner)*v*(0.45f+0.55f*v);
                Vector2 d=Dir(t);
                float ridge=0.88f+0.12f*Mathf.Sin(16f*u+seed);
                Vector2 at=center+new Vector2(d.x*r,d.y*(inner+(r-inner)*0.71f));
                Vector2 normal=i==0?Normal(d):Normal((at-last).normalized);
                last=at;
                float profile=Mathf.Sin(u*Mathf.PI)*(0.28f+1.26f*u)*ridge;
                Color32 tint=Color32.Lerp(Violet,new Color32(255,100,39,255),Jump.Ease(0.08f,0.7f,u));
                Pair(at,normal*(width*profile),z,WithAlpha(tint,alpha*0.92f),i==0);
            }
            for(int i=0;i<=segments;i++) {
                int idx=start+2*i;
                Vector2 a=verts[idx],b=verts[idx+1];
                float u=(float)i/segments;
                Color32 color=Color32.Lerp(Gold,Cream,Jump.Ease(0.4f,1f,u));
                Pair((a+b)*0.5f,(b-a)*0.096f,z,WithAlpha(color,alpha*Jump.Ease(0.03f,0.52f,u)),i==0);
            }
            // A split strand along one edge breaks up the regular spiral.
            if(seed%2==0)for(int i=2;i<=segments-3;i++) {
                int idx=start+2*i;
                Vector2 a=verts[idx],b=verts[idx+1];
                float u=(float)(i-2)/(segments-5);
                Pair(Vector2.Lerp(a,b,0.26f+0.14f*Mathf.Cos(6f*u)),(b-a)*0.082f,z,
                    WithAlpha(Gold,0.73f*alpha*Mathf.Sin(Mathf.PI*u)),i==2);
            }
        }

        void Collapse(Vector2 at,float z,float p,float roll) {
            if(p<=0f || p>=0.61f)return;
            float size=Jump.HoleScale(p);
            float fall=Jump.Ease(0.12f,0.47f,p);
            float tension=Jump.Ease(0f,0.18f,p)*(1f-Jump.Ease(0.36f,0.49f,p));
            float rim=0.224f*size;
            Vector2 axis=Dir(roll);
            if(tension>0f) {
                // Uneven, staggered streams bend inward. No closed outline around the origin.
                for(int i=0;i<7;i++) {
                    float seed=(i*0.618034f)%1f;
                    float phase=(i*0.371f)%1f;
                    float pull=Jump.Ease(0.07f+phase*0.15f,0.42f+phase*0.066f,p);
                    float strength=tension*Jump.Ease(phase*0.1f,0.16f+phase*0.06f,p);
                    float angle=roll+i*2.39996f+0.91f*pull-0.24f;
                    float outer=(0.69f+seed*0.36f)*(1f-0.88f*pull);
                    float inner=rim+(1f-pull)*(0.015f+0.064f*phase);
                    Filament(at,z,angle,1.09f+1.08f*seed+0.65f*pull,outer,inner,
                        (0.11f+0.078f*phase)*(1f-0.66f*pull),strength,i);
                }
                // Small points accelerate toward the same center at different times.
                for(int i=0;i<31;i++) {
                    float start=(i*0.381966f)%1f,delay=(i*0.729f)%1f;
                    float t=Jump.Ease(0.02f+delay*0.21f,0.32f+start*0.15f,p);
                    if(t<=0 || t>=1f)continue;
                    float heat=tension*Mathf.Sin(t*Mathf.PI);
                    Vector2 d=Dir(roll+i*2.4f+0.85f*t);
                    Vector2 point=at+d*rim+new Vector2(d.x,d.y*0.55f)*((0.50f+0.36f*start)*(1f-t));
                    if(i%2==0) {
                        Vector2 tail=point+(d-Normal(d)*0.64f)*(0.049f+0.17f*t);
                        Ray(tail,point,z,0.012f+0.016f*delay,WithAlpha(Gold,heat));
                    }
                    EmitQuad(point,z,0.023f+0.054f*delay,UvOrb,WithAlpha(Cream,heat));
                }
                // Accretion disk pinches into a horizontal seam before the last flash.
                for(int side=-1;side<=1;side+=2) {
                    Vector2 a=at+axis*(side*(0.94f-0.72f*fall));
                    Vector2 b=at+axis*(side*rim);
                    Ray(a,b,z,0.092f,WithAlpha(Gold,tension));
                    Ray(a,b,z,0.026f,WithAlpha(Cream,tension));
                }
            }
            float pinch=Jump.Ease(0.35f,0.457f,p)*(1f-Jump.Ease(0.457f,0.61f,p));
            if(pinch>0f) {
                float length=0.64f*(1f-Jump.Ease(0.424f,0.57f,p));
                EmitQuad(at,z,0.85f*pinch,UvOrb,WithAlpha(Violet,pinch*0.82f));
                EmitQuad(at,z,0.50f*pinch,UvOrb,WithAlpha(Gold,pinch));
                for(int side=-1;side<=1;side+=2) {
                    Vector2 a=at+axis*(side*length);
                    Ray(a,at,z,0.052f,WithAlpha(Gold,pinch));
                    Ray(a,at,z,0.016f,WithAlpha(Cream,pinch));
                }
                EmitQuad(at,z,0.42f*pinch,UvStar,WithAlpha(White,pinch));
                Disc(at,z,0.036f*pinch,1f,WithAlpha(Cream,pinch),16);
            }
        }

        void EmitJump(Jump j,float z) {
            float p=j.Progress;
            Vector2 a=j.from,b=j.to;
            if(j.star) {
                Vector2 axis=(b-a).normalized;
                float u=Jump.StarTravel(p),k=Jump.Streak(p);
                Vector2 head=Vector2.Lerp(a,b,u);
                float span=Mathf.Min(2.15f,(head-a).magnitude*0.74f)*(1f-Jump.Ease(0.70f,0.9f,p));
                Vector2 north=Dir((j.heading+90f)*Mathf.Deg2Rad);
                if(p<0.35f) {
                    float charge=Jump.Ease(0,0.23f,p)*(1f-Jump.Ease(0.26f,0.35f,p));
                    PolarFlash(head,north,z,charge);
                    Ray(head+north*(0.16f+0.32f*charge),head+north*0.11f,z,0.043f,WithAlpha(Ice,charge*Jump.Alignment(p)));
                }
                if(k>0f) {
                    Vector2 tail=head-axis*span;
                    if(span>0.03f) {
                        Ray(tail,head,z,0.139f,WithAlpha(Blue,0.86f*k));
                        Ray(tail,head,z,0.072f,WithAlpha(Ice,k));
                        Ray(tail,head,z,0.029f,WithAlpha(White,k));
                        for(int i=1;i<=3;i++) {
                            Vector2 mote=head-axis*(span*i/4f)+Normal(axis)*(0.072f*Mathf.Sin(4f*i+12f*p));
                            EmitQuad(mote,z,0.10f,UvStar,WithAlpha(Ice,k));
                        }
                    }
                    EmitQuad(head,z,0.46f,UvOrb,WithAlpha(Ice,k));
                    EmitQuad(head,z,0.29f,UvStar,WithAlpha(White,k));
                }
                if(p>0.78f)PolarFlash(b,north,z,Mathf.Sin(Jump.Ease(0.78f,1f,p)*Mathf.PI));
                return;
            }
            Collapse(a,z,p,j.heading*Mathf.Deg2Rad);
            // Concurrent destination seed -> reversed, ejecting white disk -> original dark center.
            float open=Jump.Ease(0.12f,0.72f,p),close=Jump.Ease(0.72f,0.97f,p);
            float power=(1f-close)*Jump.Ease(0f,0.055f,p);
            float core=0.046f+0.226f*open;
            if(power<=0f)return;
            EmitQuad(b,z,core*5.2f,UvOrb,WithAlpha(Violet,power*0.86f));
            Disc(b,z,core*1.1f,1f,WithAlpha(Ink,power));
            Disc(b,z,core*1.055f,1f,WithAlpha(Gold,power));
            Disc(b,z,core,1f,WithAlpha(Color32.Lerp(Ink,White,Jump.Ease(0.10f,0.54f,p)),power));
            Arc(b,z,core,1f,-p*5f,Tau,0.055f,WithAlpha(Cream,power));
            float size=0.08f+open*0.74f;
            for(int i=0;i<2;i++) {
                float angle=i*Mathf.PI-p*5f;
                Arc(b,z,core*1.22f,0.97f,angle,2.69f,0.061f,WithAlpha(Gold,open*power));
                Arc(b,z,core*1.37f,0.91f,angle-0.43f,1.77f,0.04f,WithAlpha(Cream,open*power));
                Arc(b,z,size,0.095f,angle,3.65f,0.095f,WithAlpha(Gold,open*power));
                Arc(b,z,size,0.078f,angle,3.65f,0.052f,WithAlpha(White,open*power));
                Arc(b,z,size*0.79f,0.056f,angle+0.41f,3.65f,0.039f,WithAlpha(Cream,open*power));
            }
            for(int i=0;i<8;i++) {
                float t=(p*1.8f+i*0.347f)%1f;
                Vector2 axis=Dir(i*2.4f-p*0.8f);
                Vector2 tip=b+axis*(core+0.27f*t*open);
                float flare=open*power*Mathf.Sin(t*Mathf.PI);
                Ray(tip-axis*0.16f*open,tip,z,0.034f,WithAlpha(Cream,flare));
                EmitQuad(tip,z,0.085f,UvStar,WithAlpha(White,flare));
            }
            EmitQuad(b,z,core*3.9f,UvStar,WithAlpha(White,power*open));
        }
    }
}
