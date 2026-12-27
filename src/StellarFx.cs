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
        void Dipole(Vector2 center,Vector2 axis,float z,float radius,float strength) {
            Vector2 a=center-axis*radius,b=center+axis*radius;
            for(int side=-1;side<=1;side+=2) {
                Vector2 ctrl=center+Normal(axis)*(radius*1.85f*side);
                EmitCurvedBeam(a,ctrl,b,z,9,0.075f,WithAlpha(Blue,strength));
                EmitCurvedBeam(a,ctrl,b,z,9,0.034f,WithAlpha(Ice,strength));
            }
            EmitQuad(a,z,0.15f,UvStar,WithAlpha(Ice,strength));
            EmitQuad(b,z,0.23f,UvStar,WithAlpha(White,strength));
        }
        void Dispatch(Effect e,float z,float p) {
            float k=Mathf.Sin(Mathf.PI*p);
            if((e.pole-e.from).sqrMagnitude<16f) {
                Vector2 head=EvalQuad(e.from,e.ctrl,e.pole,Jump.Ease(0,0.8f,p));
                Ray(e.from,head,z,0.033f,WithAlpha(Ice,0.8f*k));
                EmitQuad(head,z,0.24f,UvStar,WithAlpha(White,k));
            }
            Arc(e.from,z,0.39f,0.82f,p*4f,3.4f,0.05f,WithAlpha(Gold,k));
            Dipole(e.pole,e.axis,z,0.14f+0.21f*k,k);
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

        void EmitJump(Jump j,float z) {
            float p=j.Progress;
            Vector2 a=j.from,b=j.to;
            if(j.star) {
                Vector2 axis=(b-a).normalized;
                float u=Jump.StarTravel(p),k=Jump.Streak(p);
                Vector2 head=Vector2.Lerp(a,b,u);
                float span=Mathf.Min(3.5f,(head-a).magnitude);
                if(p<0.44f) {
                    float charge=Mathf.Sin(Mathf.PI*p/0.44f);
                    Dipole(a,Dir((j.heading+90f)*Mathf.Deg2Rad),z,0.2f+0.21f*charge,charge);
                    Ray(a-axis*0.18f,a+axis*0.82f,z,0.056f,WithAlpha(Ice,charge*Jump.Alignment(p)));
                }
                if(k>0f) {
                    Vector2 tail=head-axis*span;
                    Ray(tail,head,z,0.22f,WithAlpha(Blue,0.93f*k));
                    Ray(tail,head,z,0.125f,WithAlpha(Ice,k));
                    Ray(tail,head,z,0.052f,WithAlpha(White,k));
                    for(int i=1;i<=6;i++) {
                        Vector2 mote=head-axis*(span*i/7f)+Normal(axis)*(0.14f*Mathf.Sin(4f*i+12f*p));
                        EmitQuad(mote,z,0.16f,UvStar,WithAlpha(Ice,k));
                    }
                    EmitQuad(head,z,0.74f,UvOrb,WithAlpha(Ice,k));
                    EmitQuad(head,z,0.55f,UvStar,WithAlpha(White,k));
                }
                if(p>0.70f) {
                    float end=Jump.Ease(0.70f,1f,p),flash=Mathf.Sin(end*Mathf.PI);
                    Dipole(b,axis,z,0.43f-0.25f*end,flash);
                    EmitQuad(b,z,0.30f+end*0.88f,UvRing,WithAlpha(Ice,flash));
                }
                return;
            }
            if(p<0.62f) {
                float fade=Mathf.Sin(Mathf.PI*p/0.62f),r=0.067f+0.64f*(1f-Jump.Ease(0f,0.51f,p));
                Arc(a,z,r,1f,6f*p,4.8f,0.072f,WithAlpha(Gold,fade));
                Arc(a,z,r*1.29f,0.82f,6f*p+3f,3.6f,0.045f,WithAlpha(Violet,fade));
                if(p>0.32f) {
                    Disc(a,z,0.057f,1f,WithAlpha(Ink,fade));
                    EmitQuad(a,z,0.21f,UvRing,WithAlpha(Cream,fade));
                }
            }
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
