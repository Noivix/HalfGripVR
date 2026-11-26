using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> vrWeapons, vrReticle;
    ConfigEntry<float> reticleMeters;
    sealed class LayoutProfile {
        public ConfigEntry<bool> enabled,ammoEnabled;
        public ConfigEntry<float> down,back,ammoDown,ammoBack,ammoRight;
        public string name;
    }
    readonly System.Collections.Generic.Dictionary<Transform,LayoutProfile> weaponLayouts=new System.Collections.Generic.Dictionary<Transform,LayoutProfile>();
    readonly System.Collections.Generic.Dictionary<Transform,LayoutProfile> ammoLayouts=new System.Collections.Generic.Dictionary<Transform,LayoutProfile>();
    LayoutProfile revolverProfile,pumpProfile,automaticProfile,breakProfile,sawedProfile,activeLayout,sharedLayout;
    ConfigEntry<bool> sharedEquipmentLayout;
    LayoutProfile EffectiveLayout(LayoutProfile profile){return profile!=null&&sharedEquipmentLayout!=null&&sharedEquipmentLayout.Value?sharedLayout:profile;}
    void ToggleSharedLayout(){
        StopVehicleGrip("equipment profile scope changed");EndAmmoLayoutDrag();
        sharedEquipmentLayout.Value=!sharedEquipmentLayout.Value;settingsFamily=-1;settingsDirty=true;Config.Save();
        Logger.LogInfo("VR equipment profile scope="+(sharedEquipmentLayout.Value?"Shared":"Individual"));
    }
    Behaviour movingAmmo; Transform movingAmmoCollider; LayoutProfile movingAmmoProfile;
    Vector3 ammoStartOffset,ammoStartPalm; float ammoTravel;
    LayoutProfile BindLayout(string prefix,string name,LayoutProfile seed=null){return new LayoutProfile{
        name=name,enabled=Config.Bind("Interactions",prefix+"LayoutEnabled",seed==null?true:seed.enabled.Value,"VR-only equipment layout."),
        down=Config.Bind("Interactions",prefix+"DownMeters",seed==null ? .10f:seed.down.Value,"Vertical VR layout offset."),
        back=Config.Bind("Interactions",prefix+"BackMeters",seed==null ? .15f:seed.back.Value,"Depth VR layout offset."),
        ammoEnabled=Config.Bind("Interactions",prefix+"AmmoLayoutEnabled",seed==null?true:seed.ammoEnabled.Value,"Ctrl+Shift+V: independent holder layout; false follows the gun as in 0.14."),
        ammoDown=Config.Bind("Interactions",prefix+"AmmoDownMeters",seed==null?0f:seed.ammoDown.Value,"Ctrl+Shift+U/O: independent ammo vertical offset."),
        ammoBack=Config.Bind("Interactions",prefix+"AmmoBackMeters",seed==null ? .10f:seed.ammoBack.Value,"Ctrl+Shift+Y/L: independent ammo depth offset."),
        ammoRight=Config.Bind("Interactions",prefix+"AmmoRightMeters",seed==null?0f:seed.ammoRight.Value,"Ctrl+Shift+A/D: independent ammo lateral offset.")};}
    Transform CabinBranch(Transform t){if(t==null||interiorRoot==null)return null;while(t!=null&&t.parent!=interiorRoot)t=t.parent;return t;}
    void ClearWeaponLayouts(){weaponLayouts.Clear();ammoLayouts.Clear();activeLayout=null;EndAmmoLayoutDrag();}
    LayoutProfile ProfileFor(Behaviour gun){switch(gun.GetType().Name){case "NRevolver":return revolverProfile;case "NPumpActionGun":return pumpProfile;case "NAutomaticGun":return automaticProfile;case "NSawedOff":return sawedProfile;default:return breakProfile;}}
    static bool InLayoutTree(Transform t,Transform root){return t!=null&&root!=null&&(t==root||t.IsChildOf(root));}
    bool FindAmmoLayout(Transform t,out LayoutProfile profile){
        for(var node=t;node!=null&&node!=interiorRoot;node=node.parent)if(ammoLayouts.TryGetValue(node,out profile))return true;
        profile=null;return false;
    }
    Vector3 GunOffsetMeters(LayoutProfile p){
        p=EffectiveLayout(p);
        if(p==null||!p.enabled.Value||!Finite(p.down.Value)||!Finite(p.back.Value))return Vector3.zero;
        return new Vector3(0,-Mathf.Clamp(p.down.Value,-.20f,.40f),-Mathf.Clamp(p.back.Value,-.20f,.40f));
    }
    Vector3 AmmoOffsetMeters(LayoutProfile p){
        p=EffectiveLayout(p);
        if(p==null)return Vector3.zero;
        if(!p.ammoEnabled.Value)return GunOffsetMeters(p);
        if(!Finite(p.ammoDown.Value)||!Finite(p.ammoBack.Value)||!Finite(p.ammoRight.Value))return Vector3.zero;
        return new Vector3(Mathf.Clamp(p.ammoRight.Value,-.35f,.35f),-Mathf.Clamp(p.ammoDown.Value,-.40f,.40f),-Mathf.Clamp(p.ammoBack.Value,-.30f,.40f));
    }
    bool MovingAmmoTree(Transform t){return movingAmmo!=null&&(InLayoutTree(t,movingAmmo.transform)||InLayoutTree(t,movingAmmoCollider));}
    Vector3 WeaponLayoutOffset(Transform t){
        if(vrWeapons==null||!vrWeapons.Value||weaponFault||interiorRoot==null||carPivot==null||t==null)return Vector3.zero;
        LayoutProfile profile;Vector3 local;
        if(MovingAmmoTree(t))local=Vector3.Lerp(ammoStartOffset,GunOffsetMeters(movingAmmoProfile),Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.035f,.16f,ammoTravel)));
        else if(FindAmmoLayout(t,out profile))local=AmmoOffsetMeters(profile);
        else {var branch=CabinBranch(t);if(branch==null||!weaponLayouts.TryGetValue(branch,out profile))return Vector3.zero;local=GunOffsetMeters(profile);}
        return (carPivot.rotation*anchorLocalRot)*local*Mathf.Clamp(worldScale.Value,.75f,6f);
    }
    // During a grab blend the holder offset into the gun offset as the hand moves away from storage.
    // The existing inverse mapping uses the same offset, leaving the game's own reload checks authoritative.
    void BeginAmmoLayoutDrag(GripTarget target,Vector3 palm,Quaternion anchorRot,float scale){
        EndAmmoLayoutDrag();LayoutProfile profile;
        if(target==null||ammoType==null||!ammoType.IsInstanceOfType(target.item)||!FindAmmoLayout(target.item.transform,out profile)||!EffectiveLayout(profile).ammoEnabled.Value)return;
        movingAmmo=target.item;movingAmmoCollider=target.collider.transform;movingAmmoProfile=profile;
        ammoStartOffset=AmmoOffsetMeters(profile);ammoStartPalm=Quaternion.Inverse(anchorRot)*(palm-exteriorRef.position)/scale;ammoTravel=0f;
    }
    void UpdateAmmoLayoutDrag(Vector3 palm,Quaternion anchorRot,float scale){
        if(movingAmmo==null)return;
        Vector3 local=Quaternion.Inverse(anchorRot)*(palm-exteriorRef.position)/scale;
        ammoTravel=Mathf.Max(ammoTravel,Vector3.Distance(local,ammoStartPalm));
    }
    void EndAmmoLayoutDrag(){movingAmmo=null;movingAmmoCollider=null;movingAmmoProfile=null;ammoTravel=0f;}
    void RevolverLayoutHotkeys(bool ctrl){
        bool v=KeyEdge(0x56),u=KeyEdge(0x55),o=KeyEdge(0x4F),y=KeyEdge(0x59),l=KeyEdge(0x4C),a=KeyEdge(0x41),d=KeyEdge(0x44);
        bool shift=(GetAsyncKeyState(0x10)&0x8000)!=0;
        bool scope=KeyEdge(0x71);
        if(ctrl&&shift&&scope&&!stopRequested){if(holding==null)ToggleSharedLayout();else Logger.LogInfo("VR equipment layout: release Grip before changing profile scope");return;}
        if(!ctrl||stopRequested||!(v||u||o||y||l||(shift&&(a||d))))return;
        if(holding!=null){Logger.LogInfo("VR equipment layout: release Grip before adjusting");return;}
        var profile=EffectiveLayout(activeLayout);if(profile==null||!vrWeapons.Value){Logger.LogInfo("VR equipment layout: no active supported assembly; enable Ctrl+B");return;}
        if(shift){
            if(!ammoLayouts.Values.Any(x=>EffectiveLayout(x)==profile)){Logger.LogInfo("VR ammo layout: no verified holder for "+profile.name);return;}
            if(v)profile.ammoEnabled.Value=!profile.ammoEnabled.Value;
            if(u||o)profile.ammoDown.Value=Mathf.Clamp(profile.ammoDown.Value+(o?.025f:-.025f),-.40f,.40f);
            if(y||l)profile.ammoBack.Value=Mathf.Clamp(profile.ammoBack.Value+(l?.025f:-.025f),-.30f,.40f);
            if(a||d)profile.ammoRight.Value=Mathf.Clamp(profile.ammoRight.Value+(d?.025f:-.025f),-.35f,.35f);
            Config.Save();Logger.LogInfo("VR ammo layout "+profile.name+" enabled="+profile.ammoEnabled.Value+" down(m)="+profile.ammoDown.Value+" back(m)="+profile.ammoBack.Value+" right(m)="+profile.ammoRight.Value);return;
        }
        if(v)profile.enabled.Value=!profile.enabled.Value;
        if(u||o)profile.down.Value=Mathf.Clamp(profile.down.Value+(o?.025f:-.025f),-.20f,.40f);
        if(y||l)profile.back.Value=Mathf.Clamp(profile.back.Value+(l?.025f:-.025f),-.20f,.40f);
        Config.Save();Logger.LogInfo("VR weapon layout "+profile.name+" enabled="+profile.enabled.Value+" down(m)="+profile.down.Value+" back(m)="+profile.back.Value);
    }
    GameObject reticleRoot;
    Mesh reticleMesh;
    Material reticleMaterial;
    bool reticleFault,reticleVisible;
    float nextReticleLog;
    bool weaponFault,weaponArmed,weaponTrigger,weaponDown,weaponValid;
    float weaponSampleTime=-100f;
    Vector3 weaponDirection;
    Behaviour weaponSampleGun;
    Harmony weaponHarmony;
    static Plugin weaponOwner;
    static Behaviour weaponScope;
    Type gunType,ammoType;
    PropertyInfo weaponMuted;
    void BindWeaponConfig(){
        vrWeapons=Config.Bind("Interactions","EnableExperimentalWeapons",true,"Ctrl+B: toggle original gun and reload-part interaction. Offline only.");
        vrReticle=Config.Bind("Interactions","ShowSpatialReticle",true,"Ctrl+T: show the VR direction indicator while the local gun is held in aim mode.");
        reticleMeters=Config.Bind("Interactions","ReticleDistanceMeters",8f,"Visual indicator distance only, not a ballistic range. Depth tested in normal mode.");
        revolverProfile=BindLayout("Revolver","Revolver");
        pumpProfile=BindLayout("Pump","Pump-action");
        automaticProfile=BindLayout("AutomaticGun","Automatic");
        breakProfile=BindLayout("BreakGun","Break-action");
        sawedProfile=BindLayout("SawedOff","Sawed-off");
        sharedLayout=BindLayout("SharedEquipment","All weapons",revolverProfile);
        sharedEquipmentLayout=Config.Bind("Interactions","UseSharedEquipmentLayout",true,"Ctrl+Shift+F2: use common offsets for all weapon families, or preserve separate profiles.");
        Logger.LogInfo("VR equipment profile scope="+(sharedEquipmentLayout.Value?"Shared":"Individual"));
    }
    void WeaponHotkeys(bool ctrl){
        bool b=KeyEdge(0x42),t=KeyEdge(0x54);if(!ctrl||stopRequested)return;
        if(t){vrReticle.Value=!vrReticle.Value;HideSpatialReticle();Config.Save();Logger.LogInfo("VR spatial reticle enabled="+vrReticle.Value);}
        if(!b)return;
        StopVehicleGrip("weapon mode toggle");vrWeapons.Value=!vrWeapons.Value;nextTargetScan=0;Config.Save();
        Logger.LogInfo("VR experimental weapons enabled="+vrWeapons.Value+" fault="+weaponFault);
    }
    void ResetWeaponSample(){HideSpatialReticle();weaponArmed=weaponTrigger=weaponDown=weaponValid=false;weaponSampleTime=-100f;weaponSampleGun=null;}
    void SampleWeapon(bool tracked,bool gripping,bool trigger,Vector3 direction){
        if(!vrWeapons.Value||weaponFault||!tracked||!gripping||holding==null||holding.gun==null||!Flag(holding.gun,"grabbed")||!ownsGrabber){ResetWeaponSample();return;}
        var gun=holding.gun;
        if(weaponSampleGun!=gun){ResetWeaponSample();weaponSampleGun=gun;}
        weaponDirection=direction.normalized;
        var cam=ReadMember(gun,"fpvcamera") as Camera;
        weaponValid=cam!=null&&Vector3.Dot(cam.transform.forward,weaponDirection)>.05f;
        if(!weaponValid){weaponArmed=weaponTrigger=weaponDown=false;return;}
        if(!trigger)weaponArmed=true;
        bool pressed=trigger&&weaponArmed;
        weaponDown=pressed&&!weaponTrigger;weaponTrigger=pressed;weaponSampleTime=Time.realtimeSinceStartup;
        if(weaponDown)Logger.LogInfo("VR weapon trigger edge: "+gun.GetType().Name+" (original game shot rules apply)");
    }
    void ExitWeaponAim(Behaviour gun){
        var m=gun.GetType().GetMethod("ExitAimMode",MemberFlags,null,Type.EmptyTypes,null);
        if(m==null)throw new MissingMethodException(gun.GetType().Name,"ExitAimMode");m.Invoke(gun,null);
    }
    void SetupWeaponHooks(){
        if(weaponHarmony!=null)return;
        var asm=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Assembly-CSharp");
        gunType=asm.GetType("Gun",true);ammoType=asm.GetType("NAmmo",true);
        var input=asm.GetType("GameInput",true);var sf=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        weaponMuted=input.GetProperty("Muted",sf);
        if(weaponMuted==null||weaponMuted.PropertyType!=typeof(bool))throw new MissingMemberException("GameInput.Muted");
        var hand=input.GetMethod("Hand",sf,null,new[]{typeof(int)},null);var down=input.GetMethod("HandDown",sf,null,new[]{typeof(int)},null);var up=input.GetMethod("HandUp",sf,null,new[]{typeof(int)},null);
        var aim=NeedProperty(gunType,"AimScreenPoint").GetGetMethod(true);
        if(hand==null||down==null||up==null||hand.ReturnType!=typeof(bool)||down.ReturnType!=typeof(bool)||up.ReturnType!=typeof(bool)||aim==null||aim.ReturnType!=typeof(Vector2))throw new MissingMemberException("Gun/GameInput methods");
        var updates=asm.GetTypes().Where(t=>gunType.IsAssignableFrom(t)).Select(t=>t.GetMethod("Update",MemberFlags|BindingFlags.DeclaredOnly,null,Type.EmptyTypes,null)).Where(m=>m!=null&&!m.IsAbstract).Distinct().ToArray();
        if(updates.Length==0)throw new MissingMethodException("Gun.Update");
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        weaponHarmony=new Harmony("noivi.halfgripvr.weapons");weaponOwner=this;
        foreach(var m in updates)weaponHarmony.Patch(m,prefix:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponScopeEnter",flags)),finalizer:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponScopeExit",flags)));
        weaponHarmony.Patch(hand,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponHandPostfix",flags)));
        weaponHarmony.Patch(down,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponDownPostfix",flags)));
        weaponHarmony.Patch(up,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponUpPostfix",flags)));
        weaponHarmony.Patch(aim,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("WeaponAimPostfix",flags)));
        Logger.LogInfo("VR experimental weapons hooks installed; scoped gun Update methods="+updates.Length);
    }
    void ScanWeaponTargets(){
        try{
            SetupWeaponHooks();
            // Only the local player's original weapon objects. No enemies, arbitrary grabbables or global input emulation.
            Transform player=interiorRoot.parent;if(player==null||PathOf(player)!="ACTORS/Player")return;
            var guns=player.GetComponentsInChildren(gunType,false).OfType<Behaviour>().Where(IsActive).ToArray();
            ClearWeaponLayouts();
            foreach(var b in guns){
                string n=b.GetType().Name;var body=ReadMember(b,"body") as Behaviour;
                if(body==null||CabinBranch(body.transform)==null)continue;
                AddGripTargetItem(b,body,false,false,b,n+" body");
                foreach(string part in new[]{"pump","slide","breakHinge"})AddGripTargetItem(b,ReadMember(b,part) as Behaviour,false,false,null,n+" "+part);
                var branch=CabinBranch(body.transform);
                // Never move a broad mixed module hierarchy. Only a dedicated assembly with one active gun.
                if(branch!=null&&branch.name.EndsWith("Assembly",StringComparison.OrdinalIgnoreCase)&&guns.Count(g=>{var gb=ReadMember(g,"body") as Behaviour;return gb!=null&&CabinBranch(gb.transform)==branch;})==1){
                    var profile=ProfileFor(b);weaponLayouts[branch]=profile;if(activeLayout==null)activeLayout=profile;
                    string key="layout "+n+" "+PathOf(branch);if(reportedTargets.Add(key))Logger.LogInfo("VR weapon "+key);
                    // Verified separate storage branch: never include the gun or its reload insertion points.
                    foreach(var holder in branch.GetComponentsInChildren<Transform>(true)){
                        if(holder==branch||InLayoutTree(body.transform,holder)||InLayoutTree(holder,body.transform))continue;
                        // Storage names differ per family; Unity appends numbered clone suffixes.
                        // Only accept a dedicated holder outside the gun body. Do not shift insertion points.
                        string holderName=holder.name;
                        int suffix=holderName.IndexOf(" (");if(suffix>=0)holderName=holderName.Substring(0,suffix);
                        bool named=string.Equals(holderName,"MagazineHolder",StringComparison.OrdinalIgnoreCase)||string.Equals(holderName,"ShellHolder",StringComparison.OrdinalIgnoreCase)||string.Equals(holderName,"AmmoHolder",StringComparison.OrdinalIgnoreCase)||string.Equals(holderName,"BulletHolder",StringComparison.OrdinalIgnoreCase);
                        if(!named)continue;
                        if(ammoLayouts.Keys.Any(root=>InLayoutTree(holder,root)))continue;
                        ammoLayouts[holder]=profile;
                        string ammoKey="ammo holder "+n+" "+PathOf(holder);if(reportedTargets.Add(ammoKey))Logger.LogInfo("VR "+ammoKey+" ammo components="+holder.GetComponentsInChildren(ammoType,true).Length);
                    }
                }
            }
            // All concrete NAmmo subclasses, including NShell and NShellClip; original load events stay authoritative.
            foreach(var b in interiorRoot.GetComponentsInChildren(ammoType,false).OfType<Behaviour>())AddGripTargetItem(b,b,false,false,null,b.GetType().Name);
        }catch(Exception e){weaponFault=true;ResetWeaponSample();Logger.LogWarning("VR experimental weapon discovery disabled: "+e);}
    }
    bool OwnsWeapon(Behaviour gun){return active&&!failed&&!stopRequested&&!stopComplete&&vrWeapons.Value&&!weaponFault&&ownsGrabber&&holding!=null&&holding.gun==gun&&gun!=null;}
    bool WeaponInputAllowed(){return weaponScope!=null&&OwnsWeapon(weaponScope)&&weaponSampleGun==weaponScope&&weaponValid&&wasCentered&&xrKeyboardFocused&&Time.timeScale>0f&&Time.realtimeSinceStartup-weaponSampleTime<.15f&&!(bool)weaponMuted.GetValue(null,null);}
    static void WeaponScopeEnter(object __instance,out Behaviour __state){
        __state=weaponScope;weaponScope=null;var p=weaponOwner;var gun=__instance as Behaviour;if(p!=null&&p.OwnsWeapon(gun))weaponScope=gun;
    }
    static Exception WeaponScopeExit(Exception __exception,Behaviour __state){weaponScope=__state;return __exception;}
    static void WeaponHandPostfix(int __0,ref bool __result){var p=weaponOwner;if(p==null||weaponScope==null)return;if(__0==0)__result=p.WeaponInputAllowed();else if(__0==1)__result=p.WeaponInputAllowed()&&p.weaponTrigger;}
    static void WeaponDownPostfix(int __0,ref bool __result){var p=weaponOwner;if(p==null||weaponScope==null)return;if(__0==0)__result=false;else if(__0==1)__result=p.WeaponInputAllowed()&&p.weaponDown;}
    static void WeaponUpPostfix(int __0,ref bool __result){if(weaponScope!=null&&(__0==0||__0==1))__result=false;}
    static void WeaponAimPostfix(object __instance,ref Vector2 __result){
        var p=weaponOwner;var gun=__instance as Behaviour;if(p==null||weaponScope!=gun||!p.WeaponInputAllowed())return;
        Camera cam;Vector2 screen;
        if(p.TryWeaponScreenPoint(gun,out cam,out screen))__result=screen;
    }
    // Shared projection: same original screen-space point for the existing game adapter and visual marker.
    bool TryWeaponScreenPoint(Behaviour gun,out Camera cam,out Vector2 screen){
        cam=ReadMember(gun,"fpvcamera") as Camera;screen=Vector2.zero;if(cam==null)return false;
        var pt=cam.WorldToScreenPoint(cam.transform.position+weaponDirection*100f);
        if(pt.z<=0f||!Finite(pt.x)||!Finite(pt.y))return false;
        screen=new Vector2(pt.x,pt.y);return true;
    }
    void HideSpatialReticle(){
        if(reticleRoot!=null&&reticleRoot.activeSelf)reticleRoot.SetActive(false);
        reticleVisible=false;
    }
    void DisposeSpatialReticle(){
        HideSpatialReticle();if(reticleRoot!=null)Destroy(reticleRoot);if(reticleMesh!=null)Destroy(reticleMesh);if(reticleMaterial!=null)Destroy(reticleMaterial);
        reticleRoot=null;reticleMesh=null;reticleMaterial=null;
    }
    void EnsureSpatialReticle(){
        if(reticleMesh==null){
            // Four separated strokes and a small center mark. Double-sided triangles, no colliders.
            var v=new System.Collections.Generic.List<Vector3>();var tris=new System.Collections.Generic.List<int>();
            var colors=new System.Collections.Generic.List<Color>();
            AddReticleQuad(v,tris,colors,-1f,-.09f,-.28f,.09f);
            AddReticleQuad(v,tris,colors,.28f,-.09f,1f,.09f);
            AddReticleQuad(v,tris,colors,-.09f,-1f,.09f,-.28f);
            AddReticleQuad(v,tris,colors,-.09f,.28f,.09f,1f);
            AddReticleQuad(v,tris,colors,-.055f,-.055f,.055f,.055f);
            reticleMesh=new Mesh();reticleMesh.name="HGVR spatial reticle mesh";reticleMesh.vertices=v.ToArray();reticleMesh.triangles=tris.ToArray();reticleMesh.colors=colors.ToArray();reticleMesh.RecalculateNormals();reticleMesh.RecalculateBounds();
        }
        if(reticleMaterial==null){
            var shader=Shader.Find("Universal Render Pipeline/Unlit");if(shader==null||!shader.isSupported)shader=Shader.Find("Sprites/Default");
            if(shader==null||!shader.isSupported)throw new Exception("No supported spatial reticle shader");
            reticleMaterial=new Material(shader);reticleMaterial.name="HGVR spatial reticle";
            var tint=new Color(.2f,1f,.78f,1f);if(reticleMaterial.HasProperty("_BaseColor"))reticleMaterial.SetColor("_BaseColor",tint);if(reticleMaterial.HasProperty("_Color"))reticleMaterial.SetColor("_Color",tint);
        }
        if(reticleRoot==null){
            reticleRoot=new GameObject("HGVR_SpatialReticle");reticleRoot.layer=proxyLayer;reticleRoot.transform.SetParent(proxyRoot.transform,false);reticleRoot.SetActive(false);
            reticleRoot.AddComponent<MeshFilter>().sharedMesh=reticleMesh;var r=reticleRoot.AddComponent<MeshRenderer>();r.sharedMaterial=reticleMaterial;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
        }
    }
    static void AddReticleQuad(System.Collections.Generic.List<Vector3> v,System.Collections.Generic.List<int> tris,System.Collections.Generic.List<Color> colors,float x0,float y0,float x1,float y1){
        int i=v.Count;v.Add(new Vector3(x0,y0,0));v.Add(new Vector3(x1,y0,0));v.Add(new Vector3(x1,y1,0));v.Add(new Vector3(x0,y1,0));
        tris.AddRange(new[]{i,i+2,i+1,i,i+3,i+2,i,i+1,i+2,i,i+2,i+3});for(int k=0;k<4;k++)colors.Add(Color.white);
    }
    void UpdateSpatialReticle(){
        // Visual only. No change to gun pose, shot origin, reload, recoil or game raycast.
        if(reticleFault||!vrReticle.Value||!proxyReady||proxyRoot==null||!wasCentered||!xrKeyboardFocused||!weaponValid||weaponSampleGun==null||!OwnsWeapon(weaponSampleGun)||Time.timeScale<=0f||Time.realtimeSinceStartup-weaponSampleTime>=.15f){HideSpatialReticle();return;}
        try{
            Camera cam;Vector2 screen;if(!TryWeaponScreenPoint(weaponSampleGun,out cam,out screen)){HideSpatialReticle();return;}
            var ray=cam.ScreenPointToRay(new Vector3(screen.x,screen.y,0));
            var distance=Mathf.Clamp(reticleMeters.Value,2f,30f)*Mathf.Clamp(worldScale.Value,.75f,6f);
            var point=ray.GetPoint(distance);if(!Finite(point.x)||!Finite(point.y)||!Finite(point.z)){HideSpatialReticle();return;}
            EnsureSpatialReticle();
            reticleRoot.transform.SetPositionAndRotation(point,Quaternion.LookRotation(ray.direction,cam.transform.up));
            reticleRoot.transform.localScale=Vector3.one*(distance*.008f);reticleRoot.SetActive(true);
            // Hide only the copied legacy crosshair, never the original GameObject or aim model.
            var cross=ReadMember(weaponSampleGun,"crosshair") as GameObject;
            foreach(var q in proxies.Values){if(q.original==null||q.copy==null)continue;var t=q.original.transform;
                if((cross!=null&&(t==cross.transform||t.IsChildOf(cross.transform)))||string.Equals(t.name,"Crosshair",StringComparison.OrdinalIgnoreCase))q.copy.enabled=false;
            }
            if(!reticleVisible||Time.unscaledTime>=nextReticleLog){nextReticleLog=Time.unscaledTime+2f;Logger.LogInfo("VR spatial reticle gun="+weaponSampleGun.GetType().Name+" screen="+screen+" direction="+ray.direction+" point="+point);}
            reticleVisible=true;
        }catch(Exception e){reticleFault=true;HideSpatialReticle();Logger.LogWarning("VR spatial reticle disabled; original interactions unchanged: "+e);}
    }
}}
