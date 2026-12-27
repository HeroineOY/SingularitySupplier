using System;
using System.Collections.Generic;
using UnityEngine;

namespace SingularitySupplier {
    // One procedural mesh plus pooled renderers for the original, intact item icons.
    internal sealed partial class TransferFx : MonoBehaviour {
        enum Kind : byte { BlackHoleGather, BlackHoleDeliver, NeutronGather, NeutronDeliver, Signal }
        struct Effect {
            public Kind kind;
            public int worldId;
            public Vector2 from,to,ctrl;
            public float age,duration,weight;
            public Flight carrier;
            public Transform star;
            public Vector2 pole,axis;
            public Sprite icon;
            public Color tint;
            public int lane;
        }

        const int MaxEffects=96;
        static TransferFx instance;
        static Texture2D atlas;
        static Material fxMat;
        static int users;

        readonly List<Effect> active=new List<Effect>(MaxEffects);
        readonly List<Jump> jumps=new List<Jump>(16);
        internal static void Watch(Jump jump) {
            if(instance!=null && !instance.jumps.Contains(jump))instance.jumps.Add(jump);
        }
        readonly List<Vector3> verts=new List<Vector3>(1024);
        readonly List<Vector2> uvs=new List<Vector2>(1024);
        readonly List<Color32> cols=new List<Color32>(1024);
        readonly List<int> tris=new List<int>(1536);
        Mesh mesh;
        MeshRenderer meshRenderer;

        // 2x2 packed 64x64 procedural atlas UV rectangles (padding 1px inside each 32x32 cell):
        //   TL (0, 0.5): soft beam cross-section strip
        //   TR (0.5, 0.5): soft radial glow orb / mote
        //   BL (0, 0): crisp hollow ring (impact ripple)
        //   BR (0.5, 0): 4-point sharp diamond starburst
        static readonly Rect UvBeam=new Rect(0.03f,0.53f,0.44f,0.44f);
        static readonly Rect UvOrb=new Rect(0.53f,0.53f,0.44f,0.44f);
        static readonly Rect UvRing=new Rect(0.03f,0.03f,0.44f,0.44f);
        static readonly Rect UvStar=new Rect(0.53f,0.03f,0.44f,0.44f);

        internal static void Acquire() {
            users++;
            if(instance!=null)return;
            try {
                BuildAtlas();
                var shader=Shader.Find("Sprites/Default");
                if(shader==null || atlas==null)return;
                fxMat=new Material(shader);
                fxMat.mainTexture=atlas;
                var go=new GameObject("SingularityTransferFx");
                int layer=LayerMask.NameToLayer("PlaceWithDepth");
                go.layer=layer>=0?layer:0;
                instance=go.AddComponent<TransferFx>();
                instance.Init(go);
            } catch(Exception ex) {
                Debug.LogWarning("[SingularitySupplier] TransferFx init skipped: "+ex.Message);
            }
        }
        internal static void Release() {
            if(--users>0)return;
            users=0;
            if(instance!=null) {
                if(instance.mesh!=null)Destroy(instance.mesh);
                Destroy(instance.gameObject);
                instance=null;
            }
            if(fxMat!=null){Destroy(fxMat);fxMat=null;}
            if(atlas!=null){Destroy(atlas);atlas=null;}
        }

        void Init(GameObject go) {
            mesh=new Mesh();
            mesh.name="SS_TransferFxMesh";
            mesh.MarkDynamic();
            var mf=go.AddComponent<MeshFilter>();
            mf.sharedMesh=mesh;
            meshRenderer=go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial=fxMat;
            meshRenderer.sortingOrder=1450;
            meshRenderer.enabled=false;
        }

