using System;
using UnityEngine;

namespace SingularitySupplier {
    // Runs on PlaceWithDepth (overlayCamera) after baseCamera captures _LitTex,
    // ensuring zero self-ghosting/feedback smear and zero 1-frame camera lag.
    internal sealed class LensDriver : MonoBehaviour {
        internal LensWarp owner;
        void LateUpdate() {
            if(owner!=null)owner.UpdateMesh();
        }
    }

    // Tight single-ring circular Schwarzschild gravitational lens hugging the photon rim.
    // Reuses ONI's existing CameraRenderTexture (_LitTex) with opaque Unlit/Texture (matching
    // Klei/PostFX/FullScreen RGB without Sprites/Default alpha darkening) and exact
    // overlayCamera.WorldToViewportPoint projection so the outer C1 boundary is seamless.
    internal sealed class LensWarp {
        const int Sectors=64,Rings=16;
        const int VertCount=Sectors*(Rings+1);
        // Photon arch outer rim = 0.286 cells; solid event horizon >= 0.216 cells.
        // Keep lensing strictly to ONE tight single ring right outside the photon rim
        // (0.20 -> 0.40 cells) with EinsteinR = 0.256 < 0.286 so r_src > 0 everywhere
        // outside the photon arch (eliminating the mid-ring black Einstein pinch line).
        const float InnerR=0.20f,OuterR=0.40f,EinsteinR=0.256f,MinSrcR=-0.16f;
        static Material warpMat;
        static Camera baseCam,renderCam;
        static CameraRenderTexture cachedCrt;
        static bool camFlip;
        static int lastCamFrame=-1;
        static int warpUsers;

        readonly GameObject go;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly LensDriver driver;
        readonly float[] srcX=new float[VertCount];
        readonly float[] srcY=new float[VertCount];
        readonly Vector2[] uvs=new Vector2[VertCount];
        Vector3 lastVp0,lastVpX,lastVpY;
        bool lastFlip,hasLast;

        static void EnsureCameraState() {
            int frame=Time.frameCount;
            if(frame==lastCamFrame)return;
            lastCamFrame=frame;
            var cc=CameraController.Instance;
            if(cc==null || cc.baseCamera==null) {
                baseCam=null;renderCam=null;cachedCrt=null;
                if(warpMat!=null)warpMat.mainTexture=null;
                return;
            }
            if(baseCam!=cc.baseCamera || cachedCrt==null) {
                baseCam=cc.baseCamera;
                cachedCrt=baseCam.GetComponent<CameraRenderTexture>();
            }
            renderCam=cc.overlayCamera!=null?cc.overlayCamera:baseCam;
            if(warpMat!=null && cachedCrt!=null) {
                camFlip=cachedCrt.ShouldFlip();
                var rt=cachedCrt.GetTexture();
                if(rt==null || !rt.IsCreated() || rt==baseCam.targetTexture)warpMat.mainTexture=null;
                else if(warpMat.mainTexture!=rt)warpMat.mainTexture=rt;
            } else if(warpMat!=null) {
                warpMat.mainTexture=null;
            }
        }

        internal LensWarp(Transform parent,int order,int layer) {
            warpUsers++;
            try {
                if(warpUsers==1) {
                    // Unlit/Texture ignores _LitTex.a (same RGB pass-through as Klei/PostFX/FullScreen),
                    // preventing the dark circular cutout caused by Sprites/Default's c.rgb *= c.a.
                    var shader=Shader.Find("Unlit/Texture")??Shader.Find("Sprites/Default");
                    if(shader!=null) {
                        warpMat=new Material(shader);
                        warpMat.renderQueue=2990;
                    }
                }
                go=new GameObject("SS_LensWarp");
                go.layer=layer;
                go.transform.SetParent(parent,false);
                // Sit behind all 64 dock Z-slots (0..-0.064) and back neutrons (+0.005),
                // while staying well in front of colony buildings/tiles.
                go.transform.localPosition=new Vector3(0f,0f,0.10f);

                mesh=new Mesh();
                mesh.name="SS_LensWarpMesh";
                mesh.MarkDynamic();

                var verts=new Vector3[VertCount];
                var cosTable=new float[Sectors];
                var sinTable=new float[Sectors];
                for(int s=0;s<Sectors;s++) {
                    float a=2f*Mathf.PI*s/Sectors;
                    cosTable[s]=Mathf.Cos(a);
                    sinTable[s]=Mathf.Sin(a);
                }

                // Strictly convex C1 compact-support Schwarzschild deflection:
                //   alpha(r) = (EinsteinR^2 / r) * ((OuterR - r) / (OuterR - EinsteinR))^2
                //   r_src(r) = r - alpha(r)
                // With EinsteinR (0.256) < photon rim (0.286), r_src stays strictly positive
                // across the entire visible ring (0.286..0.40) -> clean single-layer bending,
                // zero black Einstein pinch line, and exact C1 identity at OuterR.
                float invSpan=1f/(OuterR-EinsteinR);
                for(int r=0;r<=Rings;r++) {
                    float t=(float)r/Rings;
                    float rad=InnerR+(OuterR-InnerR)*(t*t*0.65f+t*0.35f);
                    float u=(OuterR-rad)*invSpan;
                    float deflect=(EinsteinR*EinsteinR/rad)*(u*u);
                    float rSrc=rad-deflect;
                    if(rSrc<MinSrcR)rSrc=MinSrcR;
                    int row=r*Sectors;
                    for(int s=0;s<Sectors;s++) {
                        int idx=row+s;
                        float cs=cosTable[s],sn=sinTable[s];
                        verts[idx]=new Vector3(cs*rad,sn*rad,0f);
                        srcX[idx]=cs*rSrc;
                        srcY[idx]=sn*rSrc;
                        uvs[idx]=new Vector2(0.5f,0.5f);
                    }
                }

                // Clockwise winding viewed from -Z camera (front-facing for Cull Back in Unlit/Texture).
                var tris=new int[Sectors*Rings*6];
                int p=0;
                for(int r=0;r<Rings;r++) {
                    int row0=r*Sectors,row1=(r+1)*Sectors;
                    for(int s=0;s<Sectors;s++) {
                        int sNext=(s+1)%Sectors;
                        tris[p++]=row0+s;tris[p++]=row1+sNext;tris[p++]=row1+s;
                        tris[p++]=row0+s;tris[p++]=row0+sNext;tris[p++]=row1+sNext;
                    }
                }
                mesh.vertices=verts;
                mesh.uv=uvs;
                mesh.triangles=tris;
                mesh.bounds=new Bounds(Vector3.zero,new Vector3(OuterR*2.2f,OuterR*2.2f,1f));

                var mf=go.AddComponent<MeshFilter>();
                mf.sharedMesh=mesh;
                renderer=go.AddComponent<MeshRenderer>();
                if(warpMat!=null)renderer.sharedMaterial=warpMat;
                renderer.sortingOrder=order;
                renderer.enabled=false;
                driver=go.AddComponent<LensDriver>();
                driver.owner=this;
                go.SetActive(false);
            } catch {Release();throw;}
        }

