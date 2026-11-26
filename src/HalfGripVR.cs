using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace HalfGripVR {
[DefaultExecutionOrder(10000)]
[BepInPlugin("noivi.halfgripvr", "Half Grip VR", "1.0.0")]
public sealed partial class Plugin : BaseUnityPlugin {
    const string ExpectedHash="09fa41dc14e93ee76374070c3a4b9b836f193f8aac59c72be413794b696f89a9";
    ConfigEntry<bool> stereo, flipY, sharpVR, fullCenter, proxyOverlay, clearVR; ConfigEntry<float> worldScale, cabinScale, seatX, seatY, seatZ;
    RenderTexture[] submitTargets=new RenderTexture[2];
    readonly Dictionary<object,bool> pixelFeatures=new Dictionary<object,bool>();
    readonly Dictionary<object,float> pipelineScales=new Dictionary<object,float>();
    float nextQualityCheck; bool qualityLogged;
    int shaderScope; bool shaderProbeLogged, wheelProbeLogged, captureEye; Vector4 oldPixelResolution, oldGridCells, oldGridOffset; float oldEdge, oldDither, oldSplit, oldRing, oldBlend, oldRoll;
    AnisotropicFiltering originalAniso; bool anisoSaved;
    int pixelId, edgeId, ditherId, splitId, ringId, blendId, rollId, cellsId, offsetId;
    readonly HashSet<int> heldKeys=new HashSet<int>();
    Camera cabin; Camera[] overlays=new Camera[2]; int renderedMask; bool loggedSources; float nextStats; int queuedFrames; int missingRenderFrames; string lastGate="";
    Camera source; Camera[] eyes=new Camera[2]; RenderTexture[] targets=new RenderTexture[2];
    GameObject rig; bool active, pending, submit, failed, nativeTouched, shuttingDown, wasCentered;
    float[] poses=new float[22]; Vector3 center; Quaternion centerYaw=Quaternion.identity;
    IntPtr eventPtr; int width,height; float nextScan; string nativeDir;
    static class XR {
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode)] internal static extern int HG_Probe(string loader,out int w,out int h);
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern int HG_Init(IntPtr left,IntPtr right);
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern int HG_Begin([Out] float[] pose);
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr HG_RenderEvent();
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern void HG_Shutdown();
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern int HG_RequestStop();
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] internal static extern void HG_Stats(out int sent,out int empty,out int errors,out int state);
        [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Ansi)] internal static extern void HG_Status(StringBuilder text,int n);
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
    uint processId;
    bool stopRequested, stopComplete; int centerSamples; Vector3 centerMean; Quaternion centerMeanRot; bool manualCenter; bool xrKeyboardFocused; ConfigEntry<bool> xrHotkeys, verboseDiagnostics; float nextProxyScan, nextProxyLog, nextPoseLog;
    Transform interiorRoot, interiorRef, exteriorRef, carPivot;
    Vector3 anchorLocal; Quaternion anchorLocalRot;
    int lastEyeRendererIndex=int.MinValue;
    GameObject proxyRoot; readonly IList[] cameraStacks=new IList[2]; int proxyLayer=-1; bool proxyReady; bool frameUsesOverlay;
    sealed class CabinProxy {
        public Renderer original, copy; public bool mouseVisual; public MeshFilter sourceMesh, targetMesh; public MaterialPropertyBlock block=new MaterialPropertyBlock();
    }
    readonly Dictionary<Renderer,CabinProxy> proxies=new Dictionary<Renderer,CabinProxy>();
    readonly List<Renderer> removedProxies=new List<Renderer>();
    void Awake(){
        pixelId=Shader.PropertyToID("_PixelResolution"); edgeId=Shader.PropertyToID("_EdgeStrength"); ditherId=Shader.PropertyToID("_DitherStrength"); splitId=Shader.PropertyToID("_PixelGridSplit"); ringId=Shader.PropertyToID("_PixelGridRing"); blendId=Shader.PropertyToID("_PixelGridBlend"); rollId=Shader.PropertyToID("_PixelGridRoll"); cellsId=Shader.PropertyToID("_PixelGridCells"); offsetId=Shader.PropertyToID("_PixelGridOffset");
        stereo=Config.Bind("Experimental","EnableStereo",false,"EXPERIMENTAL: world-space cockpit, race scenes only, tracked hands and experimental vehicle grip. Offline test only. Requires D3D11 and native bridge.");
        worldScale=Config.Bind("Experimental","WorldUnitsPerMeter",3f,"World units per real meter. Ctrl + Plus/Minus adjust; larger value makes world appear smaller. Experimental.");
        cabinScale=Config.Bind("Experimental","CabinRelativeScale",4.76f,"Legacy unused setting; v0.5 maps via CameraAligner references.");
        flipY=Config.Bind("Experimental","FlipOutputY",true,"Vertical texture correction. F7 toggles and saves while game window is focused.");
        sharpVR=Config.Bind("Experimental","DisableScreenPixelation",true,"Disable SmoothPixelationFeature and set URP render scale to 1 for this process. Restart restores original settings.");
        clearVR=Config.Bind("Experimental","ClearVRRendering",true,"F11 toggles clarity mode: additional screen effects, per-eye shader grid and anisotropic filtering.");
        proxyOverlay=Config.Bind("Experimental","ProxyDepthOverlay",false,"F10 toggles depth-independent proxy drawing. Both modes use world-space cabin proxies.");
        fullCenter=Config.Bind("Experimental","CenterPitchAndRoll",true,"If enabled F8 also treats current pitch and roll as neutral. Normally keep false.");
        seatX=Config.Bind("Seat","RightMeters",-.075f,"Positive right; Ctrl+Left/Right changes position in the active game.");
        seatY=Config.Bind("Seat","UpMeters",.10f,"Positive up; Ctrl+PageUp/PageDown.");
        seatZ=Config.Bind("Seat","ForwardMeters",.25f,"Positive toward dashboard; Ctrl+Up/Down.");
        Config.Bind("Seat","SeatHeightMigration015",true,"Installer marker; prevents applying the one-time 10 cm height lift again.");
        xrHotkeys=Config.Bind("Controls","AllowHotkeysWhileXRFocused",true,"Allow VR settings keys while the XR session has focus, even if the desktop game window does not. F9 only when game is foreground.");
        BindHandConfig(); BindInteractionConfig(); BindDeviceConfig(); BindPedalConfig(); BindWeaponConfig(); BindMenuConfig(); BindHapticConfig(); BindCabinVolumeConfig(); BindColorConfig();
        using(var proc=System.Diagnostics.Process.GetCurrentProcess())processId=(uint)proc.Id;
        nativeDir=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        Logger.LogInfo("HGVR 1.0 RC2 Color: startup; Unity="+Application.unityVersion+" game="+Application.version+" API="+SystemInfo.graphicsDeviceType+" GPU="+SystemInfo.graphicsDeviceName);
        var dll=Path.Combine(Application.dataPath,"Managed/Assembly-CSharp.dll");
        string hash; using(var sha=SHA256.Create()) using(var fs=File.OpenRead(dll)) hash=BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","").ToLowerInvariant();
        Logger.LogInfo("Assembly-CSharp SHA256="+hash); if(hash!=ExpectedHash){Logger.LogWarning("Unsupported game build; diagnostics only.");failed=true;}
        verboseDiagnostics=Config.Bind("Diagnostics","VerboseSceneDiagnostics",false,"Enable expensive scene/object reflection dumps and frequent pose logs for troubleshooting.");
        if(verboseDiagnostics.Value)LogTypes(); LogUnityXR(); LogRuntimeRegistry();
        SceneManager.sceneLoaded+=OnScene; RenderPipelineManager.beginCameraRendering+=OnCameraBeginning; RenderPipelineManager.endCameraRendering+=OnCameraRendered; StartCoroutine(EndFrames());
        Logger.LogInfo("XR config EnableStereo="+stereo.Value+"; offline race and spatial menu test");
        if(!stereo.Value) Logger.LogInfo("Diagnostics-only mode. No game methods patched.");
    }
    void LogTypes(){
        var asm=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="Assembly-CSharp");
        if(asm==null){Logger.LogWarning("Assembly-CSharp not loaded");return;}
        foreach(string name in new[]{"CameraSwitch","CameraAligner","CarControllerNew","Grabber","Grabbable","InteriorCollider","NSteeringWheel","NShifter","NAutomaticShifter","NSequentialShifter","NLencoShifter","DoubleLinearObject","Gun","NSlowMoLever","NInverter","TimeRewinder"}){
            var t=asm.GetType(name); if(t==null){Logger.LogWarning("Missing "+name);continue;}
            var flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            Logger.LogInfo("TYPE "+name+" : "+t.BaseType+" methods="+string.Join("; ",t.GetMethods(flags).Select(m=>m.ToString()).ToArray()));
            Logger.LogInfo("FIELDS "+name+" "+string.Join("; ",t.GetFields(flags).Select(f=>f.FieldType.Name+" "+f.Name).ToArray()));
        }
    }
    void LogUnityXR(){try{var displays=new System.Collections.Generic.List<XRDisplaySubsystem>();SubsystemManager.GetSubsystems(displays);Logger.LogInfo("Unity XR displays: "+displays.Count);foreach(var d in displays)Logger.LogInfo("XR display running="+d.running);}catch(Exception e){Logger.LogWarning("Unity XR query: "+e.Message);}}
    void LogRuntimeRegistry(){try{using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Khronos\OpenXR\1")){Logger.LogInfo("OpenXR ActiveRuntime="+(key==null?"not found":Convert.ToString(key.GetValue("ActiveRuntime"))));}}catch(Exception e){Logger.LogWarning("OpenXR registry: "+e.Message);}}
    void OnScene(Scene s,LoadSceneMode mode){lastEyeRendererIndex=int.MinValue;ResetMenuScene();ResetPedals();ResetDroneView();RestoreEyeShader();shaderProbeLogged=false;wheelProbeLogged=false;Logger.LogInfo("SCENE "+s.name+" mode="+mode); nextScan=0; wasCentered=false; manualCenter=false; centerSamples=0; source=null; cabin=null; loggedSources=false; lastGate=""; submit=false; DisableEyes(); ClearProxies(); qualityLogged=false;}
    void LogCameras(){foreach(var c in Camera.allCameras)if(c!=null && !eyes.Contains(c)){Logger.LogInfo("CAMERA "+PathOf(c.transform)+" active="+c.isActiveAndEnabled+" depth="+c.depth+" mask=0x"+c.cullingMask.ToString("X8")+" pos="+c.transform.position+" ortho="+c.orthographic+" target="+(c.targetTexture==null?"screen":c.targetTexture.name));} foreach(var r in Resources.FindObjectsOfTypeAll<SpriteRenderer>().Where(x=>x!=null&&x.gameObject.scene.IsValid()&&x.gameObject.activeInHierarchy).Take(25))Logger.LogInfo("SPRITE "+PathOf(r.transform));}
    void LogGameComponents(){
        var asm=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="Assembly-CSharp");if(asm==null)return;
        foreach(var name in new[]{"Grabber","CameraSwitch","CameraAligner","CarControllerNew","NSteeringWheel","NShifter"}){
            var t=asm.GetType(name);if(t==null||!typeof(Component).IsAssignableFrom(t))continue;
            foreach(var obj in Resources.FindObjectsOfTypeAll(t).OfType<Component>().Where(c=>c!=null&&c.gameObject.scene.IsValid()&&c.gameObject.activeInHierarchy).Take(8)){
                Logger.LogInfo("COMPONENT "+name+" at "+PathOf(obj.transform)+" pos="+obj.transform.position+" scale="+obj.transform.lossyScale);
                foreach(var f in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)){
                    if(!typeof(Camera).IsAssignableFrom(f.FieldType)&&!typeof(Transform).IsAssignableFrom(f.FieldType))continue;
                    var c=f.GetValue(obj) as Component;if(c!=null)Logger.LogInfo("LINK "+name+"."+f.Name+" -> "+PathOf(c.transform)+" pos="+c.transform.position+" scale="+c.transform.lossyScale);
                }
            }
        }
    }
    static string PathOf(Transform t){return t.parent==null?t.name:PathOf(t.parent)+"/"+t.name;}
    void Gate(string reason){if(lastGate!=reason){lastGate=reason;Logger.LogInfo("XR gate: "+reason);}}
    bool FindSources(){
        string scene=SceneManager.GetActiveScene().name;
        if(!scene.StartsWith("SCENE_TRACK_",StringComparison.Ordinal)){Gate("waiting for offline race; current scene="+scene);return false;}
        if(source!=null && cabin!=null && (source.isActiveAndEnabled && cabin.isActiveAndEnabled || DroneOutsideCamera()!=null))return true;
        var all=Camera.allCameras;
        var foundSource=all.FirstOrDefault(c=>c!=null&&c.isActiveAndEnabled&&c.name=="Main Camera"&&PathOf(c.transform).StartsWith("ACTORS/Player/PlayerModel/"));
        var foundCabin=all.FirstOrDefault(c=>c!=null&&c.isActiveAndEnabled&&c.name=="InteriorCamera"&&PathOf(c.transform).StartsWith("ACTORS/Player/CarInterior/"));
        if(foundSource==null||foundCabin==null){Gate("waiting for player cameras in "+scene+" exterior="+(foundSource!=null)+" interior="+(foundCabin!=null));return false;}
        source=foundSource;cabin=foundCabin;
        Gate("ready in "+scene+"; player exterior and interior cameras detected");
        if(!loggedSources){
            Logger.LogInfo("XR exterior="+PathOf(source.transform)+" interior="+PathOf(cabin.transform)+" scale="+worldScale.Value+" x "+cabinScale.Value);
            foreach(var c in new[]{source,cabin})Logger.LogInfo("XR SOURCE "+c.name+" near="+c.nearClipPlane+" far="+c.farClipPlane+" clear="+c.clearFlags+" fov="+c.fieldOfView+" rot="+c.transform.rotation.eulerAngles+" forward="+c.transform.forward+" up="+c.transform.up);
            loggedSources=true;
        }
        return true;
    }
    void Update(){TickUpgradeMouseCleanup();if(verboseDiagnostics.Value&&Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+15;LogCameras();LogGameComponents();} if(!stereo.Value||failed||shuttingDown||stopComplete)return;
        if(!active && !stopRequested && (FindSources()||CanStartMenu())){try{Logger.LogInfo("XR initialization starting in "+SceneManager.GetActiveScene().name);Init();}catch(Exception e){Fail(e.ToString());}}
        if(active&&!stopRequested&&(KeyEdge(0x77)|KeyEdge(0x24))){if(menuMode)menuAnchored=false;else RequestCenter("keyboard F8/Home");}
        if(active&&KeyEdge(0x76)){flipY.Value=!flipY.Value;Config.Save();Logger.LogInfo("Output flipY="+flipY.Value);}
        if(active&&!stopRequested&&KeyEdge(0x75)){fullCenter.Value=!fullCenter.Value;Config.Save();RequestCenter("center mode");Logger.LogInfo("CenterPitchAndRoll="+fullCenter.Value);}
        if(active){
            MenuHotkeys();
            bool ctrl=(GetAsyncKeyState(0x11)&0x8000)!=0;
            DirectionHotkeys(ctrl); HandHotkeys(ctrl); InteractionHotkeys(ctrl); PedalHotkeys(ctrl); WeaponHotkeys(ctrl); RevolverLayoutHotkeys(ctrl);
            bool left=KeyEdge(0x25),right=KeyEdge(0x27),up=KeyEdge(0x26),down=KeyEdge(0x28),pgup=KeyEdge(0x21),pgdown=KeyEdge(0x22);
            bool plus=KeyEdge(0xBB)|KeyEdge(0x6B), minus=KeyEdge(0xBD)|KeyEdge(0x6D);
            if(KeyEdge(0x7B)&&ctrl&&!stopRequested){captureEye=true;Logger.LogInfo("VR diagnostic eye capture requested");}
            if(ctrl&&(plus||minus)&&!stopRequested){
                StopVehicleGrip("scale adjustment");
                float old=worldScale.Value;float next=Mathf.Clamp(old*(plus?1.1f:1f/1.1f),.75f,6f);
                // Preserve world-space seat offset while changing IPD and translation scale.
                float ratio=old/next;seatX.Value*=ratio;seatY.Value*=ratio;seatZ.Value*=ratio;worldScale.Value=next;
                wheelProbeLogged=false;Config.Save();Logger.LogInfo("VR world units per meter="+next+" seat="+new Vector3(seatX.Value,seatY.Value,seatZ.Value));
            }
            if(ctrl&&(left||right||up||down||pgup||pgdown)){
                StopVehicleGrip("seat adjustment");
                seatX.Value=Mathf.Clamp(seatX.Value+(right ? .05f : 0f)-(left ? .05f : 0f),-.5f,.5f);
                float heightStep=(GetAsyncKeyState(0x10)&0x8000)!=0?.01f:.05f;
                seatY.Value=Mathf.Clamp(seatY.Value+(pgup ? heightStep : 0f)-(pgdown ? heightStep : 0f),-.5f,.5f);
                seatZ.Value=Mathf.Clamp(seatZ.Value+(up ? .05f : 0f)-(down ? .05f : 0f),-.5f,.5f);
                Config.Save();Logger.LogInfo("VR seat meters: "+new Vector3(seatX.Value,seatY.Value,seatZ.Value));
            }
        }
        if(active&&!stopRequested&&KeyEdge(0x7A)){clearVR.Value=!clearVR.Value;Config.Save();RestoreQuality();qualityLogged=false;shaderProbeLogged=false;Logger.LogInfo("VR clarity mode="+clearVR.Value);}
        if(active&&!stopRequested&&KeyEdge(0x79)){proxyOverlay.Value=!proxyOverlay.Value;Config.Save();Logger.LogInfo("VR proxy depth overlay="+proxyOverlay.Value);}
        if(active&&!stopRequested&&KeyEdge(0x78)){RequestStop();}
        if(active&&Time.unscaledTime>=nextStats){nextStats=Time.unscaledTime+5;int sent,empty,errors,state;XR.HG_Stats(out sent,out empty,out errors,out state);Logger.LogInfo("XR stats: queued="+queuedFrames+" submitted="+sent+" empty="+empty+" errors="+errors+" state="+state+" missing camera frames="+missingRenderFrames+" status="+Status());}
    }
    bool IsVREye(Camera c){return eyes.Contains(c)||overlays.Contains(c);}
    void OnCameraBeginning(ScriptableRenderContext context,Camera camera){
        if(!active||!submit||!clearVR.Value||!IsVREye(camera))return;
        if(shaderScope++!=0)return;
        oldPixelResolution=Shader.GetGlobalVector(pixelId);oldGridCells=Shader.GetGlobalVector(cellsId);oldGridOffset=Shader.GetGlobalVector(offsetId);
        oldEdge=Shader.GetGlobalFloat(edgeId);oldDither=Shader.GetGlobalFloat(ditherId);oldSplit=Shader.GetGlobalFloat(splitId);oldRing=Shader.GetGlobalFloat(ringId);oldBlend=Shader.GetGlobalFloat(blendId);oldRoll=Shader.GetGlobalFloat(rollId);
        Shader.SetGlobalVector(pixelId,new Vector4(width,height,0,0));Shader.SetGlobalVector(cellsId,new Vector4(width,height,0,0));Shader.SetGlobalVector(offsetId,Vector4.zero);
        Shader.SetGlobalFloat(edgeId,0);Shader.SetGlobalFloat(ditherId,0);Shader.SetGlobalFloat(splitId,0);Shader.SetGlobalFloat(ringId,0);Shader.SetGlobalFloat(blendId,0);Shader.SetGlobalFloat(rollId,0);
        if(!shaderProbeLogged){Logger.LogInfo("VR shader override original grid="+oldPixelResolution+" edge="+oldEdge+" dither="+oldDither+" cells="+oldGridCells+" -> "+width+"x"+height+" camera="+camera.name);shaderProbeLogged=true;}
    }
    void RestoreEyeShader(){
        if(shaderScope<=0)return;shaderScope=0;
        Shader.SetGlobalVector(pixelId,oldPixelResolution);Shader.SetGlobalVector(cellsId,oldGridCells);Shader.SetGlobalVector(offsetId,oldGridOffset);
        Shader.SetGlobalFloat(edgeId,oldEdge);Shader.SetGlobalFloat(ditherId,oldDither);Shader.SetGlobalFloat(splitId,oldSplit);Shader.SetGlobalFloat(ringId,oldRing);Shader.SetGlobalFloat(blendId,oldBlend);Shader.SetGlobalFloat(rollId,oldRoll);
    }
    void OnCameraRendered(ScriptableRenderContext context,Camera camera){
        if(IsVREye(camera)&&shaderScope>0){if(shaderScope==1)RestoreEyeShader();else shaderScope--;}
        for(int i=0;i<2;i++){if(camera==eyes[i])renderedMask|=1<<(i*2);if(camera==overlays[i])renderedMask|=1<<(i*2+1);}
    }
    static void SetProperty(Component data,string name,object value){var p=data.GetType().GetProperty(name);if(p==null||!p.CanWrite)throw new Exception("URP camera property missing: "+name);p.SetValue(data,value,null);}
    void SetUpStack(int i){
        var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData",false)).FirstOrDefault(x=>x!=null);
        if(t==null)throw new Exception("URP camera data type not found");
        var b=eyes[i].gameObject.AddComponent(t);var o=overlays[i].gameObject.AddComponent(t);
        var rt=t.GetProperty("renderType");if(rt==null)throw new Exception("URP renderType missing");
        rt.SetValue(b,Enum.Parse(rt.PropertyType,"Base"),null);rt.SetValue(o,Enum.Parse(rt.PropertyType,"Overlay"),null);
        SetProperty(b,"renderPostProcessing",false);SetProperty(o,"renderPostProcessing",false);
        var depth=t.GetField("m_ClearDepth",BindingFlags.Instance|BindingFlags.NonPublic);if(depth==null)throw new Exception("URP m_ClearDepth missing");depth.SetValue(o,true);
        var idx=t.GetField("m_RendererIndex",BindingFlags.Instance|BindingFlags.NonPublic);var original=source==null?null:source.GetComponent(t);if(idx!=null&&original!=null){var value=idx.GetValue(original);idx.SetValue(b,value);idx.SetValue(o,value);}
        SetProperty(b,"allowXRRendering",false);SetProperty(o,"allowXRRendering",false);
        var sp=t.GetProperty("cameraStack");var stack=sp==null?null:sp.GetValue(b,null) as System.Collections.IList;
        if(stack==null)throw new Exception("URP renderer does not support camera stacks");cameraStacks[i]=stack;
        Logger.LogInfo("URP base eye "+i+"; optional world-space cabin overlay prepared");
    }
    void SyncRaceRenderer(){
        if(source==null)return;
        var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData",false)).FirstOrDefault(x=>x!=null);
        if(t==null)return;var field=t.GetField("m_RendererIndex",BindingFlags.Instance|BindingFlags.NonPublic);var original=source.GetComponent(t);if(field==null||original==null)return;
        int index=(int)field.GetValue(original);if(index==lastEyeRendererIndex)return;
        for(int i=0;i<2;i++){var b=eyes[i].GetComponent(t);var o=overlays[i].GetComponent(t);if(cameraStacks[i]!=null)cameraStacks[i].Remove(overlays[i]);field.SetValue(b,index);field.SetValue(o,index);var stack=t.GetProperty("cameraStack").GetValue(b,null) as IList;if(stack==null)throw new Exception("Race URP camera stack unavailable");cameraStacks[i]=stack;}
        lastEyeRendererIndex=index;Logger.LogInfo("XR race renderer index="+index);
    }
    bool KeyEdge(int key){
        uint foreground;GetWindowThreadProcessId(GetForegroundWindow(),out foreground);
        bool down=(GetAsyncKeyState(key)&0x8000)!=0;
        if(!down){heldKeys.Remove(key);return false;}
        bool edge=heldKeys.Add(key);
        bool globalAllowed=key!=0x78 && xrHotkeys.Value && xrKeyboardFocused && active && !stopRequested && (key>=0x75&&key<=0x7B || key==0x24 || key==0x72 || key==0x73 || key==0x74 || (GetAsyncKeyState(0x11)&0x8000)!=0);
        return edge&&(foreground==processId||globalAllowed);
    }
    static object ReadMember(object obj,string name){
        if(obj==null)return null;
        for(Type t=obj.GetType();t!=null;t=t.BaseType){
            var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            var p=t.GetProperty(name,flags);if(p!=null&&p.CanRead)return p.GetValue(obj,null);
            var f=t.GetField(name,flags);if(f!=null)return f.GetValue(obj);
        }return null;
    }
    void CheckQuality(){
        if((!sharpVR.Value&&!clearVR.Value)||Time.unscaledTime<nextQualityCheck)return;nextQualityCheck=Time.unscaledTime+1;
        try{
            if(clearVR.Value){if(!anisoSaved){originalAniso=QualitySettings.anisotropicFiltering;anisoSaved=true;}QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;}
            var asset=GraphicsSettings.currentRenderPipeline;if(asset==null)return;
            var p=asset.GetType().GetProperty("renderScale");
            if(p!=null&&p.CanWrite&&p.PropertyType==typeof(float)){
                float old=(float)p.GetValue(asset,null);
                if(!pipelineScales.ContainsKey(asset)){pipelineScales.Add(asset,old);Logger.LogInfo("VR URP renderScale original="+old);}
                if(Mathf.Abs(old-1f)>.001f)p.SetValue(asset,1f,null);
            }
            var data=ReadMember(asset,"m_RendererDataList") as IEnumerable;
            if(data!=null)foreach(var d in data){
                var features=ReadMember(d,"rendererFeatures") as IEnumerable;if(features==null)continue;
                foreach(var f in features){
                    if(f==null)continue;string name=f.GetType().Name;
                    if(!qualityLogged){var m=ReadMember(f,"passMaterial") as Material;Logger.LogInfo("VR renderer feature: "+name+" active="+ReadMember(f,"isActive")+" material="+(m==null?"n/a":m.name+" shader="+m.shader.name));}
                    bool disable=(sharpVR.Value||clearVR.Value)&&name=="SmoothPixelationFeature";
                    if(clearVR.Value&&(name=="FullScreenPassRendererFeature"||name=="OutlineRendererFeature"||name=="VhsRendererFeature"))disable=true;
                    if(!disable)continue;
                    var a=ReadMember(f,"isActive");var set=f.GetType().GetMethod("SetActive",new[]{typeof(bool)});
                    if(!(a is bool)||set==null)continue;
                    if(!pixelFeatures.ContainsKey(f)){pixelFeatures.Add(f,(bool)a);Logger.LogInfo("VR disabled feature "+name+" original="+a);}
                    if((bool)a)set.Invoke(f,new object[]{false});
                }
            }
            if(!qualityLogged){Logger.LogInfo("VR quality: clarity="+clearVR.Value+" disabled features found="+pixelFeatures.Count+"; eye target="+width+"x"+height+"; colorSpace="+QualitySettings.activeColorSpace);qualityLogged=true;}
        }catch(Exception e){Logger.LogWarning("VR quality override: "+e.Message);}
    }
    void RestoreQuality(){
        RestoreEyeShader();if(anisoSaved){QualitySettings.anisotropicFiltering=originalAniso;anisoSaved=false;}
        foreach(var kv in pixelFeatures)try{var o=kv.Key as UnityEngine.Object;if(o!=null)kv.Key.GetType().GetMethod("SetActive",new[]{typeof(bool)}).Invoke(kv.Key,new object[]{kv.Value});}catch(Exception e){Logger.LogWarning("Restore pixel feature: "+e.Message);}
        foreach(var kv in pipelineScales)try{var o=kv.Key as UnityEngine.Object;if(o!=null)kv.Key.GetType().GetProperty("renderScale").SetValue(kv.Key,kv.Value,null);}catch(Exception e){Logger.LogWarning("Restore render scale: "+e.Message);}
        pixelFeatures.Clear();pipelineScales.Clear();nextQualityCheck=0;
    }
    void ClearProxies(){
        ClearCabinVolumes();
        ResetVehicleGrip();
        ResetTrackedHands();
        if(proxyRoot!=null){proxyRoot.SetActive(false);Destroy(proxyRoot);}proxyRoot=null;proxies.Clear();proxyReady=false;proxyLayer=-1;interiorRoot=null;interiorRef=null;exteriorRef=null;carPivot=null;nextProxyScan=0;
    }
    bool SetupProxies(){
        if(proxyReady&&interiorRoot!=null&&interiorRef!=null&&exteriorRef!=null&&carPivot!=null)return true;
        ClearProxies();
        if(cabin==null||source==null)return false;
        var head=cabin.transform.parent;interiorRoot=head==null?null:head.parent;
        if(interiorRoot==null||interiorRoot.name!="CarInterior")throw new Exception("Unexpected interior root");
        var aligner=head.GetComponents<Component>().FirstOrDefault(c=>c!=null&&c.GetType().Name=="CameraAligner");
        if(aligner==null)throw new Exception("CameraAligner not found on interior Head");
        interiorRef=ReadMember(aligner,"interiorCarReference") as Transform;
        exteriorRef=ReadMember(aligner,"exteriorCarReference") as Transform;
        carPivot=source.transform.parent==null?null:source.transform.parent.parent;
        if(interiorRef==null||exteriorRef==null||carPivot==null||carPivot.name!="CarBodyPivot")throw new Exception("CameraAligner references / CarBodyPivot not found");
        anchorLocal=carPivot.InverseTransformPoint(source.transform.position);anchorLocalRot=Quaternion.Inverse(carPivot.rotation)*source.transform.rotation;
        // Use only an unused layer, excluded from every original active camera, not an arbitrary game layer.
        uint used=0;foreach(var c in Camera.allCameras)if(c!=null&&!eyes.Contains(c)&&!overlays.Contains(c))used|=(uint)c.cullingMask;
        foreach(var r in Resources.FindObjectsOfTypeAll<Renderer>())if(r!=null&&r.gameObject.scene.IsValid())used|=1u<<r.gameObject.layer;
        for(int l=30;l>=8;l--)if((used&(1u<<l))==0){proxyLayer=l;break;}
        if(proxyLayer<0)throw new Exception("No isolated render layer available for VR cabin proxies");
        proxyRoot=new GameObject("HGVR_WorldCabin");proxyRoot.layer=proxyLayer;DontDestroyOnLoad(proxyRoot);
        proxyReady=true;
        var map=exteriorRef.localToWorldMatrix*interiorRef.worldToLocalMatrix;
        Logger.LogInfo("VR CABIN MAP layer="+proxyLayer+" interior="+PathOf(interiorRef)+" exterior="+PathOf(exteriorRef)+" anchorLocal="+anchorLocal+" mapped original head="+map.MultiplyPoint3x4(cabin.transform.position)+" original exterior head="+source.transform.position+" delta="+Vector3.Distance(map.MultiplyPoint3x4(cabin.transform.position),source.transform.position));
        ScanProxies();return true;
    }
    void ScanProxies(){
        if(!proxyReady||interiorRoot==null)return;
        foreach(var c in Camera.allCameras)if(c!=null&&!eyes.Contains(c)&&!overlays.Contains(c)&&(c.cullingMask&(1<<proxyLayer))!=0)throw new Exception("Original camera now includes VR proxy layer: "+PathOf(c.transform));
        removedProxies.Clear();foreach(var kv in proxies)if(kv.Key==null||kv.Value.copy==null)removedProxies.Add(kv.Key);
        foreach(var r in removedProxies){CabinProxy q;if(proxies.TryGetValue(r,out q)){if(q.copy!=null)Destroy(q.copy.gameObject);proxies.Remove(r);}}
        int added=0, unsupported=0;
        foreach(var r in interiorRoot.GetComponentsInChildren<Renderer>(true)){
            if(r==null||proxies.ContainsKey(r)||(cabin.cullingMask&(1<<r.gameObject.layer))==0)continue;
            var sprite=r as SpriteRenderer;var mesh=r as MeshRenderer;var mf=mesh==null?null:r.GetComponent<MeshFilter>();
            if(sprite==null&&(mesh==null||mf==null)){unsupported++;continue;}
            var go=new GameObject("VR_"+r.name);go.layer=proxyLayer;go.transform.SetParent(proxyRoot.transform,false);
            var q=new CabinProxy();q.original=r;q.mouseVisual=PathOf(r.transform).Contains("/CarInterior/MouseGrabber/");
            if(sprite!=null){q.copy=go.AddComponent<SpriteRenderer>();}else{q.sourceMesh=mf;q.targetMesh=go.AddComponent<MeshFilter>();q.copy=go.AddComponent<MeshRenderer>();}
            q.copy.enabled=false;q.copy.sharedMaterials=r.sharedMaterials;q.copy.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;q.copy.receiveShadows=false;
            proxies.Add(r,q);added++;
            if(added<=60)Logger.LogInfo("VR PROXY "+r.GetType().Name+" "+PathOf(r.transform)+" layer="+r.gameObject.layer);
        }
        if(added>0||Time.unscaledTime>=nextProxyLog){Logger.LogInfo("VR cabin proxies total="+proxies.Count+" new="+added+" unsupported renderer types="+unsupported);nextProxyLog=Time.unscaledTime+15;}
        foreach(var q in proxies.Values)if(q.original!=null&&q.copy!=null)q.copy.sharedMaterials=q.original.sharedMaterials;
        nextProxyScan=Time.unscaledTime+1;
    }
    static void SetMappedTransform(Transform t,Matrix4x4 m){
        Vector3 x=new Vector3(m.m00,m.m10,m.m20),y=new Vector3(m.m01,m.m11,m.m21),z=new Vector3(m.m02,m.m12,m.m22);
        float sx=x.magnitude,sy=y.magnitude,sz=z.magnitude;if(sx<1e-6f||sy<1e-6f||sz<1e-6f){t.localScale=Vector3.zero;return;}
        if(Vector3.Dot(Vector3.Cross(x,y),z)<0)sx=-sx;
        t.SetPositionAndRotation(new Vector3(m.m03,m.m13,m.m23),Quaternion.LookRotation(z/sz,y/sy));t.localScale=new Vector3(sx,sy,sz);
    }
    void SyncProxies(){
        if(Time.unscaledTime>=nextProxyScan)ScanProxies();
        var map=exteriorRef.localToWorldMatrix*interiorRef.worldToLocalMatrix;
        foreach(var q in proxies.Values){
            var r=q.original;var c=q.copy;if(c==null)continue;if(r==null||!r.enabled||!r.gameObject.activeInHierarchy||r.forceRenderingOff){c.enabled=false;continue;}
            SetMappedTransform(c.transform,map*r.transform.localToWorldMatrix);
            Vector3 layout=InteractionLayoutOffset(r.transform);
            if(layout!=Vector3.zero)c.transform.position+=layout;
            if(q.targetMesh!=null&&q.sourceMesh!=null)q.targetMesh.sharedMesh=q.sourceMesh.sharedMesh;
            var a=r as SpriteRenderer;var b=c as SpriteRenderer;
            if(a!=null&&b!=null){b.sprite=a.sprite;b.color=a.color;b.flipX=a.flipX;b.flipY=a.flipY;b.drawMode=a.drawMode;if(a.drawMode!=SpriteDrawMode.Simple)b.size=a.size;b.spriteSortPoint=a.spriteSortPoint;}
            c.sortingLayerID=r.sortingLayerID;c.sortingOrder=r.sortingOrder;
            r.GetPropertyBlock(q.block);c.SetPropertyBlock(q.block);
            c.enabled=true;
        }
        SyncCabinVolumes();
    }
    void RequestStop(){
        CloseVRMenu();ResetPedals();
        HideTrackedHands();
        stopRequested=true;submit=false;DisableEyes();if(proxyRoot!=null)proxyRoot.SetActive(false);
        Logger.LogInfo("F9: requesting graceful OpenXR session stop; retain native resources until process exit");
        if(XR.HG_RequestStop()!=1)Logger.LogWarning("XR exit request not accepted: "+Status());
    }
    void Init(){
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)throw new Exception("D3D11 required. Start via LaunchVR.cmd or Steam -force-d3d11.");
        var loader=Path.Combine(nativeDir,"openxr_loader.dll");var bridge=Path.Combine(nativeDir,"HalfGripXR.dll");
        if(!File.Exists(loader)||!File.Exists(bridge))throw new Exception("Native bridge or OpenXR loader missing. Run Install_Experimental_VR.cmd.");
        Logger.LogInfo("XR loading native bridge");
        if(LoadLibrary(bridge)==IntPtr.Zero)throw new Exception("Native bridge load error "+Marshal.GetLastWin32Error());
        nativeTouched=true;
        Logger.LogInfo("XR probing runtime and HMD");
        if(XR.HG_Probe(loader,out width,out height)!=1)throw new Exception(Status());
        DetectColorRuntime();
        Logger.LogInfo("OpenXR recommended common eye extent "+width+"x"+height);
        if(width<64||height<64||width>SystemInfo.maxTextureSize||height>SystemInfo.maxTextureSize)throw new Exception("Invalid eye size");
        rig=new GameObject("HalfGripVR_Eyes");DontDestroyOnLoad(rig);
        for(int i=0;i<2;i++){
            var desc=new RenderTextureDescriptor(width,height,GraphicsFormat.R8G8B8A8_UNorm,24);desc.msaaSamples=1;desc.useMipMap=false;desc.autoGenerateMips=false;desc.dimension=TextureDimension.Tex2D;desc.volumeDepth=1;
            targets[i]=new RenderTexture(desc);targets[i].name="HGVR Eye "+i;if(!targets[i].Create())throw new Exception("RenderTexture creation failed");
            targets[i].filterMode=FilterMode.Bilinear;
            var submitDesc=desc;submitDesc.depthBufferBits=0;
            submitTargets[i]=new RenderTexture(submitDesc);submitTargets[i].name="HGVR Submit "+i;submitTargets[i].filterMode=FilterMode.Bilinear;
            if(!submitTargets[i].Create())throw new Exception("Submit texture creation failed");
            var go=new GameObject("HGVR_Eye_"+i);go.transform.SetParent(rig.transform,false);eyes[i]=go.AddComponent<Camera>();eyes[i].enabled=false;
            var inside=new GameObject("HGVR_Cabin_"+i);inside.transform.SetParent(rig.transform,false);overlays[i]=inside.AddComponent<Camera>();overlays[i].enabled=false;SetUpStack(i);
        }
        Logger.LogInfo("XR creating D3D11 session and swapchains");
        if(XR.HG_Init(submitTargets[0].GetNativeTexturePtr(),submitTargets[1].GetNativeTexturePtr())!=1)throw new Exception(Status());
        eventPtr=XR.HG_RenderEvent();active=true;Logger.LogInfo("Native session created: "+Status()+"; flipY="+flipY.Value+"; sharpVR="+sharpVR.Value);
    }
    void RequestCenter(string reason){
        ResetPedals();StopVehicleGrip("recenter");wasCentered=false;centerSamples=0;manualCenter=true;
        Logger.LogInfo("Recenter requested: "+reason+"; stable tracked pose");
    }
    float centerChordStart=-1f; bool centerChordUsed;
    readonly float[] centerHandData=new float[20]; readonly float[] centerStickData=new float[6];
    void CheckControllerCenter(){
        int hand=leftHanded.Value?1:0;int p=hand*10, st=hand*3;
        bool down=HG_GetHands(centerHandData,20)==1&&centerHandData[p]>.5f&&centerHandData[p+8]>.85f&&centerHandData[p+9]>.85f;
        if(down)down=HG_GetSticks(centerStickData,6)==1&&centerStickData[st]>.5f&&Mathf.Abs(centerStickData[st+1])<.2f&&Mathf.Abs(centerStickData[st+2])<.2f;
        if(!down){centerChordStart=-1;centerChordUsed=false;return;}
        if(centerChordStart<0)centerChordStart=Time.realtimeSinceStartup;
        if(!centerChordUsed&&Time.realtimeSinceStartup-centerChordStart>=1f){centerChordUsed=true;if(menuMode)menuAnchored=false;else RequestCenter("secondary Grip+Trigger");}
    }
    void LateUpdate(){if(!active||failed||pending)return;
        ClearPedalSample();
        try{
            bool haveSources=!stopRequested&&FindSources();
            LogDeviceView();
            if(haveSources){SyncRaceRenderer();CheckQuality();haveSources=SetupProxies();if(haveSources&&DroneOutsideCamera()==null){if(proxyRoot!=null&&!proxyRoot.activeSelf)proxyRoot.SetActive(true);SyncProxies();}}
            bool wantMenu=!stopRequested&&WantVRMenu();
            int r=XR.HG_Begin(poses);xrKeyboardFocused=r==1;
            if(r!=1){droneButtonArmed=false;ReleaseMenuClick();RetireUpgradeMouse();menuButtonArmed=false;menuClickArmed=false;centerChordStart=-1;centerChordUsed=false;if(!wasCentered)centerSamples=0;}
            if(r==-3){CloseVRMenu();active=false;stopComplete=true;DisableEyes();if(proxyRoot!=null)proxyRoot.SetActive(false);Logger.LogInfo("XR session stopped normally; restart game to re-enable VR and restore visual settings");return;}
            if(r==0){ResetPedals();HideTrackedHands();DisableEyes();return;} if(r==-2){Fail(Status());return;}
            pending=true;renderedMask=0;submit=r==1&&(haveSources||wantMenu);
            if(r==1&&!stopRequested)SampleMenuButton();
            if(r==1&&wantMenu){droneButtonArmed=false;CheckControllerCenter();if(RenderVRMenu())return;submit=false;ResetPedals();HideTrackedHands();DisableEyes();return;}
            if(menuMode)CloseVRMenu();
            if(!submit){ResetPedals();HideTrackedHands();DisableEyes();return;}
            CheckControllerCenter();
            var p0=Pos(0);var p1=Pos(11);
            if(!wasCentered){
                // Average consecutive focused poses; don't use the pose during the button press or a large head motion.
                Vector3 sample=(p0+p1)*.5f;Quaternion head=Quaternion.Slerp(Rot(0),Rot(11),.5f);
                float ipd=Vector3.Distance(p0,p1);
                bool valid=Finite(sample.x)&&Finite(sample.y)&&Finite(sample.z)&&Finite(ipd)&&ipd>.035f&&ipd<.09f&&Finite(head.x)&&Finite(head.y)&&Finite(head.z)&&Finite(head.w);
                if(!valid)centerSamples=0;
                else {
                    if(centerSamples==0||Vector3.Distance(sample,centerMean)>.04f||Quaternion.Angle(head,centerMeanRot)>8f){centerSamples=1;centerMean=sample;centerMeanRot=head;}
                    else {centerSamples++;float weight=1f/centerSamples;centerMean=Vector3.Lerp(centerMean,sample,weight);centerMeanRot=Quaternion.Slerp(centerMeanRot,head,weight);}
                }
                if(centerSamples<(manualCenter?12:30)){ResetPedals();submit=false;HideTrackedHands();DisableEyes();return;}
                center=centerMean;head=centerMeanRot;
                var fwd=head*Vector3.forward;float yaw=Mathf.Atan2(fwd.x,fwd.z)*Mathf.Rad2Deg;
                centerYaw=fullCenter.Value?head:Quaternion.Euler(0,yaw,0);
                wasCentered=true;manualCenter=false;Logger.LogInfo("Head recentered after "+centerSamples+" stable tracked frames center="+center+" rot="+head.eulerAngles+" full="+fullCenter.Value+" IPD="+ipd+" seat="+new Vector3(seatX.Value,seatY.Value,seatZ.Value));}
            var inv=Quaternion.Inverse(centerYaw);var anchorPos=carPivot.TransformPoint(anchorLocal);var anchorRot=carPivot.rotation*anchorLocalRot;
            SampleDroneButton();
            var outside=DroneOutsideCamera();
            if(outside!=null){RenderDroneView(outside,inv);return;}
            if(proxyRoot!=null&&!proxyRoot.activeSelf){proxyRoot.SetActive(true);SyncProxies();}
            UpdateTrackedHands(inv,anchorPos,anchorRot);
            outside=DroneOutsideCamera();if(outside!=null){RenderDroneView(outside,inv);return;}
            SetupExtendedHaptics();
            UpdateSpatialReticle();
            UpdatePedals();
            frameUsesOverlay=proxyOverlay.Value;
            for(int i=0;i<2;i++){
                var stack=cameraStacks[i];if(frameUsesOverlay&&!stack.Contains(overlays[i]))stack.Add(overlays[i]);if(!frameUsesOverlay&&stack.Contains(overlays[i]))stack.Remove(overlays[i]);
                int p=i*11;
                ConfigureEye(eyes[i],source,targets[i],p,inv,worldScale.Value,false,i,anchorPos,anchorRot);
                if(frameUsesOverlay)ConfigureEye(overlays[i],source,null,p,inv,worldScale.Value,true,i,anchorPos,anchorRot);else overlays[i].enabled=false;
            }
            if(Time.unscaledTime>=nextPoseLog){nextPoseLog=Time.unscaledTime+(verboseDiagnostics.Value?3:30);LogCabinPose();}
        }catch(Exception e){Fail(e.ToString());}
    }
    void LogCabinPose(){
        var wheel=proxies.Values.FirstOrDefault(q=>q.original!=null&&q.copy!=null&&q.copy.enabled&&PathOf(q.original.transform).Contains("/Steering/"));
        if(wheel==null){Logger.LogWarning("VR pose: no active steering renderer proxy");return;}
        var wp=wheel.copy.transform.position;
        if(!wheelProbeLogged){
            var mainWheel=proxies.Values.FirstOrDefault(q=>q.original!=null&&q.copy!=null&&q.copy.enabled&&q.original.name.StartsWith("SteeringWheel_0")&&q.original.transform.parent!=null&&q.original.transform.parent.name=="Steering");
            if(mainWheel!=null){var b=mainWheel.copy.bounds;float units=Mathf.Clamp(worldScale.Value,.75f,6f);Logger.LogInfo("VR wheel bounds world="+b.size+" meters (AABB)="+(b.size/units)+" eye distance meters="+(Vector3.Distance((eyes[0].transform.position+eyes[1].transform.position)*.5f,b.center)/units));}
            foreach(var q in proxies.Values.Where(q=>q.original!=null&&q.copy!=null&&q.copy.enabled&&PathOf(q.original.transform).Contains("/Leaderboard/")).Take(8)){
                var sr=q.original as SpriteRenderer;var mat=q.original.sharedMaterial;var tex=sr!=null&&sr.sprite!=null?sr.sprite.texture:(mat!=null&&mat.HasProperty("_MainTex")?mat.mainTexture:null);
                Logger.LogInfo("VR leaderboard "+PathOf(q.original.transform)+" shader="+(mat==null?"none":mat.shader.name)+" texture="+(tex==null?"none":tex.name+" "+tex.width+"x"+tex.height+" filter="+tex.filterMode)+" bounds="+q.copy.bounds.size);
            }
            Logger.LogInfo("VR eye optics: left="+new Vector4(poses[7],poses[8],poses[9],poses[10])+" right="+new Vector4(poses[18],poses[19],poses[20],poses[21])+" worldScale="+worldScale.Value);wheelProbeLogged=true;
        }
        Logger.LogInfo("VR pose eyeL="+eyes[0].transform.position+" eyeR="+eyes[1].transform.position+" eyeRot="+eyes[0].transform.rotation.eulerAngles+" wheel="+wp+" viewportL="+eyes[0].WorldToViewportPoint(wp)+" viewportR="+eyes[1].WorldToViewportPoint(wp)+" overlay="+frameUsesOverlay);
    }
    void ConfigureEye(Camera c,Camera from,RenderTexture target,int p,Quaternion inv,float scale,bool overlay,int i,Vector3 anchorPos,Quaternion anchorRot,bool outside=false){
        c.CopyFrom(from);c.targetTexture=target;c.rect=new Rect(0,0,1,1);c.depth=20+i;c.allowMSAA=false;c.allowDynamicResolution=false;c.orthographic=false;
        int mask=1<<proxyLayer;c.cullingMask=overlay?mask:(frameUsesOverlay?(from.cullingMask&~mask):(from.cullingMask|mask));
        if(outside)c.cullingMask=from.cullingMask&~mask;
        c.clearFlags=overlay?CameraClearFlags.Depth:from.clearFlags;
        var seat=new Vector3(Mathf.Clamp(seatX.Value,-.5f,.5f),Mathf.Clamp(seatY.Value,-.5f,.5f),Mathf.Clamp(seatZ.Value,-.5f,.5f));
        if(outside)seat=Vector3.zero;
        c.transform.position=anchorPos+anchorRot*(inv*(Pos(p)-center)+seat)*Mathf.Clamp(scale,.05f,30f);
        c.transform.rotation=anchorRot*inv*Rot(p);
        float n=Mathf.Min(.05f,Mathf.Max(.015f,from.nearClipPlane)), f=Mathf.Max(n+1,from.farClipPlane);c.nearClipPlane=n;c.farClipPlane=f;
        c.ResetWorldToCameraMatrix();c.ResetCullingMatrix();c.projectionMatrix=Matrix4x4.Frustum(n*Mathf.Tan(poses[p+7]),n*Mathf.Tan(poses[p+8]),n*Mathf.Tan(poses[p+9]),n*Mathf.Tan(poses[p+10]),n,f);c.enabled=true;
    }
    Vector3 Pos(int p){return new Vector3(poses[p],poses[p+1],-poses[p+2]);}
    Quaternion Rot(int p){return new Quaternion(-poses[p+3],-poses[p+4],poses[p+5],poses[p+6]);}
    void CaptureEye(){
        captureEye=false;Texture2D image=null;var old=RenderTexture.active;
        try{RenderTexture.active=submitTargets[0];image=new Texture2D(width,height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,width,height),0,0,false);image.Apply(false,false);
            string captureName=menuMode?(settingsOpen?"HGVR-eye-settings.png":"HGVR-eye-menu.png"):(clearVR.Value?"HGVR-eye-clear.png":"HGVR-eye-baseline.png");
            string path=Path.Combine(nativeDir,captureName);File.WriteAllBytes(path,ImageConversion.EncodeToPNG(image));Logger.LogInfo("VR eye capture saved: "+Path.GetFileName(path));
        }catch(Exception e){Logger.LogWarning("VR eye capture: "+e.Message);}finally{RenderTexture.active=old;if(image!=null)Destroy(image);}
    }
    IEnumerator EndFrames(){while(true){yield return new WaitForEndOfFrame();RestoreEyeShader();if(menuMode&&xrKeyboardFocused)CaptureVRMenu();if(pending){int required=frameUsesOverlay?15:5;bool complete=submit&&(renderedMask&required)==required;if(submit&&!complete){missingRenderFrames++;if(missingRenderFrames<=3)Logger.LogWarning("XR incomplete camera mask="+renderedMask);}if(complete){
            try{
                // Explicit final surface orientation; leave the eye camera matrices and XR poses unchanged.
                var old=RenderTexture.active;try{for(int i=0;i<2;i++)Graphics.Blit(targets[i],submitTargets[i],flipY.Value?new Vector2(1,-1):Vector2.one,flipY.Value?new Vector2(0,1):Vector2.zero);}finally{RenderTexture.active=old;}
                ApplyEyeColor();queuedFrames++;if(captureEye)CaptureEye();
            }catch(Exception e){complete=false;Logger.LogError("XR final blit: "+e);}
        }GL.IssuePluginEvent(eventPtr,complete?1:2);pending=false;DisableEyes();}}}
    void DisableEyes(){foreach(var c in eyes)if(c!=null)c.enabled=false;foreach(var c in overlays)if(c!=null)c.enabled=false;}
    string Status(){var b=new StringBuilder(512);XR.HG_Status(b,b.Capacity);return b.ToString();}
    void Fail(string e){CloseVRMenu();ResetPedals();StopVehicleGrip("XR failure");RestoreEyeShader();Logger.LogError("XR stopped: "+e);failed=true;active=false;submit=false;DisableEyes();if(proxyRoot!=null)proxyRoot.SetActive(false);if(nativeTouched){try{XR.HG_RequestStop();}catch(Exception ex){Logger.LogWarning(ex.Message);}}}
    void OnDestroy(){shuttingDown=true;DisposeExtendedHaptics();ReleaseCabinVolumeResources();DisposeVRMenu();DisposeSpatialReticle();DisposePedals();DisposeVehicleGrip();SceneManager.sceneLoaded-=OnScene;RenderPipelineManager.beginCameraRendering-=OnCameraBeginning;RenderPipelineManager.endCameraRendering-=OnCameraRendered;RestoreEyeShader();DisableEyes();if(proxyRoot!=null)proxyRoot.SetActive(false);/* No graphics or loader teardown on Unity shutdown: process owns native resources. */}
}}
