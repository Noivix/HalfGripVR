using System;
using System.Text;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> newGloveModel, pixelGloves; Texture2D gloveCloth;
    ConfigEntry<bool> showHands, leftHanded, showSecondHand, hideMouseHand;
    ConfigEntry<float> handPitch, aimPitch, aimYaw, aimRoll;
    ConfigEntry<bool> useAimDirection;
    readonly float[] aimPoses=new float[10];
    bool aimExportMissing;
    readonly bool[] lastAimValid=new bool[2];
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern int HG_GetAim([Out] float[] data,int count);
    ConfigEntry<float> ActivePitch(){return useAimDirection.Value?aimPitch:handPitch;}
    ConfigEntry<float> ActiveYaw(){return useAimDirection.Value?aimYaw:handYaw;}
    ConfigEntry<float> ActiveRoll(){return useAimDirection.Value?aimRoll:handRoll;}
    bool AimValid(int i){int p=i*5;if(aimPoses[p]<.5f)return false;float norm=0;for(int j=1;j<=4;j++){float v=aimPoses[p+j];if(!Finite(v))return false;norm+=v*v;}return norm>.8f&&norm<1.2f;}
    void DirectionHotkeys(bool ctrl){
        bool h=KeyEdge(0x48),r=KeyEdge(0x52);if(!ctrl||stopRequested)return;
        if(h){StopVehicleGrip("direction mode changed");useAimDirection.Value=!useAimDirection.Value;Logger.LogInfo("VR finger direction mode="+(useAimDirection.Value?"Aim":"Grip legacy"));}
        if(r){StopVehicleGrip("direction reset");if((GetAsyncKeyState(0x10)&0x8000)!=0){useAimDirection.Value=true;aimPitch.Value=10;aimYaw.Value=-5;aimRoll.Value=-85;Logger.LogInfo("VR saved Aim preset restored: 10/-5/-85");}else{ActivePitch().Value=0;ActiveYaw().Value=0;ActiveRoll().Value=0;Logger.LogInfo("VR finger direction active profile reset");}}
        if(h||r)Config.Save();
    }
    readonly float[] handPoses=new float[20];
    readonly VirtualHand[] virtualHands=new VirtualHand[2];
    Mesh handMesh, paddedMesh; Material gloveMaterial, cuffMaterial, seamMaterial;
    bool handFault, handStatusLogged;
    float nextHandLog;
    readonly bool[] lastTracked=new bool[2], lastGrip=new bool[2], lastTrigger=new bool[2];
    readonly int[] trackedSamples=new int[2];
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern int HG_GetHands([Out] float[] data,int count);
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Ansi)] static extern void HG_InputStatus(StringBuilder text,int n,out int samples,out int errors);

    void BindHandConfig(){
        pixelGloves=Config.Bind("Hands","PixelGloveTexture",true,"Point-filtered retro fabric on new gloves, independent of global graphics.");
        newGloveModel=Config.Bind("Hands","NewGloveModel",true,"Improved glove visual only. Legacy geometry available in Comfort.");
        showHands=Config.Bind("Hands","ShowTrackedHands",true,"Ctrl+1: show/hide tracked VR gloves.");
        leftHanded=Config.Bind("Hands","LeftHanded",false,"Ctrl+2: switch dominant hand.");
        showSecondHand=Config.Bind("Hands","ShowSecondaryHand",false,"Ctrl+3: show/hide secondary glove. Both controllers are tracked even if hidden.");
        hideMouseHand=Config.Bind("Hands","HideOriginalHand",true,"Ctrl+4: hide/show original mouse hand only in VR when dominant hand is visible. Mouse input remains original.");
        handPitch=Config.Bind("Hands","GripPitchDegrees",0f,"Legacy grip profile pitch.");
        useAimDirection=Config.Bind("Hands","UseAimDirection",true,"Ctrl+H: finger direction from OpenXR aim pose, or legacy grip pose.");
        aimPitch=Config.Bind("Hands","AimPitchDegrees",10f,"Aim profile pitch, Ctrl+5/6.");
        aimYaw=Config.Bind("Hands","AimYawDegrees",-5f,"Aim profile yaw, Ctrl+7/8.");
        aimRoll=Config.Bind("Hands","AimRollDegrees",-85f,"Aim profile roll, Ctrl+9/0.");
    }
    void HandHotkeys(bool ctrl){
        bool one=KeyEdge(0x31),two=KeyEdge(0x32),three=KeyEdge(0x33),four=KeyEdge(0x34),five=KeyEdge(0x35),six=KeyEdge(0x36);
        if(!ctrl||stopRequested)return;
        if(one){showHands.Value=!showHands.Value;Logger.LogInfo("VR hands visible="+showHands.Value);}
        if(two){ResetPedals();StopVehicleGrip("dominant hand changed");leftHanded.Value=!leftHanded.Value;Logger.LogInfo("VR leading hand="+(leftHanded.Value?"left":"right"));}
        if(three){showSecondHand.Value=!showSecondHand.Value;Logger.LogInfo("VR secondary hand visible="+showSecondHand.Value);}
        if(four){hideMouseHand.Value=!hideMouseHand.Value;Logger.LogInfo("VR original hand hidden when tracked="+hideMouseHand.Value);}
        if(five||six){StopVehicleGrip("wrist pitch changed");ActivePitch().Value=Mathf.Repeat(ActivePitch().Value+(five?-WristStep():WristStep())+180f,360f)-180f;Logger.LogInfo("VR glove pitch="+ActivePitch().Value+" aim="+useAimDirection.Value);}
        if(one||two||three||four||five||six)Config.Save();
    }
    void HideTrackedHands(){StopVehicleGrip("hands hidden / XR inactive");foreach(var h in virtualHands)if(h!=null&&h.root!=null)h.root.SetActive(false);}
    void ResetTrackedHands(){
        HideTrackedHands();for(int i=0;i<2;i++){if(virtualHands[i]!=null&&virtualHands[i].root!=null)Destroy(virtualHands[i].root);virtualHands[i]=null;lastTracked[i]=lastGrip[i]=lastTrigger[i]=false;}
        if(handMesh!=null)Destroy(handMesh);if(paddedMesh!=null)Destroy(paddedMesh);if(gloveMaterial!=null)Destroy(gloveMaterial);if(cuffMaterial!=null)Destroy(cuffMaterial);if(seamMaterial!=null)Destroy(seamMaterial);
        if(gloveCloth!=null)Destroy(gloveCloth);gloveCloth=null;
        handMesh=paddedMesh=null;gloveMaterial=cuffMaterial=seamMaterial=null;nextHandLog=0;
    }
    // Build our own lightweight 3D geometry, with no colliders, physics or imported game assets.
    static Mesh BuildHandMesh(bool padded=false){
        int rings=padded?16:8,sides=padded?24:12;
        var verts=new Vector3[(rings+1)*(sides+1)];var normals=new Vector3[verts.Length];var uv=new Vector2[verts.Length];
        var triangles=new int[rings*sides*6];int t=0;
        for(int r=0;r<=rings;r++)for(int s=0;s<=sides;s++){
            float phi=Mathf.PI*r/rings,theta=2*Mathf.PI*s/sides;
            var v=new Vector3(Mathf.Sin(phi)*Mathf.Cos(theta),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(theta));
            int k=r*(sides+1)+s;uv[k]=new Vector2((float)s/sides,1f-(float)r/rings);normals[k]=v;verts[k]=padded?new Vector3(RoundComponent(v.x),RoundComponent(v.y),RoundComponent(v.z))*.5f:v*.5f;
        }
        for(int r=0;r<rings;r++)for(int s=0;s<sides;s++){
            int a=r*(sides+1)+s,b=a+sides+1;triangles[t++]=a;triangles[t++]=a+1;triangles[t++]=b;triangles[t++]=a+1;triangles[t++]=b+1;triangles[t++]=b;
        }
        var m=new Mesh();m.name="HGVR glove ellipsoid";m.vertices=verts;m.normals=normals;m.uv=uv;m.triangles=triangles;if(padded)m.RecalculateNormals();m.RecalculateBounds();return m;
    }
    static float RoundComponent(float v){return Mathf.Sign(v)*Mathf.Pow(Mathf.Abs(v),.64f);}
    static Material MakeGloveMaterial(Shader shader,Color color){
        var m=new Material(shader);if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",color);if(m.HasProperty("_Color"))m.SetColor("_Color",color);if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.25f);return m;
    }
    void EnsureHandResources(){
        if(handMesh!=null&&gloveMaterial!=null&&cuffMaterial!=null)return;
        var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null||!shader.isSupported)shader=Shader.Find("Universal Render Pipeline/Unlit");
        if(shader==null||!shader.isSupported)shader=Shader.Find("Sprites/Default");
        if(shader==null||!shader.isSupported)throw new Exception("No supported shader for VR glove");
        handMesh=BuildHandMesh();paddedMesh=BuildHandMesh(true);
        gloveMaterial=MakeGloveMaterial(shader,newGloveModel.Value?new Color(.095f,.105f,.115f,1):new Color(.17f,.20f,.23f,1));
        cuffMaterial=MakeGloveMaterial(shader,newGloveModel.Value?new Color(.29f,.30f,.31f,1):new Color(.43f,.27f,.14f,1));
        seamMaterial=MakeGloveMaterial(shader,new Color(.47f,.36f,.20f,1));
        if(newGloveModel.Value&&pixelGloves.Value){
            gloveCloth=new Texture2D(32,32,TextureFormat.RGBA32,false);gloveCloth.name="HGVR pixel fabric";gloveCloth.filterMode=FilterMode.Point;gloveCloth.wrapMode=TextureWrapMode.Repeat;gloveCloth.anisoLevel=0;
            var pixels=new Color32[32*32];var rng=new System.Random(2147);
            for(int y=0;y<32;y++)for(int x=0;x<32;x++){int weave=((x^y)&1)==0?18:-12;int worn=((x/4+y/5)%5==0)?-24:0;byte tone=(byte)Mathf.Clamp(208+weave+worn+rng.Next(-15,16),120,255);pixels[y*32+x]=new Color32(tone,tone,tone,255);}
            gloveCloth.SetPixels32(pixels);gloveCloth.Apply(false,true);
            foreach(var mat in new[]{gloveMaterial,cuffMaterial,seamMaterial}){if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",gloveCloth);if(mat.HasProperty("_MainTex"))mat.SetTexture("_MainTex",gloveCloth);if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",.02f);if(mat.HasProperty("_Metallic"))mat.SetFloat("_Metallic",0f);}
        }
        Logger.LogInfo("VR glove geometry created; shader="+shader.name+" pixel fabric="+pixelGloves.Value);
    }
    Transform Joint(Transform parent,string name,Vector3 position){
        var go=new GameObject(name);go.layer=proxyLayer;go.transform.SetParent(parent,false);go.transform.localPosition=position;return go.transform;
    }
    void Segment(Transform parent,string name,Vector3 pos,Vector3 size,Material mat,bool pad=false){
        var t=Joint(parent,name,pos);t.localScale=size;var filter=t.gameObject.AddComponent<MeshFilter>();filter.sharedMesh=pad&&newGloveModel.Value?paddedMesh:handMesh;
        var renderer=t.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    sealed class VirtualHand {
        public GameObject root;public Transform[,] finger=new Transform[4,3];public Transform[] thumb=new Transform[2];public float side;
        public void Curl(float grip,float trigger){
            for(int f=0;f<4;f++){
                float amount=f==0?Mathf.Max(grip*.7f,trigger):grip;
                finger[f,0].localRotation=Quaternion.Euler(8+amount*68,0,0);
                finger[f,1].localRotation=Quaternion.Euler(10+amount*80,0,0);
                finger[f,2].localRotation=Quaternion.Euler(6+amount*54,0,0);
            }
            thumb[0].localRotation=Quaternion.Euler(10+grip*30,side*(36-grip*24),side*(10+grip*15));thumb[1].localRotation=Quaternion.Euler(12+grip*50,0,0);
        }
    }
    VirtualHand CreateHand(int i){
        EnsureHandResources();var h=new VirtualHand();h.side=i==0?1f:-1f;
        var root=Joint(proxyRoot.transform,i==0?"HGVR_LeftGlove":"HGVR_RightGlove",Vector3.zero);h.root=root.gameObject;h.root.SetActive(false);
        Segment(root,"Palm",new Vector3(0,0,.005f),new Vector3(.083f,.038f,.105f),gloveMaterial,true);
        Segment(root,"Wrist cuff",new Vector3(0,0,-.055f),new Vector3(.070f,.044f,.054f),gloveMaterial,true);
        Segment(root,"Back of glove",new Vector3(0,.014f,.004f),new Vector3(.075f,.017f,.080f),cuffMaterial,true);
        Segment(root,"Wrist strap",new Vector3(0,.010f,-.062f),new Vector3(.072f,.036f,.026f),cuffMaterial,true);
        if(newGloveModel.Value){
            // Knuckle padding, cuff seam and palm reinforcement. No changes to joint positions.
            Segment(root,"Palm reinforcement",new Vector3(0,-.018f,.006f),new Vector3(.066f,.008f,.070f),cuffMaterial,true);
            Segment(root,"Cuff seam",new Vector3(0,.021f,-.062f),new Vector3(.060f,.004f,.005f),seamMaterial,true);
            // Subtle ochre stitched stripes, in the original retro-industrial palette.
            for(int j=0;j<3;j++)Segment(root,"Back stitching",new Vector3(h.side*(-.018f+j*.018f),.023f,-.005f),new Vector3(.003f,.003f,.043f),seamMaterial,true);
            Segment(root,"Cuff fastener",new Vector3(h.side*.019f,.027f,-.062f),new Vector3(.018f,.006f,.014f),seamMaterial,true);
            for(int f=0;f<4;f++)Segment(root,"Knuckle pad",new Vector3(h.side*(.029f-f*.019f),.022f,.036f-(f==3?.009f:0)),new Vector3(.017f,.012f,.026f),cuffMaterial,true);
        }
        float[] lengths={.078f,.087f,.081f,.063f};
        for(int f=0;f<4;f++){
            float x=h.side*(.029f-f*.019f);float width=f==3 ? .015f : .019f;float len=lengths[f];
            Transform prev=root;float last=0;
            for(int j=0;j<3;j++){
                float part=len*(j==0 ? .42f : j==1 ? .33f : .25f);
                var pos=j==0?new Vector3(x,-.004f,.041f-(f==3 ? .009f : 0)):new Vector3(0,0,last);
                var joint=Joint(prev,"Finger"+f+"_"+j,pos);h.finger[f,j]=joint;
                Segment(joint,"Phalanx",new Vector3(0,0,part*.5f),new Vector3(width*(1-j*.1f),width*(1-j*.13f),part*(newGloveModel.Value?1.52f:1.38f)),gloveMaterial,true);if(newGloveModel.Value&&j==0)Segment(joint,"Finger reinforcement",new Vector3(0,.008f,part*.5f),new Vector3(width*.78f,.006f,part*.72f),cuffMaterial,true);prev=joint;last=part;
            }
        }
        h.thumb[0]=Joint(root,"ThumbBase",new Vector3(h.side*.035f,-.004f,-.011f));
        Segment(h.thumb[0],"Thumb proximal",new Vector3(0,0,.019f),new Vector3(.025f,.022f,.049f),gloveMaterial);
        h.thumb[1]=Joint(h.thumb[0],"Thumb tip joint",new Vector3(0,0,.038f));
        Segment(h.thumb[1],"Thumb distal",new Vector3(0,0,.012f),new Vector3(.020f,.019f,.031f),gloveMaterial);
        h.Curl(0,0);return h;
    }
    static bool Finite(float value){return !float.IsNaN(value)&&!float.IsInfinity(value);}
    bool HandValid(int p){
        if(handPoses[p]<.5f)return false;for(int j=1;j<10;j++)if(!Finite(handPoses[p+j]))return false;
        float norm=0;for(int j=4;j<=7;j++)norm+=handPoses[p+j]*handPoses[p+j];return norm>.8f&&norm<1.2f;
    }
    void UpdateTrackedHands(Quaternion inv,Vector3 anchorPos,Quaternion anchorRot){
        if(handFault){StopVehicleGrip("hand fault");return;}
        try{
            int available=HG_GetHands(handPoses,handPoses.Length);
            int aimAvailable=0;
            if(!aimExportMissing)try{aimAvailable=HG_GetAim(aimPoses,aimPoses.Length);}catch(EntryPointNotFoundException){aimExportMissing=true;Logger.LogWarning("VR aim export unavailable; legacy grip direction retained");}
            int dominant=leftHanded.Value?0:1;float scale=Mathf.Clamp(worldScale.Value,.05f,30f);
            var seat=new Vector3(Mathf.Clamp(seatX.Value,-.5f,.5f),Mathf.Clamp(seatY.Value,-.5f,.5f),Mathf.Clamp(seatZ.Value,-.5f,.5f));
            bool dominantVisible=false;
            for(int i=0;i<2;i++){
                int p=i*10;bool tracked=available==1&&HandValid(p);float grip=tracked?Mathf.Clamp01(handPoses[p+8]):0,trigger=tracked?Mathf.Clamp01(handPoses[p+9]):0;
                if(tracked)trackedSamples[i]++;
                bool aimValid=tracked&&aimAvailable==1&&AimValid(i);
                if(aimValid!=lastAimValid[i]){lastAimValid[i]=aimValid;Logger.LogInfo("VR aim hand "+i+" valid="+aimValid);}
                if(tracked!=lastTracked[i]){Logger.LogInfo("VR hand "+i+" tracked="+tracked);lastTracked[i]=tracked;}
                bool previousGrip=lastGrip[i];
                bool gripping=tracked&&grip>(lastGrip[i] ? .4f : .6f),firing=tracked&&trigger>(lastTrigger[i] ? .4f : .6f);
                if(gripping!=lastGrip[i]||firing!=lastTrigger[i])Logger.LogInfo("VR hand "+i+" grip="+gripping+" trigger="+firing+" analog="+grip.ToString("F2")+"/"+trigger.ToString("F2"));lastGrip[i]=gripping;lastTrigger[i]=firing;
                if(i==dominant&&!tracked)StopVehicleGrip("dominant tracking lost");
                bool visible=tracked&&showHands.Value&&(i==dominant||showSecondHand.Value);
                if(visible){
                    if(virtualHands[i]==null||virtualHands[i].root==null)virtualHands[i]=CreateHand(i);
                    var h=virtualHands[i];var pos=new Vector3(handPoses[p+1],handPoses[p+2],-handPoses[p+3]);
                    var rot=new Quaternion(-handPoses[p+4],-handPoses[p+5],handPoses[p+6],handPoses[p+7]);
                    var worldPos=anchorPos+anchorRot*(inv*(pos-center)+seat)*scale;
                    var legacyRot=anchorRot*inv*rot*Quaternion.Euler(handPitch.Value,handYaw.Value,handRoll.Value);
                    // Preserve the proven grip-pose palm anchor; aim changes visual direction only.
                    var palmLocal=new Vector3(0,-.015f,.025f)*scale;
                    var palm=worldPos+legacyRot*palmLocal;
                    var worldRot=legacyRot;
                    if(useAimDirection.Value&&aimValid){
                        int a=i*5;
                        var aim=new Quaternion(-aimPoses[a+1],-aimPoses[a+2],aimPoses[a+3],aimPoses[a+4]);
                        worldRot=anchorRot*inv*aim*Quaternion.Euler(aimPitch.Value,aimYaw.Value,aimRoll.Value);
                    }
                    if(i==dominant){palm=VehicleGripTick(i,tracked,gripping,gripping&&!previousGrip,palm,anchorRot,scale,worldRot,firing);SampleWeapon(tracked,gripping,firing,worldRot*Vector3.forward);}
                    worldPos=palm-worldRot*palmLocal;
                    h.root.transform.SetPositionAndRotation(worldPos,worldRot);h.root.transform.localScale=Vector3.one*scale;h.Curl(grip,trigger);h.root.SetActive(true);if(i==dominant)dominantVisible=true;
                }else if(virtualHands[i]!=null&&virtualHands[i].root!=null)virtualHands[i].root.SetActive(false);
            }
            if(!dominantVisible)StopVehicleGrip("dominant hand hidden");
            if(dominantVisible&&hideMouseHand.Value){
                // Disable only copies of the original MouseGrabber visuals, never the game objects or input logic.
                foreach(var q in proxies.Values){if(q.original!=null&&q.copy!=null&&q.mouseVisual)q.copy.enabled=false;}
            }
            if(!handStatusLogged||Time.unscaledTime>=nextHandLog){
                var status=new StringBuilder(256);int samples,errors;HG_InputStatus(status,status.Capacity,out samples,out errors);handStatusLogged=true;nextHandLog=Time.unscaledTime+3;
                Logger.LogInfo("XR hands: "+status+" sync="+samples+" errors="+errors+" trackedSamples L/R="+trackedSamples[0]+"/"+trackedSamples[1]+" active L/R="+lastTracked[0]+"/"+lastTracked[1]+" L grip/trigger="+handPoses[8].ToString("F2")+"/"+handPoses[9].ToString("F2")+" R grip/trigger="+handPoses[18].ToString("F2")+"/"+handPoses[19].ToString("F2")+" L local="+new Vector3(handPoses[1],handPoses[2],-handPoses[3])+" R local="+new Vector3(handPoses[11],handPoses[12],-handPoses[13])+" aimMode="+useAimDirection.Value+" aimValid L/R="+lastAimValid[0]+"/"+lastAimValid[1]);
            }
        }catch(Exception e){handFault=true;HideTrackedHands();Logger.LogWarning("VR hands disabled; stereo stays active: "+e);}
    }
}}