        static void BuildAtlas() {
            if(atlas!=null)return;
            const int S=64,H=32;
            atlas=new Texture2D(S,S,TextureFormat.RGBA32,false);
            atlas.wrapMode=TextureWrapMode.Clamp;
            atlas.filterMode=FilterMode.Bilinear;
            var px=new Color32[S*S];
            for(int y=0;y<S;y++) {
                for(int x=0;x<S;x++) {
                    bool right=x>=H,top=y>=H;
                    float lx=((x%H)+0.5f)/H*2f-1f;
                    float ly=((y%H)+0.5f)/H*2f-1f;
                    float r=Mathf.Sqrt(lx*lx+ly*ly);
                    float a=0f;
                    if(!right && top) {
                        // TL: vertical beam profile (bright core at ly=0, soft falloff to |ly|=1, gentle taper at ends)
                        float cross=Mathf.Clamp01(1f-Mathf.Abs(ly));
                        cross=cross*cross;
                        float endFade=Mathf.Clamp01(1f-Mathf.Max(0f,Mathf.Abs(lx)-0.78f)/0.22f);
                        a=cross*endFade;
                    } else if(right && top) {
                        // TR: soft radial glow orb
                        float d=Mathf.Clamp01(1f-r);
                        a=d*d*(0.65f+0.35f*d);
                    } else if(!right && !top) {
                        // BL: crisp glowing ring at r = 0.72
                        float dr=Mathf.Abs(r-0.72f)/0.20f;
                        float d=Mathf.Clamp01(1f-dr);
                        a=d*d;
                    } else {
                        // BR: sharp 4-point pulsar diamond star flare
                        float ax=Mathf.Abs(lx),ay=Mathf.Abs(ly);
                        float spikeH=Mathf.Clamp01(1f-ay*4.8f)*Mathf.Clamp01(1f-ax);
                        float spikeV=Mathf.Clamp01(1f-ax*4.8f)*Mathf.Clamp01(1f-ay);
                        float core=Mathf.Clamp01(1f-r*2.4f);
                        a=Mathf.Clamp01(Mathf.Max(core*core,Mathf.Max(spikeH*spikeH,spikeV*spikeV)));
                    }
                    byte ab=(byte)Mathf.Clamp(Mathf.RoundToInt(a*255f),0,255);
                    px[y*S+x]=new Color32(255,255,255,ab);
                }
            }
            atlas.SetPixels32(px);
            atlas.Apply(false,true);
        }

        internal static void SpawnBlackHoleGather(int worldId,Vector3 itemPos,Vector3 holePos,Flight view,float kg,Tag tag) {
            Spawn(Kind.BlackHoleGather,worldId,itemPos,holePos,0.62f,1f,view,kg,tag);
        }
        internal static void Signal(int worldId,Vector3 from,Vector3 to,Transform star) {
            Spawn(Kind.Signal,worldId,from,to,0.25f,1f,star:star);
        }
        internal static void SpawnBlackHoleDeliver(int worldId,Vector3 holePos,Vector3 targetPos) {
            Spawn(Kind.BlackHoleDeliver,worldId,holePos,targetPos,0.46f,-1f);
        }
        internal static void SpawnNeutronGather(int worldId,Vector3 itemPos,Vector3 starPos,Transform star) {
            Spawn(Kind.NeutronGather,worldId,itemPos,starPos,0.36f,1f,star:star);
        }
        internal static void SpawnNeutronDeliver(int worldId,Vector3 starPos,Vector3 targetPos,Transform star) {
            Spawn(Kind.NeutronDeliver,worldId,starPos,targetPos,0.38f,-1f,star:star);
        }

        static void Spawn(Kind kind,int worldId,Vector3 from,Vector3 to,float duration,float dirSign,Flight carrier=null,float kg=0f,Tag tag=default(Tag),Transform star=null) {
            if(instance==null)return;
            if(ClusterManager.Instance==null || ClusterManager.Instance.activeWorldId!=worldId)return;
            if(OverlayScreen.Instance!=null && OverlayScreen.Instance.GetMode()!=OverlayModes.None.ID)return;
            var list=instance.active;
            instance.lastCount=-1;
            if(list.Count>=MaxEffects)list.RemoveAt(0);
            Vector2 a=new Vector2(from.x,from.y),b=new Vector2(to.x,to.y);
            Vector2 d=b-a;
            float len=d.magnitude;
            Vector2 perp=len>1e-3f?new Vector2(-d.y/len,d.x/len):Vector2.up;
            // Deterministic alternating curvature for rich multi-target fan-out.
            float sign=(((list.Count&1)==0)?1f:-1f)*dirSign;
            bool isHole=kind==Kind.BlackHoleGather || kind==Kind.BlackHoleDeliver;
            float bend=isHole?Mathf.Min(len*0.26f,1.15f):Mathf.Min(len*0.10f,0.38f);
            Vector2 ctrl=(a+b)*0.5f+perp*(bend*sign);
            var e=new Effect {kind=kind,worldId=worldId,from=a,to=b,ctrl=ctrl,duration=duration,carrier=carrier,star=star};
            if(star!=null) {
                for(int i=list.Count-1;i>=0 && list[i].age<=0.001f;i--)
                    if(list[i].kind==kind && list[i].star==star)e.lane++;
            }
            if(kind==Kind.BlackHoleGather) {
                // An intake batch shares one rim pulse. Stagger neighboring items slightly.
                for(int i=list.Count-1;i>=0 && list[i].age<=0.001f;i--)
                    if(list[i].kind==kind && list[i].carrier==carrier)e.lane++;
                e.weight=Mathf.Clamp01(Mathf.Log10(1f+kg)*0.32f);
                var ui=Feedback.SafeItemSprite(null,tag);
                e.icon=ui!=null?ui.first:(PopFXManager.Instance!=null?PopFXManager.Instance.sprite_Resource:null);
                e.tint=ui!=null?ui.second:Color.white;
            }
            list.Add(e);
        }

