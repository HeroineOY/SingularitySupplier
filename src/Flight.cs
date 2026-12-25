using System;
using System.IO;
using UnityEngine;

namespace SingularitySupplier {
    // Required by ONI CameraController.SetFollowTarget / ClearFollowTarget,
    // which unconditionally invoke followTarget.GetComponent<KMonoBehaviour>().Trigger(...).
    internal sealed class FollowAnchor : KMonoBehaviour { }

    // One set of assets for all docks. Sprites reference atlas rectangles, not copies.
    internal sealed class Flight {
        const int Frames=32,NeutronFrames=16;
        static readonly string[] Names={"lens","horizon","disk"};
        static Sprite[][] sprites;
        static Texture2D[] textures;
        static Sprite[] neutronSprites;
        static Texture2D neutronTex;
        static Material material;
        static int users,nextSlot;
        static int ResolveFxLayer() {
            int l=LayerMask.NameToLayer("PlaceWithDepth");
            return l>=0?l:0;
        }
        readonly GameObject root;
        readonly SpriteRenderer[] parts=new SpriteRenderer[3];
        readonly LensWarp lensWarp;
        readonly int world,slot,orderBase;
        float roll,rate,clock,hoverClock,lastAlpha=1f;
        float smoothVx,smoothVy,smoothAx,diskLagY;
        int last=-1;
        internal Transform FollowTransform { get { return root!=null?root.transform:null; } }
        internal Vector3 CurrentPos { get { return root!=null?root.transform.position:Vector3.zero; } }
        internal float CurrentRoll { get { return roll; } }
        internal int OrderBase { get { return orderBase; } }
        static void Acquire() {
            if(users!=0){users++;return;}
            var shader=Shader.Find("Sprites/Default");
            if(shader==null)throw new InvalidOperationException("Sprites/Default not found");
            material=new Material(shader);
            textures=new Texture2D[3]; sprites=new Sprite[3][];
            var path=Path.Combine(Mod.Root,"art");
            float ppu=int.Parse(File.ReadAllText(Path.Combine(path,"width.txt")))/3f;
            for(int n=0;n<3;n++){
                var tex=textures[n]=new Texture2D(2,2,TextureFormat.RGBA32,false);
                if(!ImageConversion.LoadImage(tex,File.ReadAllBytes(Path.Combine(path,Names[n]+".png")),true))
                    throw new InvalidDataException(Names[n]);
                tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;
                int w=tex.width/4,h=tex.height/8;
                sprites[n]=new Sprite[Frames];
                for(int f=0;f<Frames;f++){
                    var rect=new Rect(w*(f%4),h*(7-f/4),w,h);
                    sprites[n][f]=Sprite.Create(tex,rect,new Vector2(0.5f,0.5f),ppu,0,SpriteMeshType.FullRect);
                }
            }
            string nsFile=Path.Combine(path,"neutron.png");
            if(File.Exists(nsFile)) {
                neutronTex=new Texture2D(2,2,TextureFormat.RGBA32,false);
                if(ImageConversion.LoadImage(neutronTex,File.ReadAllBytes(nsFile),true)) {
                    neutronTex.wrapMode=TextureWrapMode.Clamp;neutronTex.filterMode=FilterMode.Bilinear;
                    int nw=neutronTex.width/4,nh=neutronTex.height/4;
                    float nPpu=nw/Balance.NeutronSizeCells;
                    neutronSprites=new Sprite[NeutronFrames];
                    for(int f=0;f<NeutronFrames;f++) {
                        var rect=new Rect(nw*(f%4),nh*(3-f/4),nw,nh);
                        neutronSprites[f]=Sprite.Create(neutronTex,rect,new Vector2(0.5f,0.5f),nPpu,0,SpriteMeshType.FullRect);
                    }
                }
            }
            users=1;
            TransferFx.Acquire();
        }
        internal Flight(int worldId,Vector3 pos) {
            try { Acquire(); }
            catch { ReleaseAssets();throw; }
            try {
                world=worldId;slot=nextSlot++;
                hoverClock=(slot*0.73f)%6.283f;
                int layer=ResolveFxLayer();
                root=new GameObject("Singularity");
                root.layer=layer;
                root.AddComponent<FollowAnchor>();
                root.transform.position=OffsetPos(pos,0);
                orderBase=(slot%180)*7+2;
                if(layer>0) {
                    try {lensWarp=new LensWarp(root.transform,orderBase-2,layer);}
                    catch(Exception ex){Debug.LogWarning("[SingularitySupplier] Lens effect unavailable: "+ex);}
                }
                for(int n=0;n<3;n++) {
                    var child=new GameObject("SS_"+Names[n]);
                    child.layer=layer;
                    child.transform.SetParent(root.transform,false);
                    if(n==1) child.transform.localScale=new Vector3(Balance.HorizonScale,Balance.HorizonScale,1);
                    var renderer=parts[n]=child.AddComponent<SpriteRenderer>();
                    renderer.sharedMaterial=material; renderer.sortingOrder=orderBase+n;
                }
                Render(pos,0,0,0,0,false);
            } catch { Release();throw; }
        }
        Vector3 OffsetPos(Vector3 pos,float bobY){return new Vector3(pos.x,pos.y+bobY,pos.z-0.001f*(slot%64));}
        internal void Render(Vector3 pos,float vx,float vy,float ax,float dt,bool paused) {
            if(root==null)return;
            bool visible=ClusterManager.Instance!=null && ClusterManager.Instance.activeWorldId==world;
            if(root.activeSelf!=visible)root.SetActive(visible);
            if(!paused && dt>0) {
                float step=Mathf.Min(dt,0.05f);
                float alpha=1f-Mathf.Exp(-10f*step);
                float accAlpha=1f-Mathf.Exp(-7.5f*step);
                smoothVx+=alpha*(vx-smoothVx);
                smoothVy+=alpha*(vy-smoothVy);
                smoothAx+=accAlpha*(ax-smoothAx);

                float speed=Mathf.Sqrt(smoothVx*smoothVx+smoothVy*smoothVy);
                float speedFrac=Mathf.Clamp01(speed/Balance.Speed);
                // Dynamic orbital plasma spin: calm 14 fps hover -> surges up to 28 fps under thrust.
                float spinRate=Mathf.Lerp(14f,28f,speedFrac);
                clock=(clock+step*(spinRate/16f))%2f;
                hoverClock+=step;

                // Classic flying saucer kinematics:
                // - Gentle vertical hover float + micro-sway when hovering/idle
                // - Forward pitch into horizontal velocity (-22 deg right, +22 deg left)
                // - Bounded thrust-vector acceleration lean (-10 deg * ax/Accel)
                // - Pure vertical climbs/dives remain level (0 deg) while disk compresses subtly
                float hoverBlend=1f-Mathf.Clamp01(speed/1.8f);
                float swayDeg=Mathf.Sin(hoverClock*1.25f)*1.9f*hoverBlend;
                float velRatio=Mathf.Clamp(smoothVx/Balance.Speed,-1f,1f);
                float accRatio=Mathf.Clamp(smoothAx/Balance.Accel,-1f,1f);
                float targetRoll=Mathf.Clamp(-22f*velRatio-10f*accRatio+swayDeg,-Balance.MaxTilt,Balance.MaxTilt);
                Balance.SaucerTilt(ref roll,ref rate,targetRoll,step);

                float vyRatio=Mathf.Clamp(smoothVy/Balance.Speed,-1f,1f);
                float targetLag=-0.010f*vyRatio;
                diskLagY+=(targetLag-diskLagY)*(1f-Mathf.Exp(-10f*step));
            }
            if(!visible)return;

            float liveSpeed=Mathf.Sqrt(smoothVx*smoothVx+smoothVy*smoothVy);
            float liveHover=1f-Mathf.Clamp01(liveSpeed/1.8f);
            float bobY=Mathf.Sin(hoverClock*2.6f)*0.052f*liveHover;
            root.transform.position=OffsetPos(pos,bobY);

            // Dynamic disk perspective squash/stretch under thrust; horizon stays circular & upright.
            float absVx=Mathf.Clamp01(Mathf.Abs(smoothVx)/Balance.Speed);
            float absVy=Mathf.Clamp01(Mathf.Abs(smoothVy)/Balance.Speed);
            float sx=1f+0.055f*absVx+0.03f*absVy;
            float sy=1f-0.035f*absVx-0.045f*absVy;
            var rot=Quaternion.Euler(0,0,roll);
            var diskScale=new Vector3(sx,sy,1f);
            var diskOffset=new Vector3(0f,diskLagY,0f);
            parts[0].transform.localRotation=rot;
            parts[0].transform.localScale=diskScale;
            parts[0].transform.localPosition=diskOffset;
            parts[2].transform.localRotation=rot;
            parts[2].transform.localScale=diskScale;
            parts[2].transform.localPosition=diskOffset;

            // Subtle breathing on upright event horizon only when hovering.
            float hPulse=Balance.HorizonScale*(1f+0.008f*Mathf.Sin(hoverClock*2.6f+1.2f)*liveHover);
            parts[1].transform.localScale=new Vector3(hPulse,hPulse,1f);

            bool inOverlay=OverlayScreen.Instance!=null && OverlayScreen.Instance.GetMode()!=OverlayModes.None.ID;
            if(lensWarp!=null)lensWarp.SetVisible(!inOverlay);
            float targetAlpha=inOverlay?0.28f:1f;
            if(Mathf.Abs(targetAlpha-lastAlpha)>0.001f) {
                lastAlpha=targetAlpha;
                var tint=new Color(1f,1f,1f,targetAlpha);
                for(int i=0;i<3;i++)parts[i].color=tint;
            }
            int f=(int)(clock*16)%Frames;
            if(f==last)return;
            last=f;
            for(int i=0;i<3;i++)parts[i].sprite=sprites[i][f];
        }
        internal void Release() {
            if(lensWarp!=null)lensWarp.Release();
            UnityEngine.Object.Destroy(root);
            if(--users!=0)return;
            nextSlot=0;
            TransferFx.Release();
            ReleaseAssets();
        }
        static void ReleaseAssets() {
            if(sprites!=null)foreach(var sheet in sprites)if(sheet!=null)foreach(var s in sheet) UnityEngine.Object.Destroy(s);
            if(textures!=null)foreach(var t in textures) UnityEngine.Object.Destroy(t);
            if(neutronSprites!=null)foreach(var s in neutronSprites) if(s!=null)UnityEngine.Object.Destroy(s);
            if(neutronTex!=null)UnityEngine.Object.Destroy(neutronTex);
            UnityEngine.Object.Destroy(material);
            sprites=null;textures=null;neutronSprites=null;neutronTex=null;material=null;
        }
        internal sealed class NeutronView {
            readonly GameObject go;
            readonly SpriteRenderer renderer;
            readonly int world,slotOffset;
            float clock,angle,lastAlpha=1f;
            int lastFrame=-1;
            internal Vector3 CurrentPos { get { return go!=null?go.transform.position:Vector3.zero; } }
            internal NeutronView(int worldId,Vector3 pos,int index) {
                world=worldId;slotOffset=index;
                clock=(index*0.33f)%1f;
                go=new GameObject("SS_Neutron_"+index);
                go.layer=ResolveFxLayer();
                go.transform.position=pos;
                renderer=go.AddComponent<SpriteRenderer>();
                if(material!=null)renderer.sharedMaterial=material;
                if(neutronSprites!=null && neutronSprites.Length>0)renderer.sprite=neutronSprites[0];
            }
            internal void Render(Vector3 pos,float vx,float vy,float orbitAngle,float depthSign,bool orbiting,float dt,bool paused,int hostOrderBase) {
                if(go==null || neutronSprites==null)return;
                bool visible=ClusterManager.Instance!=null && ClusterManager.Instance.activeWorldId==world;
                if(go.activeSelf!=visible)go.SetActive(visible);
                float speed=Mathf.Sqrt(vx*vx+vy*vy);
                float speedFrac=Mathf.Clamp01(speed/Balance.NeutronSpeed);
                if(!paused && dt>0f) {
                    float step=Mathf.Min(dt,0.05f);
                    float fps=Mathf.Lerp(10f,22f,speedFrac);
                    clock=(clock+step*fps/NeutronFrames)%1f;
                    float targetAngle=orbiting
                        ? -22f+14f*Mathf.Cos(orbitAngle)
                        : Mathf.Clamp(-28f*(vx/Balance.NeutronSpeed),-30f,30f);
                    angle+= (targetAngle-angle)*(1f-Mathf.Exp(-12f*step));
                }
                if(!visible)return;
                // 2.5D orbital parallax: pass behind the black hole on back half of ellipse, in front on near half.
                bool front=!orbiting || depthSign>=0f;
                int order=front?hostOrderBase+3+(slotOffset%2):hostOrderBase-1;
                if(renderer.sortingOrder!=order)renderer.sortingOrder=order;
                float zOff=front?-0.004f-0.0005f*slotOffset:0.004f+0.0005f*slotOffset;
                go.transform.position=new Vector3(pos.x,pos.y,pos.z+zOff);
                go.transform.localRotation=Quaternion.Euler(0f,0f,angle);
                // Subtle depth perspective scale on orbit + jet stretch when racing on tasks.
                float pScale=orbiting?(0.92f+0.12f*Mathf.Clamp01((depthSign+1f)*0.5f)):(1f+0.06f*speedFrac);
                go.transform.localScale=new Vector3(pScale,pScale*(1f+0.08f*speedFrac),1f);

                bool inOverlay=OverlayScreen.Instance!=null && OverlayScreen.Instance.GetMode()!=OverlayModes.None.ID;
                float targetAlpha=inOverlay?0.28f:1f;
                if(Mathf.Abs(targetAlpha-lastAlpha)>0.001f) {
                    lastAlpha=targetAlpha;
                    renderer.color=new Color(1f,1f,1f,targetAlpha);
                }
                int f=((int)(clock*NeutronFrames))%NeutronFrames;
                if(f!=lastFrame) {
                    lastFrame=f;
                    renderer.sprite=neutronSprites[f];
                }
            }
            internal void Release() {
                if(go!=null)UnityEngine.Object.Destroy(go);
            }
        }
    }
}
