using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> volumetricCabin, shifterRod, texturedGearKnob;
    Material cabinRubber, cabinMetal, cabinRodMaterial, cabinGearMaterial;
    Texture2D cabinRodTexture, cabinGearTexture;
    Mesh cabinRing, cabinKnob, cabinBox, cabinRodMesh, cabinGearMesh;
    bool cabinVolumeFault;
    sealed class CabinVolume { public GameObject root, rod; public Transform pivot; public bool wheel; }
    readonly Dictionary<CabinProxy,CabinVolume> cabinVolumes=new Dictionary<CabinProxy,CabinVolume>();
    readonly List<CabinProxy> staleCabinVolumes=new List<CabinProxy>();
    void BindCabinVolumeConfig(){
        volumetricCabin=Config.Bind("Comfort","VolumetricCabin",false,"Optional 3D wheel and textured gear knob backing; original interactions preserved.");
        shifterRod=Config.Bind("Comfort","ShowShifterRod",true,"Show a physical shifter shaft from the original pivot to the moving knob; independent of 3D cabin parts.");
        texturedGearKnob=Config.Bind("Comfort","TexturedGearKnob",true,"Add a matte faceted gear knob backing while keeping the original sprite face. Requires 3D cabin parts.");
    }
    void DestroyCabinVolume(CabinProxy q,CabinVolume v){
        if(q.copy!=null)q.copy.forceRenderingOff=false;
        if(v.root!=null){v.root.SetActive(false);Destroy(v.root);}
        if(v.rod!=null){v.rod.SetActive(false);Destroy(v.rod);}
    }
    void ClearCabinVolumes(){
        foreach(var kv in cabinVolumes)DestroyCabinVolume(kv.Key,kv.Value);
        cabinVolumes.Clear();
    }
    void ReleaseCabinVolumeResources(){ClearCabinVolumes();foreach(var m in new[]{cabinRing,cabinKnob,cabinBox,cabinRodMesh,cabinGearMesh})if(m!=null)Destroy(m);foreach(var m in new[]{cabinRubber,cabinMetal,cabinRodMaterial,cabinGearMaterial})if(m!=null)Destroy(m);foreach(var t in new[]{cabinRodTexture,cabinGearTexture})if(t!=null)Destroy(t);cabinRing=cabinKnob=cabinBox=cabinRodMesh=cabinGearMesh=null;cabinRubber=cabinMetal=cabinRodMaterial=cabinGearMaterial=null;cabinRodTexture=cabinGearTexture=null;}
    static Mesh MakeCabinRing(){
        const int n=48,k=10;var verts=new Vector3[(n+1)*(k+1)];var normals=new Vector3[verts.Length];var uv=new Vector2[verts.Length];var tris=new int[n*k*6];int index=0;
        for(int i=0;i<=n;i++)for(int j=0;j<=k;j++){
            float a=2*Mathf.PI*i/n,b=2*Mathf.PI*j/k;float ca=Mathf.Cos(a),sa=Mathf.Sin(a),cb=Mathf.Cos(b),sb=Mathf.Sin(b);int t=i*(k+1)+j;
            verts[t]=new Vector3(ca*(.425f+.075f*cb),sa*(.425f+.075f*cb),.5f*sb);normals[t]=new Vector3(ca*cb,sa*cb,.15f*sb).normalized;uv[t]=new Vector2((float)i/n,(float)j/k);
        }
        for(int i=0;i<n;i++)for(int j=0;j<k;j++){int a=i*(k+1)+j,b=a+k+1;tris[index++]=a;tris[index++]=b;tris[index++]=a+1;tris[index++]=a+1;tris[index++]=b;tris[index++]=b+1;}
        var mesh=new Mesh();mesh.name="HGVR wheel rubber ring";mesh.vertices=verts;mesh.triangles=tris;mesh.uv=uv;mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
    }
    static Mesh MakeCabinBox(){
        var m=new Mesh();m.name="HGVR cabin block";m.vertices=new[]{new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),new Vector3(.5f,.5f,-.5f),new Vector3(-.5f,.5f,-.5f),new Vector3(-.5f,-.5f,.5f),new Vector3(.5f,-.5f,.5f),new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f)};
        m.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,3,7,6,3,6,2,0,4,7,0,7,3,1,2,6,1,6,5};m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    // Low-poly shaft with independent faces for flat normals, and UVs for point-filtered wear.
    static Mesh MakeCabinRod(){
        const int n=8;var verts=new List<Vector3>();var tris=new List<int>();var uv=new List<Vector2>();
        for(int i=0;i<n;i++){
            float a=2*Mathf.PI*i/n,b=2*Mathf.PI*(i+1)/n;
            float x=.5f*Mathf.Cos(a),z=.5f*Mathf.Sin(a),xx=.5f*Mathf.Cos(b),zz=.5f*Mathf.Sin(b);int k=verts.Count;
            verts.Add(new Vector3(x,-.5f,z));verts.Add(new Vector3(x,.5f,z));verts.Add(new Vector3(xx,-.5f,zz));verts.Add(new Vector3(xx,.5f,zz));
            uv.Add(new Vector2((float)i/n,0));uv.Add(new Vector2((float)i/n,1));uv.Add(new Vector2((float)(i+1)/n,0));uv.Add(new Vector2((float)(i+1)/n,1));
            tris.AddRange(new[]{k,k+1,k+2,k+2,k+1,k+3});
        }
        for(int cap=0;cap<2;cap++){
            float y=cap==0?-.5f:.5f;int center=verts.Count;verts.Add(new Vector3(0,y,0));uv.Add(new Vector2(.5f,.5f));
            for(int i=0;i<=n;i++){float a=2*Mathf.PI*i/n,x=.5f*Mathf.Cos(a),z=.5f*Mathf.Sin(a);verts.Add(new Vector3(x,y,z));uv.Add(new Vector2(x+.5f,z+.5f));if(i<n){int k=center+1+i;if(cap==0)tris.AddRange(new[]{center,k,k+1});else tris.AddRange(new[]{center,k+1,k});}}
        }
        var m=new Mesh();m.name="HGVR faceted shifter shaft";m.SetVertices(verts);m.SetUVs(0,uv);m.SetTriangles(tris,0);m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    // Chamfered octagonal backing, not a sphere. The original sprite remains the only decorated face.
    static Mesh MakeGearBacking(){
        const int n=8;float[] z={-.5f,-.28f,.28f,.5f};float[] radius={.34f,.5f,.5f,.34f};
        var verts=new List<Vector3>();var tris=new List<int>();var uv=new List<Vector2>();
        for(int j=0;j<z.Length-1;j++)for(int i=0;i<n;i++){
            float a=(i+.5f)*2*Mathf.PI/n,b=(i+1.5f)*2*Mathf.PI/n;int k=verts.Count;
            verts.Add(new Vector3(radius[j]*Mathf.Cos(a),radius[j]*Mathf.Sin(a),z[j]));
            verts.Add(new Vector3(radius[j]*Mathf.Cos(b),radius[j]*Mathf.Sin(b),z[j]));
            verts.Add(new Vector3(radius[j+1]*Mathf.Cos(a),radius[j+1]*Mathf.Sin(a),z[j+1]));
            verts.Add(new Vector3(radius[j+1]*Mathf.Cos(b),radius[j+1]*Mathf.Sin(b),z[j+1]));
            uv.Add(new Vector2((float)i/n,z[j]+.5f));uv.Add(new Vector2((float)(i+1)/n,z[j]+.5f));uv.Add(new Vector2((float)i/n,z[j+1]+.5f));uv.Add(new Vector2((float)(i+1)/n,z[j+1]+.5f));
            tris.AddRange(new[]{k,k+1,k+2,k+2,k+1,k+3});
        }
        for(int cap=0;cap<2;cap++){
            int j=cap==0?0:z.Length-1,center=verts.Count;verts.Add(new Vector3(0,0,z[j]));uv.Add(new Vector2(.5f,.5f));
            for(int i=0;i<=n;i++){float a=(i+.5f)*2*Mathf.PI/n,x=radius[j]*Mathf.Cos(a),y=radius[j]*Mathf.Sin(a);verts.Add(new Vector3(x,y,z[j]));uv.Add(new Vector2(x+.5f,y+.5f));if(i<n){int k=center+1+i;if(cap==0)tris.AddRange(new[]{center,k+1,k});else tris.AddRange(new[]{center,k,k+1});}}
        }
        var m=new Mesh();m.name="HGVR chamfered gear backing";m.SetVertices(verts);m.SetUVs(0,uv);m.SetTriangles(tris,0);m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    static Texture2D MakeCabinWear(bool shaft){
        int w=shaft?16:32,h=32;var t=new Texture2D(w,h,TextureFormat.RGBA32,false);t.name=shaft?"HGVR pixel worn steel":"HGVR pixel gear grip";t.filterMode=FilterMode.Point;t.wrapMode=TextureWrapMode.Repeat;t.anisoLevel=0;
        var pixels=new Color32[w*h];var rng=new System.Random(shaft?913:917);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int block=((x/3+y/4)%3)*15;int wear=shaft?((x%5==0)?22:-8):(((x^y)&1)==0?12:-10);
            int tone=Mathf.Clamp((shaft?170:146)+block+wear+rng.Next(-20,21),85,240);
            pixels[y*w+x]=new Color32((byte)tone,(byte)Mathf.Max(0,tone-5),(byte)Mathf.Max(0,tone-(shaft?12:9)),255);
        }
        t.SetPixels32(pixels);t.Apply(false,true);return t;
    }
    static void SetCabinWear(Material m,Texture2D t){
        if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",t);if(m.HasProperty("_MainTex"))m.SetTexture("_MainTex",t);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.02f);if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0f);
    }
    Transform FindShifterPivot(Transform knob){
        // Verified in the 0.24 race log: NShifter.stickDefaultPosition -> manetaOrigin.
        // Other known shifter assemblies are allowed only when the same real reference exists.
        for(var t=knob;t!=null&&t!=interiorRoot;t=t.parent){
            foreach(var b in t.GetComponents<Behaviour>()){
                if(b==null)continue;string n=b.GetType().Name;
                if(n!="NShifter"&&n!="NAutomaticShifter"&&n!="NSequentialShifter")continue;
                var pivot=ReadMember(b,"stickDefaultPosition") as Transform;
                if(pivot!=null&&pivot!=knob&&pivot.IsChildOf(interiorRoot))return pivot;
            }
        }
        return null;
    }
    GameObject MakeShifterRod(){
        var go=new GameObject("HGVR_GearShaft");go.layer=proxyLayer;go.SetActive(false);go.transform.SetParent(proxyRoot.transform,false);
        go.AddComponent<MeshFilter>().sharedMesh=cabinRodMesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=cabinRodMaterial;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;return go;
    }
    void SyncShifterRod(CabinProxy q,CabinVolume v,Vector3 knob){
        if(v.rod==null)return;
        if(!shifterRod.Value||v.pivot==null||!v.pivot.gameObject.activeInHierarchy){v.rod.SetActive(false);return;}
        var map=exteriorRef.localToWorldMatrix*interiorRef.worldToLocalMatrix;
        Vector3 basePoint=map.MultiplyPoint3x4(v.pivot.position)+InteractionLayoutOffset(v.pivot);
        Vector3 delta=knob-basePoint;float len=delta.magnitude;float scale=Mathf.Clamp(worldScale.Value,.75f,6f);
        if(float.IsNaN(len)||float.IsInfinity(len)||len<.005f*scale||len>.65f*scale){v.rod.SetActive(false);return;}
        // Leave the base fixed; shorten only the end facing the knob.
        Vector3 direction=delta/len;
        float trim=Mathf.Min(.025f*scale,len*.25f);
        float visibleLength=len-trim;
        v.rod.transform.SetPositionAndRotation(basePoint+direction*(visibleLength*.5f),Quaternion.FromToRotation(Vector3.up,direction));
        v.rod.transform.localScale=new Vector3(.012f*scale,visibleLength,.012f*scale);v.rod.SetActive(true);
    }
    void EnsureCabinVolumeResources(){
        if(cabinRing!=null&&cabinGearMesh!=null)return;
        var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null||!shader.isSupported)shader=Shader.Find("Universal Render Pipeline/Unlit");if(shader==null||!shader.isSupported)shader=Shader.Find("Sprites/Default");if(shader==null||!shader.isSupported)throw new Exception("No cabin volume shader");
        cabinRubber=MakeGloveMaterial(shader,new Color(.105f,.095f,.085f,1));cabinMetal=MakeGloveMaterial(shader,new Color(.23f,.20f,.16f,1));cabinRodMaterial=MakeGloveMaterial(shader,new Color(.46f,.42f,.35f,1));
        foreach(var m in new[]{cabinRubber,cabinMetal,cabinRodMaterial})if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.08f);
        cabinGearMaterial=MakeGloveMaterial(shader,new Color(.51f,.46f,.38f,1));
        cabinRodTexture=MakeCabinWear(true);cabinGearTexture=MakeCabinWear(false);SetCabinWear(cabinRodMaterial,cabinRodTexture);SetCabinWear(cabinGearMaterial,cabinGearTexture);
        cabinRing=MakeCabinRing();cabinKnob=BuildHandMesh(true);cabinBox=MakeCabinBox();cabinRodMesh=MakeCabinRod();cabinGearMesh=MakeGearBacking();
    }
    void CabinPart(Transform parent,string name,Mesh mesh,Material material,Vector3 pos,Vector3 size,float angle=0){
        var go=new GameObject(name);go.layer=proxyLayer;go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=size;go.transform.localRotation=Quaternion.Euler(0,0,angle);go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
    }
    bool CabinVolumeKind(SpriteRenderer original,out bool wheel){
        wheel=false;if(original==null||original.sprite==null||original.transform.parent==null)return false;
        string name=original.name;wheel=name.StartsWith("SteeringWheel_0",StringComparison.Ordinal)&&original.transform.parent.name=="Steering";
        // Only known base wheel sprites and gear knob sprites. Never replace buttons, labels or other equipment.
        return wheel||(name=="bilasch_0"&&PathOf(original.transform).Contains("/CarInterior/Shifters/"));
    }
    CabinVolume MakeCabinVolume(CabinProxy q,bool wheel){
        EnsureCabinVolumeResources();var go=new GameObject(wheel?"HGVR_3D_Wheel":"HGVR_3D_GearKnob");go.layer=proxyLayer;go.transform.SetParent(q.copy.transform,false);go.SetActive(false);
        var v=new CabinVolume{root=go,wheel=wheel};cabinVolumes.Add(q,v);
        if(wheel){
            CabinPart(go.transform,"Rubber rim",cabinRing,cabinRubber,Vector3.zero,Vector3.one);
            CabinPart(go.transform,"Hub",cabinKnob,cabinMetal,Vector3.zero,new Vector3(.27f,.27f,.90f));
            for(int i=0;i<3;i++){float angle=90+i*120;float a=angle*Mathf.Deg2Rad;CabinPart(go.transform,"Spoke",cabinBox,cabinMetal,new Vector3(.245f*Mathf.Cos(a),.245f*Mathf.Sin(a),0),new Vector3(.40f,.045f,.50f),angle);}
        }else {
            CabinPart(go.transform,"Textured gear backing",cabinGearMesh,cabinGearMaterial,Vector3.zero,new Vector3(.84f,.84f,1f));
            v.pivot=FindShifterPivot(q.original.transform);
            if(v.pivot!=null){v.rod=MakeShifterRod();Logger.LogInfo("VR shifter shaft pivot="+PathOf(v.pivot)+" knob="+PathOf(q.original.transform));}
            else Logger.LogInfo("VR shifter shaft unavailable: no verified pivot for "+PathOf(q.original.transform));
        }
        Logger.LogInfo("VR cabin volume created: "+PathOf(q.original.transform));return v;
    }
    void SyncCabinVolumes(){
        if(cabinVolumeFault||volumetricCabin==null||(!volumetricCabin.Value&&!shifterRod.Value)){if(cabinVolumes.Count>0)ClearCabinVolumes();return;}
        try{
            staleCabinVolumes.Clear();foreach(var kv in cabinVolumes)if(kv.Key.copy==null||kv.Key.original==null||kv.Value.root==null)staleCabinVolumes.Add(kv.Key);
            foreach(var q in staleCabinVolumes){var v=cabinVolumes[q];DestroyCabinVolume(q,v);cabinVolumes.Remove(q);}
            foreach(var q in proxies.Values){
                CabinVolume v;bool wheel;var sr=q.original as SpriteRenderer;var copy=q.copy as SpriteRenderer;
                if(!CabinVolumeKind(sr,out wheel)||copy==null||!copy.enabled||copy.sprite==null||(wheel&&!volumetricCabin.Value)){
                    if(cabinVolumes.TryGetValue(q,out v)){if(v.root!=null)v.root.SetActive(false);if(v.rod!=null)v.rod.SetActive(false);if(copy!=null)copy.forceRenderingOff=false;}continue;
                }
                if(!cabinVolumes.TryGetValue(q,out v))v=MakeCabinVolume(q,wheel);
                var t=copy.transform;var b=copy.sprite.bounds;var scale=t.lossyScale;float sx=Mathf.Abs(scale.x),sy=Mathf.Abs(scale.y),sz=Mathf.Abs(scale.z);
                if(sx<.0001f||sy<.0001f||sz<.0001f||b.size.x<.0001f||b.size.y<.0001f){v.root.SetActive(false);if(v.rod!=null)v.rod.SetActive(false);copy.forceRenderingOff=false;continue;}
                float diameter=Mathf.Min(b.size.x*sx,b.size.y*sy);float depth=diameter*(wheel ? .115f : .40f)/sz;
                // Keep the original textured face in front, add thickness away from the driver.
                Vector3 driver=carPivot.TransformPoint(anchorLocal);Vector3 face=t.TransformPoint(b.center);float away=Vector3.Dot(t.forward,driver-face)>0?-1f:1f;
                // Both retain the original face; the smaller backing ends behind that plane, never overlaps it.
                v.root.transform.localPosition=b.center+new Vector3(0,0,away*(depth*.54f));
                v.root.transform.localScale=new Vector3(b.size.x,b.size.y,depth);
                v.root.SetActive(volumetricCabin.Value&&(wheel||texturedGearKnob.Value));copy.forceRenderingOff=false;
                if(!wheel)SyncShifterRod(q,v,face);
            }
        }catch(Exception e){cabinVolumeFault=true;ClearCabinVolumes();Logger.LogWarning("VR cabin volume disabled; original sprites preserved: "+e.Message);}
    }
}}