        // Reuse SpriteRenderers for the actual resource icons, never create or move a world item.
        readonly List<SpriteRenderer> icons=new List<SpriteRenderer>();
        int iconCount,visibleIcons;
        void TrimIcons(int keep) {
            while(visibleIcons>keep) {
                var sr=icons[--visibleIcons];
                sr.enabled=false;sr.sprite=null;
            }
            visibleIcons=keep;
        }
        void DrawItem(Effect e,Vector2 at,float z,float width,float alpha) {
            if(e.icon==null || width<=0.002f || alpha<=0f || iconCount>=MaxEffects)return;
            var bounds=e.icon.bounds;
            float size=Mathf.Max(bounds.size.x,bounds.size.y);
            if(size<0.00001f)return;
            if(iconCount==icons.Count) {
                var go=new GameObject("SS_IntakeIcon");
                go.layer=gameObject.layer;
                go.transform.SetParent(transform,false);
                var sprite=go.AddComponent<SpriteRenderer>();
                sprite.sortingOrder=1451;
                icons.Add(sprite);
            }
            var sr=icons[iconCount++];
            float scale=width/size;
            sr.sprite=e.icon;
            Color ink=e.tint;
            ink.a=alpha;sr.color=ink;
            sr.transform.localScale=new Vector3(scale,scale,1f);
            sr.transform.position=new Vector3(at.x-bounds.center.x*scale,at.y-bounds.center.y*scale,z-0.005f);
            sr.enabled=true;
        }

