using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> vrMenuEnabled,menuFlip,menuPointerInvert,settingsFlip,menuOnDominant,pointerOnSecondary;
    ConfigEntry<bool> upgradeVirtualMouse;
    Mouse upgradeMouse;
    bool upgradeMouseFault, upgradePointerValid, menuVirtualPress;
    int mouseRetireFrame=-1;
    Vector2 upgradePointer, upgradePrevious, menuPressPos;
    bool menuDragLogged;
    int menuDragMoves;
    bool menuMode,menuAnchored,menuFault,menuButtonArmed,menuClickArmed,menuMouseDown,menuFocusWarning,menuCaptured;
    int menuEscapeFrame=-1,menuLayer=-1;
    readonly System.Collections.Generic.Dictionary<Camera,int> menuSavedMasks=new System.Collections.Generic.Dictionary<Camera,int>();
    float nextPauseSearch;
    Behaviour menuPauseController;
    Type menuPauseType;
    Vector3 menuCenter;
    Quaternion menuRotation=Quaternion.identity;
    GameObject menuRoot,menuPanel,menuDot;
    LineRenderer menuRay;
    RenderTexture menuTexture;
    Material menuMaterial,menuPointerMaterial;
    Mesh menuQuadMesh,menuSphereMesh;
    Harmony menuHarmony;
    static Plugin menuOwner;
    readonly float[] menuButtons=new float[4],menuHands=new float[20],menuAim=new float[10];
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern int HG_GetMenu([Out] float[] values,int count);
    [StructLayout(LayoutKind.Sequential)] struct MenuPoint {public int x,y;}
    [StructLayout(LayoutKind.Sequential)] struct MenuRect {public int left,top,right,bottom;}
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out MenuRect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window,ref MenuPoint point);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extraInfo);
    void BindMenuConfig(){
        upgradeVirtualMouse=Config.Bind("Menu","UpgradeVirtualMouse",true,"Ctrl+F5: use Unity virtual mouse in upgrade menu; fallback to original Windows pointer.");
        russianMenu=Config.Bind("Menu","RussianSettings",false,"RU / EN button in VR settings; language is saved independently of the game.");
        vrMenuEnabled=Config.Bind("Menu","EnableVRMenu",true,"F5: original game menu on a spatial VR panel; restart restores initial menu startup.");
        menuFlip=Config.Bind("Menu","FlipMenuCaptureY",true,"F4: correct the menu panel texture orientation only.");
        menuPointerInvert=Config.Bind("Menu","InvertPointerY",false,"Ctrl+F4: independent vertical pointer correction (original menu only).");
        settingsFlip=Config.Bind("Menu","FlipSettingsTextureY",false,"Ctrl+Shift+F4: independent orientation of custom settings panel and its hit coordinates.");
        menuOnDominant=Config.Bind("Menu","MenuOnDominantHand",false,"Use B/Y on the dominant rather than secondary controller.");
        pointerOnSecondary=Config.Bind("Menu","PointerOnSecondaryHand",false,"Use secondary rather than dominant controller for UI pointer.");
    }
    bool IsUIScene(){return SceneManager.GetActiveScene().name.StartsWith("SCENE_UI_",StringComparison.Ordinal);}
    bool CanStartMenu(){
        if(!vrMenuEnabled.Value||menuFault||!IsUIScene())return false;
        // Wait until an original screen camera exists. No extra XR session is created on scene changes.
        source=Camera.allCameras.FirstOrDefault(c=>c!=null&&c.isActiveAndEnabled&&c.targetTexture==null);
        if(source==null)return false;
        Gate("ready for spatial original UI panel in "+SceneManager.GetActiveScene().name);return true;
    }
    bool IsRacePaused(){
        if(!SceneManager.GetActiveScene().name.StartsWith("SCENE_TRACK_",StringComparison.Ordinal))return false;
        if(menuPauseController==null&&Time.unscaledTime>=nextPauseSearch){
            nextPauseSearch=Time.unscaledTime+.5f;
            if(menuPauseType==null)menuPauseType=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("PauseController",false)).FirstOrDefault(t=>t!=null);
            if(menuPauseType!=null)menuPauseController=UnityEngine.Object.FindObjectsByType(menuPauseType,FindObjectsSortMode.None).OfType<Behaviour>().FirstOrDefault(x=>x!=null&&x.isActiveAndEnabled);
        }
        if(menuPauseController==null)return false;
        object state=ReadMember(menuPauseController,"isPaused");return state is bool&&(bool)state;
    }
    bool WantVRMenu(){return vrMenuEnabled.Value&&!menuFault&&(IsUIScene()||IsRacePaused());}
    void EnsureMenuHooks(){
        if(menuHarmony!=null)return;
        var game=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Assembly-CSharp");
        var t=game.GetType("GameInput",true);
        var methods=t.GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
        var targets=methods.Where(m=>(m.Name=="GetKeyDown"||m.Name=="KeyUp")&&m.ReturnType==typeof(bool)&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType.IsEnum).ToArray();
        if(targets.Length!=2)throw new Exception("GameInput Escape methods not found");
        menuHarmony=new Harmony("noivi.halfgripvr.menu");menuOwner=this;
        var postfix=typeof(Plugin).GetMethod("MenuEscapePostfix",BindingFlags.Static|BindingFlags.NonPublic);
        foreach(var m in targets)menuHarmony.Patch(m,postfix:new HarmonyMethod(postfix));
        Logger.LogInfo("VR menu: original GameInput Escape hooks ready");
        // Only supplement the legacy GameInput position while our upgrade pointer is active.
        // The original DraggableItem.OnEndDrag also uses this for dropping onto the car.
        try {
            var position=t.GetMethod("get_mousePosition",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
            if(position==null||position.ReturnType!=typeof(Vector3))throw new MissingMethodException("GameInput.get_mousePosition");
            menuHarmony.Patch(position,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("UpgradePositionPostfix",BindingFlags.Static|BindingFlags.NonPublic)));
            foreach(string name in new[]{"DraggableItem","InventoryHold"}){
                var type=game.GetType(name,false);if(type==null)continue;
                foreach(string method in new[]{"OnBeginDrag","OnDrag","OnEndDrag"}){
                    var callback=type.GetMethods(MemberFlags).FirstOrDefault(m=>m.Name==method&&m.GetParameters().Length==1);
                    if(callback!=null)menuHarmony.Patch(callback,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("UpgradeDragTrace",BindingFlags.Static|BindingFlags.NonPublic)));
                }
            }
        }catch(Exception e){Logger.LogWarning("VR upgrade pointer integration: "+e.Message);}

    }
    static void MenuEscapePostfix(object __0,ref bool __result){
        var p=menuOwner;
        if(p!=null&&p.active&&!p.stopRequested&&!p.failed&&p.menuEscapeFrame==Time.frameCount&&Convert.ToInt32(__0)==27)__result=true;
    }
    int MenuHand(){return (leftHanded.Value?0:1)^(menuOnDominant.Value?0:1);}
    int PointerHand(){return (leftHanded.Value?0:1)^(pointerOnSecondary.Value?1:0);}
    void SampleMenuButton(){
        int offset=MenuHand()*2;
        bool valid=HG_GetMenu(menuButtons,4)==1&&menuButtons[offset]>.5f;
        if(!valid){menuButtonArmed=false;return;}
        if(menuButtons[offset+1]<.5f){menuButtonArmed=true;return;}
        if(!menuButtonArmed)return;menuButtonArmed=false;
        if(!IsUIScene()&&!SceneManager.GetActiveScene().name.StartsWith("SCENE_TRACK_",StringComparison.Ordinal))return;
        try{
            if(settingsOpen){ToggleVRSettings();return;}
            EnsureMenuHooks();ReleaseMenuClick();menuClickArmed=false;ResetPedals();StopVehicleGrip("controller Escape");
            // Native input is sampled in LateUpdate; the next Update observes the one-frame Escape event.
            menuEscapeFrame=Time.frameCount+1;
            Logger.LogInfo("VR controller Escape queued scene="+SceneManager.GetActiveScene().name+" paused="+IsRacePaused());
        }catch(Exception e){Logger.LogWarning("VR controller Escape unavailable: "+e.Message);}
    }
    void MenuHotkeys(){
        if(stopRequested)return;
        if(KeyEdge(0x72)&&vrMenuEnabled.Value&&(IsUIScene()||IsRacePaused())){
            if(menuFault||settingsFault){ResetMenuScene();settingsOpen=true;Logger.LogInfo("VR settings retry requested");}
            else if(menuMode)ToggleVRSettings();else {settingsOpen=true;settingsDirty=true;}
        }
        if(KeyEdge(0x74)){
            if((GetAsyncKeyState(0x11)&0x8000)!=0){CancelMenuClick("backend switch");RetireUpgradeMouse();upgradeVirtualMouse.Value=!upgradeVirtualMouse.Value;upgradeMouseFault=false;menuClickArmed=false;Config.Save();Logger.LogInfo("VR upgrade virtual mouse="+upgradeVirtualMouse.Value);}
            else{vrMenuEnabled.Value=!vrMenuEnabled.Value;ResetMenuScene();Config.Save();Logger.LogInfo("VR menu panel enabled="+vrMenuEnabled.Value);}
        }
        if(KeyEdge(0x73)){if((GetAsyncKeyState(0x11)&0x8000)!=0){if((GetAsyncKeyState(0x10)&0x8000)!=0){settingsFlip.Value=!settingsFlip.Value;ApplySettingsOrientation();Logger.LogInfo("VR settings texture flip="+settingsFlip.Value);}else{menuPointerInvert.Value=!menuPointerInvert.Value;Logger.LogInfo("VR menu pointer invert="+menuPointerInvert.Value);}}else{menuFlip.Value=!menuFlip.Value;ApplyMenuTexture();Logger.LogInfo("VR menu capture flip="+menuFlip.Value);}CancelMenuClick("orientation changed");menuClickArmed=false;Config.Save();}
    }
    void ApplyMenuTexture(){
        if(menuMaterial==null)return;
        var scale=menuFlip.Value?new Vector2(1,-1):Vector2.one;var offset=menuFlip.Value?new Vector2(0,1):Vector2.zero;
        if(menuMaterial.HasProperty("_BaseMap")){menuMaterial.SetTexture("_BaseMap",menuTexture);menuMaterial.SetTextureScale("_BaseMap",scale);menuMaterial.SetTextureOffset("_BaseMap",offset);}
        if(menuMaterial.HasProperty("_MainTex")){menuMaterial.SetTexture("_MainTex",menuTexture);menuMaterial.SetTextureScale("_MainTex",scale);menuMaterial.SetTextureOffset("_MainTex",offset);}
        if(menuMaterial.IsKeywordEnabled("_EMISSION")&&menuMaterial.HasProperty("_EmissionMap")){menuMaterial.SetTexture("_EmissionMap",menuTexture);menuMaterial.SetTextureScale("_EmissionMap",scale);menuMaterial.SetTextureOffset("_EmissionMap",offset);}
    }
    Material MenuMat(Color color){
        // Unity strips unreferenced shaders from the player. Resolve loaded shader objects too.
        var loaded=Resources.FindObjectsOfTypeAll<Shader>();
        foreach(string name in new[]{"Universal Render Pipeline/Unlit","Unlit/Texture","UI/Default","Universal Render Pipeline/Lit","Sprites/Default","Unlit/Transparent"}){
            var shader=Shader.Find(name);
            if(shader==null||!shader.isSupported)shader=loaded.FirstOrDefault(x=>x!=null&&x.isSupported&&x.name==name);
            if(shader==null||!shader.isSupported)continue;
            var mat=new Material(shader);mat.name="HGVR menu material "+name;
            if(!mat.HasProperty("_BaseMap")&&!mat.HasProperty("_MainTex")){Destroy(mat);continue;}
            if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",color);
            if(mat.HasProperty("_Color"))mat.SetColor("_Color",color);
            if(mat.HasProperty("_Cull"))mat.SetInt("_Cull",0);
            // Lit is confirmed present in the game. Use opaque emission, so the panel does not depend on scene lights or capture alpha.
            if(name=="Universal Render Pipeline/Lit"&&mat.HasProperty("_EmissionMap")&&mat.HasProperty("_EmissionColor")){
                mat.SetColor("_BaseColor",new Color(0,0,0,1));mat.SetTexture("_EmissionMap",Texture2D.whiteTexture);mat.SetColor("_EmissionColor",color);
                mat.EnableKeyword("_EMISSION");mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
                if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",0);
                if(mat.HasProperty("_SpecularHighlights")){mat.SetFloat("_SpecularHighlights",0);mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");}
                if(mat.HasProperty("_EnvironmentReflections")){mat.SetFloat("_EnvironmentReflections",0);mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");}
            }
            Logger.LogInfo("VR menu material shader="+shader.name+" emission="+mat.IsKeywordEnabled("_EMISSION"));return mat;
        }
        Logger.LogWarning("VR menu available shaders: "+string.Join(", ",loaded.Where(x=>x!=null&&x.isSupported).Select(x=>x.name).Distinct().Take(40).ToArray()));
        throw new Exception("No supported menu texture shader (including Lit/UI fallback)");
    }
    GameObject MenuPrimitive(PrimitiveType type,string name,Material mat){
        var go=GameObject.CreatePrimitive(type);go.name=name;go.layer=menuLayer;go.transform.SetParent(menuRoot.transform,false);
        var coll=go.GetComponent<Collider>();if(coll!=null){coll.enabled=false;Destroy(coll);}
        var filter=go.GetComponent<MeshFilter>();
        if(filter!=null&&filter.sharedMesh!=null){
            // UI and sprite shader fallbacks read vertex COLOR; built-in primitive meshes need not supply it.
            Mesh colored=type==PrimitiveType.Quad?menuQuadMesh:menuSphereMesh;
            if(colored==null){colored=Instantiate(filter.sharedMesh);var white=new Color32[colored.vertexCount];for(int i=0;i<white.Length;i++)white[i]=new Color32(255,255,255,255);colored.colors32=white;if(type==PrimitiveType.Quad)menuQuadMesh=colored;else menuSphereMesh=colored;}
            filter.sharedMesh=colored;
        }
        var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;return go;
    }
    void EnsureMenuPanel(){
        if(menuRoot!=null&&menuPanel!=null&&menuDot!=null&&menuRay!=null&&menuMaterial!=null&&menuPointerMaterial!=null)return;
        if(menuRoot!=null){bool requested=settingsOpen;DestroyMenuVisuals();settingsOpen=requested;}
        uint used=0;foreach(var c in Camera.allCameras)if(c!=null&&!IsVREye(c))used|=(uint)c.cullingMask;
        foreach(var r in Resources.FindObjectsOfTypeAll<Renderer>())if(r!=null&&r.gameObject.scene.IsValid())used|=1u<<r.gameObject.layer;
        if(proxyLayer>=0)used|=1u<<proxyLayer;
        for(int l=30;l>=8;l--)if((used&(1u<<l))==0){menuLayer=l;break;}
        if(menuLayer<0){
            // Some UI cameras include every layer; choose a layer with no existing renderer and exclude it from desktop cameras temporarily.
            uint renderUsed=0;foreach(var r in Resources.FindObjectsOfTypeAll<Renderer>())if(r!=null&&r.gameObject.scene.IsValid())renderUsed|=1u<<r.gameObject.layer;
            if(proxyLayer>=0)renderUsed|=1u<<proxyLayer;
            for(int l=30;l>=8;l--)if((renderUsed&(1u<<l))==0){menuLayer=l;break;}
        }
        if(menuLayer<0)throw new Exception("No isolated render layer for menu");
        menuRoot=new GameObject("HGVR_SpatialMenu");menuRoot.layer=menuLayer;DontDestroyOnLoad(menuRoot);
        menuMaterial=MenuMat(Color.white);menuPointerMaterial=MenuMat(new Color(.1f,1f,.8f,1));
        menuPanel=MenuPrimitive(PrimitiveType.Quad,"HGVR_OriginalMenu",menuMaterial);
        menuDot=MenuPrimitive(PrimitiveType.Sphere,"HGVR_MenuPointer",menuPointerMaterial);menuDot.transform.localScale=Vector3.one*.013f;menuDot.SetActive(false);
        var ray=new GameObject("HGVR_MenuRay");ray.layer=menuLayer;ray.transform.SetParent(menuRoot.transform,false);
        menuRay=ray.AddComponent<LineRenderer>();menuRay.useWorldSpace=true;menuRay.positionCount=2;menuRay.startWidth=.002f;menuRay.endWidth=.002f;menuRay.sharedMaterial=menuPointerMaterial;menuRay.shadowCastingMode=ShadowCastingMode.Off;menuRay.receiveShadows=false;menuRay.enabled=false;
        Logger.LogInfo("VR spatial menu created on isolated layer "+menuLayer);
    }
    void IsolateMenuFromDesktop(){
        foreach(var c in Camera.allCameras)if(c!=null&&!IsVREye(c)&&(c.cullingMask&(1<<menuLayer))!=0){if(!menuSavedMasks.ContainsKey(c))menuSavedMasks[c]=c.cullingMask;c.cullingMask&=~(1<<menuLayer);}
    }
    void RestoreMenuMasks(){foreach(var kv in menuSavedMasks)if(kv.Key!=null)kv.Key.cullingMask=kv.Value;menuSavedMasks.Clear();}
    void EnsureMenuTexture(){
        int w=Screen.width,h=Screen.height;if(w<64||h<64||w>SystemInfo.maxTextureSize||h>SystemInfo.maxTextureSize)throw new Exception("Invalid desktop UI size");
        if(menuTexture!=null&&menuTexture.width==w&&menuTexture.height==h)return;
        if(menuTexture!=null){Destroy(menuTexture);menuTexture=null;}
        menuTexture=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32);menuTexture.name="HGVR Desktop UI Capture";menuTexture.filterMode=FilterMode.Bilinear;if(!menuTexture.Create())throw new Exception("Cannot allocate UI capture");
        menuCaptured=false;ApplyMenuTexture();Logger.LogInfo("VR menu capture size="+w+"x"+h);
    }
    void CaptureVRMenu(){
        if(menuFault||menuTexture==null||settingsOpen)return;
        try{ScreenCapture.CaptureScreenshotIntoRenderTexture(menuTexture);if(!menuCaptured){menuCaptured=true;Logger.LogInfo("VR menu first desktop capture queued");}}
        catch(Exception e){CloseVRMenu();DestroyMenuVisuals();menuFault=true;Logger.LogWarning("VR menu capture failed; F5 can retry: "+e);}
    }
    bool RenderVRMenu(){
        try{
            ResetPedals();HideTrackedHands();HideSpatialReticle();
            if(!menuMode){StopVehicleGrip("VR menu entered");menuMode=true;menuAnchored=false;menuClickArmed=false;Logger.LogInfo("VR menu entered scene="+SceneManager.GetActiveScene().name);}
            EnsureMenuPanel();IsolateMenuFromDesktop();EnsureMenuTexture();menuRoot.SetActive(true);
            if(!menuAnchored){menuCenter=(Pos(0)+Pos(11))*.5f;Vector3 forward=Quaternion.Slerp(Rot(0),Rot(11),.5f)*Vector3.forward;menuRotation=Quaternion.Euler(0,Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,0);menuAnchored=true;}
            var inv=Quaternion.Inverse(menuRotation);float aspect=(float)menuTexture.width/menuTexture.height;
            float w=Mathf.Min(1.95f,1.10f*aspect),h=w/aspect;
            menuPanel.transform.SetPositionAndRotation(new Vector3(0,0,1.65f),Quaternion.identity);menuPanel.transform.localScale=new Vector3(w,h,1);
            if(!settingsFault)try{UpdateSettingsUI(w,h);}catch(Exception e){ResetSettingsUI();settingsFault=true;settingsOpen=false;menuPanel.SetActive(true);Logger.LogWarning("VR settings panel failed; original menu remains available: "+e); }
            // Keep the original desktop view on the panel, not the driver's HUD or camera transforms.
            frameUsesOverlay=false;
            for(int i=0;i<2;i++){
                if(cameraStacks[i].Contains(overlays[i]))cameraStacks[i].Remove(overlays[i]);overlays[i].enabled=false;
                var c=eyes[i];int p=i*11;c.targetTexture=targets[i];c.rect=new Rect(0,0,1,1);c.depth=20+i;c.allowMSAA=false;c.allowDynamicResolution=false;c.orthographic=false;
                c.cullingMask=1<<menuLayer;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.025f,.03f,.04f,1);
                c.transform.SetPositionAndRotation(inv*(Pos(p)-menuCenter),inv*Rot(p));c.nearClipPlane=.025f;c.farClipPlane=20f;
                c.ResetWorldToCameraMatrix();c.ResetCullingMatrix();float n=c.nearClipPlane,f=c.farClipPlane;
                c.projectionMatrix=Matrix4x4.Frustum(n*Mathf.Tan(poses[p+7]),n*Mathf.Tan(poses[p+8]),n*Mathf.Tan(poses[p+9]),n*Mathf.Tan(poses[p+10]),n,f);c.enabled=true;
            }
            UpdateMenuPointer(inv,w,h);return true;
        }catch(Exception e){CloseVRMenu();DestroyMenuVisuals();menuFault=true;Logger.LogWarning("VR menu disabled; original desktop menu remains available: "+e);return false;}
    }
    bool InUpgradeScene(){return SceneManager.GetActiveScene().name=="SCENE_UI_UpgradeMenu";}
    static void UpgradePositionPostfix(ref Vector3 __result){
        var p=menuOwner;if(p!=null&&p.upgradePointerValid&&p.InUpgradeScene())__result=new Vector3(p.upgradePointer.x,p.upgradePointer.y,0);
    }
    static void UpgradeDragTrace(object __instance,MethodBase __originalMethod){
        var p=menuOwner;if(p==null||!p.menuMode||!p.InUpgradeScene())return;
        string name=__originalMethod.Name;
        if(name=="OnDrag"&&++p.menuDragMoves!=1&&p.menuDragMoves%60!=0)return;
        if(name=="OnBeginDrag")p.menuDragMoves=0;
        p.Logger.LogInfo("VR upgrade Unity callback "+__instance.GetType().Name+"."+name+" position="+p.upgradePointer+" moves="+p.menuDragMoves);
    }
    bool UseUpgradeMouse(){return upgradeVirtualMouse.Value&&!upgradeMouseFault&&InUpgradeScene();}
    bool QueueUpgradeMouse(Vector2 position,bool down){
        try{
            EnsureMenuHooks();
            if(upgradeMouse==null||!upgradeMouse.added){upgradeMouse=InputSystem.AddDevice<Mouse>("HalfGripVRMenuMouse");upgradePrevious=position;Logger.LogInfo("VR upgrade virtual mouse created id="+upgradeMouse.deviceId);}
            mouseRetireFrame=-1;
            var state=new MouseState{position=position,delta=position-upgradePrevious,scroll=Vector2.zero}.WithButton(MouseButton.Left,down);
            InputSystem.QueueStateEvent(upgradeMouse,state);
            upgradePrevious=position;upgradePointer=position;upgradePointerValid=true;return true;
        }catch(Exception e){upgradeMouseFault=true;upgradePointerValid=false;Logger.LogWarning("VR upgrade virtual mouse unavailable; Windows pointer fallback: "+e);RetireUpgradeMouse();return false;}
    }
    void RetireUpgradeMouse(){
        if(upgradeMouse!=null&&upgradeMouse.added&&mouseRetireFrame<0)mouseRetireFrame=Time.frameCount+3;
        else if(upgradeMouse==null||!upgradeMouse.added)upgradePointerValid=false;
    }
    void TickUpgradeMouseCleanup(){
        if(mouseRetireFrame<0||Time.frameCount<mouseRetireFrame)return;
        try{if(upgradeMouse!=null&&upgradeMouse.added)InputSystem.RemoveDevice(upgradeMouse);}catch(Exception e){Logger.LogWarning("VR upgrade mouse cleanup: "+e.Message);}
        upgradeMouse=null;mouseRetireFrame=-1;upgradePointerValid=false;
    }
    void UpdateMenuPointer(Quaternion inv,float width,float height){
        int hand=PointerHand(),p=hand*10,a=hand*5;
        menuDot.SetActive(false);menuRay.enabled=false;
        if(HG_GetHands(menuHands,20)!=1||menuHands[p]<.5f){CancelMenuClick("tracking lost");menuClickArmed=false;return;}
        float trigger=menuHands[p+9];if(!Finite(trigger)){CancelMenuClick("invalid trigger");menuClickArmed=false;return;}
        if(trigger<.25f&&!menuMouseDown)menuClickArmed=true;
        var pos=inv*(new Vector3(menuHands[p+1],menuHands[p+2],-menuHands[p+3])-menuCenter);
        var grip=new Quaternion(-menuHands[p+4],-menuHands[p+5],menuHands[p+6],menuHands[p+7]);
        var aim=grip;if(HG_GetAim(menuAim,10)==1&&menuAim[a]>.5f)aim=new Quaternion(-menuAim[a+1],-menuAim[a+2],menuAim[a+3],menuAim[a+4]);
        Vector3 dir=inv*aim*Vector3.forward;
        if(dir.z<.02f){CancelMenuClick("invalid ray direction");return;}
        float distance=(1.65f-pos.z)/dir.z;if(distance<=0||distance>10f){CancelMenuClick("invalid ray intersection");return;}
        Vector3 hit=pos+dir*distance;menuRay.SetPosition(0,pos);
        // A press owns its original panel until release, even over the settings footer.
        if(!menuMouseDown&&!settingsFault&&HandleSettingsPointer(hit,trigger,height)){RetireUpgradeMouse();return;}
        float u=hit.x/width+.5f,v=hit.y/height+.5f;
        if(!Finite(u)||!Finite(v)){CancelMenuClick("invalid pointer");menuClickArmed=false;return;}
        bool inside=u>=0&&u<=1&&v>=0&&v<=1;
        if(!inside&&!menuMouseDown){if(trigger>.25f)menuClickArmed=false;return;}
        if(inside){menuDot.transform.position=hit-Vector3.forward*.012f;menuDot.SetActive(true);menuRay.SetPosition(1,menuDot.transform.position);menuRay.enabled=true;}
        IntPtr win=GetForegroundWindow();uint pid;GetWindowThreadProcessId(win,out pid);
        if(pid!=processId||!menuCaptured){CancelMenuClick("focus/capture lost");menuClickArmed=false;if(pid!=processId&&!menuFocusWarning){menuFocusWarning=true;Logger.LogWarning("VR menu pointer: focus the Half Grip desktop window to enable clicks");}return;}
        menuFocusWarning=false;
        float desktopV=menuFlip.Value?1-v:v;if(menuPointerInvert.Value)desktopV=1-desktopV;
        bool start=inside&&trigger>.65f&&menuClickArmed&&!menuMouseDown;
        bool release=menuMouseDown&&trigger<.25f;
        bool down=(menuMouseDown&&!release)||start;
        var screenPosition=new Vector2(Mathf.Clamp(u,-.2f,1.2f)*Mathf.Max(1,Screen.width-1),(1-Mathf.Clamp(desktopV,-.2f,1.2f))*Mathf.Max(1,Screen.height-1));
        bool useVirtual=menuMouseDown?menuVirtualPress:UseUpgradeMouse();
        if(useVirtual){
            if(!QueueUpgradeMouse(screenPosition,down)){if(menuMouseDown){CancelMenuClick("virtual mouse failed");menuClickArmed=false;return;}useVirtual=false;}
        }
        if(!useVirtual){
            MenuRect rect;if(!GetClientRect(win,out rect)||rect.right<=rect.left||rect.bottom<=rect.top){CancelMenuClick("invalid window");menuClickArmed=false;return;}
            var point=new MenuPoint{x=rect.left+Mathf.RoundToInt(Mathf.Clamp01(u)*(rect.right-rect.left-1)),y=rect.top+Mathf.RoundToInt(Mathf.Clamp01(desktopV)*(rect.bottom-rect.top-1))};
            if(!ClientToScreen(win,ref point)||!SetCursorPos(point.x,point.y)){CancelMenuClick("cursor unavailable");menuClickArmed=false;return;}
            if(start)mouse_event(2,0,0,0,UIntPtr.Zero);
            if(release)mouse_event(4,0,0,0,UIntPtr.Zero);
        }
        if(start){menuMouseDown=true;menuVirtualPress=useVirtual;menuClickArmed=false;menuPressPos=screenPosition;menuDragLogged=false;Logger.LogInfo("VR menu pointer down backend="+(useVirtual?"Unity":"Windows")+" u="+u.ToString("F3")+" v="+v.ToString("F3"));}
        if(menuMouseDown&&!menuDragLogged&&Vector2.Distance(menuPressPos,screenPosition)>8){menuDragLogged=true;Logger.LogInfo("VR menu pointer drag movement pixels="+Vector2.Distance(menuPressPos,screenPosition).ToString("F1"));}
        if(release){Logger.LogInfo("VR menu pointer up dragged="+menuDragLogged+" position="+screenPosition);menuMouseDown=false;menuVirtualPress=false;menuClickArmed=true;}
    }
    void CancelMenuClick(string reason){
        if(menuMouseDown){
            if(menuVirtualPress){
                // Cancel outside all drop zones rather than completing a purchase at the last valid target.
                try{if(upgradeMouse!=null&&upgradeMouse.added){upgradePointer=upgradePrevious=new Vector2(-10000,-10000);upgradePointerValid=true;InputSystem.QueueStateEvent(upgradeMouse,new MouseState{position=upgradePointer}.WithButton(MouseButton.Left,false));}}catch(Exception e){Logger.LogWarning("VR menu cancellation: "+e.Message);}
            }else mouse_event(4,0,0,0,UIntPtr.Zero);
            Logger.LogInfo("VR menu pointer cancelled: "+reason);menuMouseDown=false;menuVirtualPress=false;
        }
        menuClickArmed=false;
    }
    void ReleaseMenuClick(){if(menuMouseDown)CancelMenuClick("menu/context changed");}
    void CloseVRMenu(){RestoreMenuMasks();ReleaseMenuClick();RetireUpgradeMouse();menuClickArmed=false;menuAnchored=false;settingsOpen=false;settingsDirty=true;if(menuRoot!=null)menuRoot.SetActive(false);if(menuMode)Logger.LogInfo("VR menu exited");menuMode=false;}
    void ResetMenuScene(){
        CloseVRMenu();DestroyMenuVisuals();menuFault=false;menuButtonArmed=false;menuPauseController=null;nextPauseSearch=0;menuEscapeFrame=-1;
    }
    void DestroyMenuVisuals(){
        ResetSettingsUI();
        if(menuRoot!=null){menuRoot.SetActive(false);Destroy(menuRoot);}if(menuMaterial!=null)Destroy(menuMaterial);if(menuPointerMaterial!=null)Destroy(menuPointerMaterial);if(menuTexture!=null)Destroy(menuTexture);
        if(menuQuadMesh!=null)Destroy(menuQuadMesh);if(menuSphereMesh!=null)Destroy(menuSphereMesh);menuQuadMesh=menuSphereMesh=null;
        menuRoot=menuPanel=menuDot=null;menuRay=null;menuMaterial=menuPointerMaterial=null;menuTexture=null;menuLayer=-1;menuCaptured=false;
    }
    void DisposeVRMenu(){ResetMenuScene();if(upgradeMouse!=null){mouseRetireFrame=Time.frameCount;TickUpgradeMouseCleanup();}if(menuHarmony!=null){menuHarmony.UnpatchSelf();menuHarmony=null;}if(menuOwner==this)menuOwner=null;}
}
}