        internal void SetVisible(bool show) {
            if(go==null || warpMat==null)return;
            if(!show) {
                hasLast=false;
                if(go.activeSelf)go.SetActive(false);
                return;
            }
            if(!go.activeSelf) {
                hasLast=false;
                go.SetActive(true);
            }
        }

        internal void UpdateMesh() {
            if(go==null || renderer==null || warpMat==null)return;
            try {
                EnsureCameraState();
                if(renderCam==null || cachedCrt==null || warpMat.mainTexture==null) {
                    hasLast=false;
                    if(renderer.enabled)renderer.enabled=false;
                    return;
                }
                Vector3 worldCenter=go.transform.position;
                Vector3 vp0=renderCam.WorldToViewportPoint(worldCenter);
                Vector3 vpX=renderCam.WorldToViewportPoint(worldCenter+Vector3.right);
                Vector3 vpY=renderCam.WorldToViewportPoint(worldCenter+Vector3.up);
                float duDx=vpX.x-vp0.x,duDy=vpY.x-vp0.x;
                float dvDx=vpX.y-vp0.y,dvDy=vpY.y-vp0.y;
                float marginU=OuterR*(Mathf.Abs(duDx)+Mathf.Abs(duDy))+0.03f;
                float marginV=OuterR*(Mathf.Abs(dvDx)+Mathf.Abs(dvDy))+0.03f;
                if(vp0.z<=0f || vp0.x<-marginU || vp0.x>1f+marginU || vp0.y<-marginV || vp0.y>1f+marginV) {
                    hasLast=false;
                    if(renderer.enabled)renderer.enabled=false;
                    return;
                }
                if(!renderer.enabled) {
                    hasLast=false;
                    renderer.enabled=true;
                }
                if(hasLast && vp0==lastVp0 && vpX==lastVpX && vpY==lastVpY && camFlip==lastFlip)
                    return;
                lastVp0=vp0;lastVpX=vpX;lastVpY=vpY;lastFlip=camFlip;
                hasLast=true;

                float baseU=vp0.x,baseV=vp0.y;
                if(camFlip) {
                    for(int i=0;i<VertCount;i++) {
                        float sx=srcX[i],sy=srcY[i];
                        float u=baseU+duDx*sx+duDy*sy;
                        float v=baseV+dvDx*sx+dvDy*sy;
                        if(u<0.002f)u=0.002f;else if(u>0.998f)u=0.998f;
                        if(v<0.002f)v=0.002f;else if(v>0.998f)v=0.998f;
                        uvs[i]=new Vector2(u,1f-v);
                    }
                } else {
                    for(int i=0;i<VertCount;i++) {
                        float sx=srcX[i],sy=srcY[i];
                        float u=baseU+duDx*sx+duDy*sy;
                        float v=baseV+dvDx*sx+dvDy*sy;
                        if(u<0.002f)u=0.002f;else if(u>0.998f)u=0.998f;
                        if(v<0.002f)v=0.002f;else if(v>0.998f)v=0.998f;
                        uvs[i]=new Vector2(u,v);
                    }
                }
                mesh.uv=uvs;
            } catch {
                hasLast=false;
                if(renderer!=null && renderer.enabled)renderer.enabled=false;
            }
        }

        internal void Release() {
            if(driver!=null)driver.owner=null;
            if(mesh!=null)UnityEngine.Object.Destroy(mesh);
            if(go!=null)UnityEngine.Object.Destroy(go);
            if(--warpUsers<=0) {
                warpUsers=0;
                if(warpMat!=null)UnityEngine.Object.Destroy(warpMat);
                warpMat=null;baseCam=null;renderCam=null;cachedCrt=null;lastCamFrame=-1;
            }
        }
    }
}