        void LateUpdate() {
            if(mesh==null || meshRenderer==null)return;
            for(int i=jumps.Count-1;i>=0;i--)if(!jumps[i].active)jumps.RemoveAt(i);
            if(active.Count==0 && jumps.Count==0) {
                TrimIcons(0);
                if(meshRenderer.enabled)meshRenderer.enabled=false;
                return;
            }
            bool inOverlay=OverlayScreen.Instance!=null && OverlayScreen.Instance.GetMode()!=OverlayModes.None.ID;
            int activeWorld=ClusterManager.Instance!=null?ClusterManager.Instance.activeWorldId:-1;
            bool paused=SpeedControlScreen.Instance!=null && SpeedControlScreen.Instance.IsPaused;
            float dt=paused?0f:Mathf.Min(Time.unscaledDeltaTime,0.05f);
            if(paused && jumps.Count==0 && !inOverlay && meshRenderer.enabled && lastCount==active.Count && lastWorld==activeWorld)return;

            for(int i=active.Count-1;i>=0;i--) {
                var e=active[i];
                e.age+=dt;
                bool missing=(e.carrier!=null && e.carrier.FollowTransform==null) ||
                    (e.kind!=Kind.BlackHoleGather && e.kind!=Kind.BlackHoleDeliver && e.star==null);
                if(inOverlay || missing || e.age>=e.duration || e.worldId!=activeWorld)active.RemoveAt(i);
                else active[i]=e;
            }
            if(inOverlay || (active.Count==0 && jumps.Count==0)) {
                TrimIcons(0);
                if(meshRenderer.enabled)meshRenderer.enabled=false;
                return;
            }

            lastCount=jumps.Count==0?active.Count:-1;lastWorld=activeWorld;
            iconCount=0;
            verts.Clear();uvs.Clear();cols.Clear();tris.Clear();
            float z=Grid.GetLayerZ(Grid.SceneLayer.FXFront)-0.08f;
            // Keep the mesh below Unity's 16-bit index ceiling. Give current jumps priority.
            for(int i=0;i<jumps.Count && verts.Count<63000;i++)
                if(jumps[i].world==activeWorld)EmitJump(jumps[i],z);
            for(int i=active.Count-1;i>=0 && verts.Count<63000;i--)Emit(active[i],z);

            TrimIcons(iconCount);
            if(verts.Count==0) {
                if(meshRenderer.enabled)meshRenderer.enabled=false;
                return;
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetUVs(0,uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris,0);
            if(!meshRenderer.enabled)meshRenderer.enabled=true;
        }

        int lastCount=-1,lastWorld=-1;
        static Vector2 EvalQuad(Vector2 a,Vector2 ctrl,Vector2 b,float t) {
            float u=1f-t;
            return u*u*a+2f*u*t*ctrl+t*t*b;
        }

        void Emit(Effect e,float z) {
            float p=Mathf.Clamp01(e.age/e.duration);
            // Smooth envelope: snappy attack (0..0.18), glowing sustain, silky dissolve (0.55..1.0)
            float env=p<0.18f?(p/0.18f):(p>0.52f?(1f-(p-0.52f)/0.48f):1f);
            env=env*env*(3f-2f*env);

            bool isHole=e.kind==Kind.BlackHoleGather || e.kind==Kind.BlackHoleDeliver;
            if(e.kind==Kind.BlackHoleGather) {Intake(e,z,p);return;}
            if(e.star!=null) {e.axis=e.star.up;e.pole=e.star.position;}
            if(e.kind==Kind.Signal) {Dispatch(e,z,p);return;}
            bool isGather=e.kind==Kind.NeutronGather;
            bool hasArc=(e.to-e.from).sqrMagnitude>0.04f;

            if(isHole) {
                // BLACK HOLE SIGNATURE: Deep-violet shadow ribbon + rich amber-gold plasma arc + white-gold core
                Color32 outerCol=WithAlpha(new Color32(118,46,168,255),env*0.72f);
                Color32 midCol=WithAlpha(new Color32(255,152,32,255),env*0.92f);
                Color32 coreCol=WithAlpha(new Color32(255,244,205,255),env*0.95f);

                if(hasArc) {
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z,10,0.22f*(0.85f+0.3f*env),outerCol);
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z-0.001f,10,0.12f*(0.85f+0.3f*env),midCol);
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z-0.002f,10,0.048f,coreCol);

                    for(int m=0;m<3;m++) {
                        float mt=(p*1.35f+m*0.28f);
                        if(mt>1f)continue;
                        float mp=mt*mt*(3f-2f*mt);
                        Vector2 pos=EvalQuad(e.from,e.ctrl,e.to,mp);
                        float mAlpha=env*Mathf.Sin(mp*Mathf.PI);
                        EmitQuad(pos,z-0.003f,0.22f,UvOrb,WithAlpha(new Color32(255,170,45,255),mAlpha*0.85f));
                        EmitQuad(pos,z-0.004f,0.10f,UvOrb,WithAlpha(new Color32(255,252,232,255),mAlpha));
                    }
                }

                float radius=Mathf.Lerp(0.14f,0.58f,p);
                EmitQuad(e.to,z,radius*2f,UvRing,WithAlpha(Gold,env*0.92f));
                EmitQuad(e.to,z,radius*1.45f,UvRing,WithAlpha(Violet,env*0.65f));
                EmitQuad(e.to,z,0.30f+0.26f*Mathf.Sin(p*Mathf.PI),UvStar,WithAlpha(Cream,env));
                Arc(e.to,z,0.46f*p+0.08f,0.8f,p*3f,4.1f,0.042f,WithAlpha(Cream,env));
            } else {
                // NEUTRON STAR SIGNATURE: Crisp cobalt-cyan pulsar magnetic beam + pure-white bolt + diamond flare
                Color32 outerCol=WithAlpha(new Color32(36,138,255,255),env*0.78f);
                Color32 midCol=WithAlpha(new Color32(105,235,255,255),env*0.95f);
                Color32 coreCol=WithAlpha(new Color32(242,252,255,255),env);

                if(hasArc) {
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z,6,0.16f*(0.8f+0.3f*env),outerCol);
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z-0.001f,6,0.085f,midCol);
                    EmitCurvedBeam(e.from,e.ctrl,e.to,z-0.002f,6,0.036f,coreCol);

                    for(int m=0;m<2;m++) {
                        float mt=p*1.55f+m*0.32f;
                        if(mt>1f)continue;
                        Vector2 pos=EvalQuad(e.from,e.ctrl,e.to,mt);
                        float mAlpha=env*Mathf.Sin(mt*Mathf.PI);
                        EmitQuad(pos,z-0.003f,0.18f,UvOrb,WithAlpha(new Color32(82,225,255,255),mAlpha*0.90f));
                        EmitQuad(pos,z-0.004f,0.09f,UvStar,WithAlpha(new Color32(255,255,255,255),mAlpha));
                    }
                }

                // Short dipole arcs remain readable even for co-located pickup and delivery.
                if(e.lane==0)Dipole(e.pole,e.axis,z,0.17f+0.14f*Mathf.Sin(p*Mathf.PI),env);
                // Target sharp pulsar starburst + crisp cyan magnetic ring
                Vector2 impactPos=isGather?e.from:e.to;
                float flareSize=0.38f+0.30f*Mathf.Sin(p*Mathf.PI);
                float ringRad=isGather?Mathf.Lerp(0.42f,0.08f,p):Mathf.Lerp(0.10f,0.44f,p);
                EmitQuad(impactPos,z-0.002f,ringRad*2f,UvRing,WithAlpha(new Color32(88,232,255,255),env*0.92f));
                EmitQuad(impactPos,z-0.004f,flareSize,UvStar,WithAlpha(new Color32(235,252,255,255),env));
            }
        }

        void EmitCurvedBeam(Vector2 a,Vector2 ctrl,Vector2 b,float z,int segs,float width,Color32 col) {
            int baseV=verts.Count;
            float half=width*0.5f;
            for(int i=0;i<=segs;i++) {
                float t=(float)i/segs;
                Vector2 pt=EvalQuad(a,ctrl,b,t);
                Vector2 tan=2f*(1f-t)*(ctrl-a)+2f*t*(b-ctrl);
                float len=tan.magnitude;
                Vector2 n=len>1e-4f?new Vector2(-tan.y/len,tan.x/len):Vector2.up;
                // Slightly taper ends into source & target points
                float taper=0.55f+0.45f*Mathf.Sin(t*Mathf.PI);
                Vector2 off=n*(half*taper);
                float u=Mathf.Lerp(UvBeam.xMin,UvBeam.xMax,t);
                verts.Add(new Vector3(pt.x-off.x,pt.y-off.y,z));
                verts.Add(new Vector3(pt.x+off.x,pt.y+off.y,z));
                uvs.Add(new Vector2(u,UvBeam.yMin));
                uvs.Add(new Vector2(u,UvBeam.yMax));
                cols.Add(col);
                cols.Add(col);
                if(i<segs) {
                    int idx=baseV+i*2;
                    tris.Add(idx);tris.Add(idx+2);tris.Add(idx+1);
                    tris.Add(idx+1);tris.Add(idx+2);tris.Add(idx+3);
                }
            }
        }

        void EmitQuad(Vector2 center,float z,float size,Rect uv,Color32 col) {
            float h=size*0.5f;
            int idx=verts.Count;
            verts.Add(new Vector3(center.x-h,center.y-h,z));
            verts.Add(new Vector3(center.x-h,center.y+h,z));
            verts.Add(new Vector3(center.x+h,center.y+h,z));
            verts.Add(new Vector3(center.x+h,center.y-h,z));
            uvs.Add(new Vector2(uv.xMin,uv.yMin));
            uvs.Add(new Vector2(uv.xMin,uv.yMax));
            uvs.Add(new Vector2(uv.xMax,uv.yMax));
            uvs.Add(new Vector2(uv.xMax,uv.yMin));
            cols.Add(col);cols.Add(col);cols.Add(col);cols.Add(col);
            tris.Add(idx);tris.Add(idx+1);tris.Add(idx+2);
            tris.Add(idx);tris.Add(idx+2);tris.Add(idx+3);
        }

        static Color32 WithAlpha(Color32 c,float a) {
            c.a=(byte)Mathf.Clamp(Mathf.RoundToInt(a*255f),0,255);
            return c;
        }
    }
}
