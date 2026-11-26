using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace HalfGripVR {
public sealed partial class Plugin {
    sealed class DeviceSlot {
        public ConfigEntry<float> up, closer, right;
        public string label;
    }
    DeviceSlot[] deviceSlots;
    ConfigEntry<bool> deviceLayout, inverterWrist;
    ConfigEntry<float> deviceReach;
    int settingsDeviceSlot;
    readonly Dictionary<Transform,int> deviceBranches=new Dictionary<Transform,int>();
    Vector3 inverterGripAxis;
    Vector2 inverterStartArm;
    bool inverterTwistValid;
    void BindDeviceConfig(){
        droneStick=Config.Bind("Devices","DroneStickSteering",true,"Analog horizontal stick when original third-person mode is active.");
        droneChase=Config.Bind("Devices","DroneChaseCamera",true,"Use a car-relative VR chase camera instead of the original outside transform.");
        droneDistance=Config.Bind("Devices","DroneDistanceMeters",4f,"Chase distance behind the car in perceived meters.");
        droneHeight=Config.Bind("Devices","DroneHeightMeters",2.5f,"Chase height above the car pivot in perceived meters.");
        deviceLayout=Config.Bind("Devices","EnableSlotLayout",true,"VR-only positions for installed accessory slots; does not move original transforms.");
        deviceReach=Config.Bind("Devices","ReachMetersDevices",.18f,"Independent accessory reach in real meters.");
        inverterWrist=Config.Bind("Devices","InverterWristTwist",true,"Rotate the original inverter hinge using controller twist as well as positional motion.");
        deviceSlots=new DeviceSlot[2];
        for(int i=0;i<deviceSlots.Length;i++){
            string n="Slot"+(i+1);
            deviceSlots[i]=new DeviceSlot{label=n,up=Config.Bind("Devices",n+"UpMeters",.08f,"Accessory offset, positive up."),closer=Config.Bind("Devices",n+"CloserMeters",.10f,"Accessory offset, positive toward driver."),right=Config.Bind("Devices",n+"RightMeters",0f,"Accessory offset, positive right.")};
        }
    }
    int SlotIndex(Transform t){
        for(var node=t;node!=null&&node!=interiorRoot;node=node.parent){
            if(node.parent!=interiorRoot)continue;
            if(node.name=="SLOT1")return 0;if(node.name=="SLOT2")return 1;
        }
        return -1;
    }
    Transform ModuleBranch(Transform t){
        for(var node=t;node!=null&&node!=interiorRoot;node=node.parent){
            if(node.parent!=null&&node.parent.parent==interiorRoot&&SlotIndex(node)>=0)return node;
        }
        return null;
    }
    static bool IsWeaponFamily(Type t){for(;t!=null;t=t.BaseType)if(t.Name=="Gun"||t.Name=="NAmmo")return true;return false;}
    void ScanDeviceTargets(){
        deviceBranches.Clear();foreach(var slot in deviceSlots)slot.label="Empty";
        if(!extraEquipment.Value)return;
        // Scope automatic discovery to accessory slots only. Original Grabbable, collider,
        // readiness, frozen and release conditions still apply. Never discover guns here.
        foreach(var item in interiorRoot.GetComponentsInChildren(grabbableType,false).OfType<Behaviour>()){
            if(!IsActive(item)||SlotIndex(item.transform)<0)continue;
            if((ammoType!=null&&ammoType.IsInstanceOfType(item))||gripTargets.Any(x=>x.item==item)||item.GetComponentsInParent<Behaviour>(true).Any(b=>b!=null&&IsWeaponFamily(b.GetType())))continue;
            var branch=ModuleBranch(item.transform);if(branch==null)continue;
            if(gripTargets.Any(x=>x.weapon&&InLayoutTree(x.item.transform,branch)))continue;
            AddExtra(item,item,item.GetType().Name+" (slot)");
        }
        ScanDroneDevice();
        foreach(var t in clickTargets){
            int i=SlotIndex(t.item.transform);var root=ModuleBranch(t.item.transform);
            if(i<0||root==null||!InLayoutTree(t.collider.transform,root))continue;
            deviceBranches[root]=i;if(deviceSlots[i].label=="Empty")deviceSlots[i].label=root.name;
        }
        // Inventory the concrete installed branches even when they have no standard interaction.
        for(int i=0;i<2;i++){
            var slot=interiorRoot.Find("SLOT"+(i+1));if(slot==null)continue;
            foreach(Transform branch in slot){
                if(branch==null||!branch.gameObject.activeInHierarchy)continue;
                string key="accessory audit "+PathOf(branch);if(!reportedTargets.Add(key))continue;
                var active=branch.GetComponentsInChildren<Behaviour>(false).Where(IsActive).Select(x=>x.GetType().Name).Distinct().ToArray();
                bool mapped=deviceBranches.ContainsKey(branch)||gripTargets.Any(x=>InLayoutTree(x.item.transform,branch));
                Logger.LogInfo("VR "+key+" mapped="+mapped+" components="+string.Join(",",active));
            }
        }
        foreach(var t in gripTargets){
            if(!t.extra)continue;int i=SlotIndex(t.item.transform);if(i<0)continue;
            var root=ModuleBranch(t.item.transform);if(root==null||!InLayoutTree(t.collider.transform,root))continue;
            deviceBranches[root]=i;
            deviceSlots[i].label=root.name.StartsWith("SLomo",StringComparison.OrdinalIgnoreCase)?"Slow motion":root.name.StartsWith("Inverter",StringComparison.OrdinalIgnoreCase)?"Time inverter":root.name;
            string key="device slot "+(i+1)+" "+PathOf(root);if(reportedTargets.Add(key))Logger.LogInfo("VR "+key+" collider="+PathOf(t.collider.transform)+" canGrab="+Flag(t.item,"canBeGrabbed")+" planeReady="+Flag(t.item,"planeReady")+" frozen="+Flag(t.item,"frozen"));
        }
    }
    Vector3 DeviceLayoutOffset(Transform t){
        if(deviceLayout==null||!deviceLayout.Value||extraEquipment==null||!extraEquipment.Value||interiorRoot==null||carPivot==null||t==null)return Vector3.zero;
        int idx;var root=ModuleBranch(t);if(root==null||!deviceBranches.TryGetValue(root,out idx))return Vector3.zero;
        var p=deviceSlots[idx];if(!Finite(p.right.Value)||!Finite(p.up.Value)||!Finite(p.closer.Value))return Vector3.zero;
        var local=new Vector3(Mathf.Clamp(p.right.Value,-.35f,.35f),Mathf.Clamp(p.up.Value,-.30f,.30f),-Mathf.Clamp(p.closer.Value,-.30f,.40f));
        return (carPivot.rotation*anchorLocalRot)*local*Mathf.Clamp(worldScale.Value,.75f,6f);
    }
    Vector3 InteractionLayoutOffset(Transform t){return WeaponLayoutOffset(t)+DeviceLayoutOffset(t);}
    void ClearDeviceLayouts(){droneDevice=null;deviceBranches.Clear();inverterTwistValid=false;if(deviceSlots!=null)foreach(var p in deviceSlots)p.label="Empty";settingsDirty=true;}
    bool IsInverter(GripTarget t){return t!=null&&t.extra&&t.item!=null&&t.item.GetType().Name=="NInverter";}
    Vector2 WristOnPlane(Behaviour item,Vector3 palm,Quaternion wrist,Vector3 axis,Matrix4x4 inverse){
        Vector3 offset=InteractionLayoutOffset(item.transform);var a=OnPlane(item,inverse.MultiplyPoint3x4(palm-offset));
        return OnPlane(item,inverse.MultiplyPoint3x4(palm-offset+wrist*axis))-a;
    }
    void BeginInverterTwist(GripTarget t,Vector3 palm,Quaternion wrist,Matrix4x4 inverse){
        inverterTwistValid=false;if(!IsInverter(t)||!inverterWrist.Value)return;
        try{
            var a=ReadMember(t.item,"anchor");if(!(a is Vector2))return;
            inverterStartArm=startPlane-(Vector2)a;if(inverterStartArm.sqrMagnitude<.0001f)return;
            float best=0;foreach(var axis in new[]{Vector3.right,Vector3.up,Vector3.forward}){
                var v=WristOnPlane(t.item,palm,wrist,axis,inverse);if(v.sqrMagnitude>best){best=v.sqrMagnitude;inverterGripAxis=axis;}}
            var start=WristOnPlane(t.item,palm,wrist,inverterGripAxis,inverse);
            if(start.sqrMagnitude<.0001f)return;
            inverterWristStart=start;inverterTwistValid=true;Logger.LogInfo("VR inverter wrist twist armed; arm="+inverterStartArm+" axis="+inverterGripAxis);
        }catch(Exception e){Logger.LogWarning("VR inverter wrist setup skipped: "+e.Message);}
    }
    Vector2 inverterWristStart;
    Vector2 ApplyInverterTwist(GripTarget t,Vector2 point,Vector3 palm,Quaternion wrist,Matrix4x4 inverse){
        if(!inverterTwistValid||!inverterWrist.Value||!IsInverter(t))return point;
        try {
        var v=WristOnPlane(t.item,palm,wrist,inverterGripAxis,inverse);if(v.sqrMagnitude<.0001f)return point;
        float angle=Vector2.SignedAngle(inverterWristStart,v)*Mathf.Deg2Rad;
        var rotated=new Vector2(inverterStartArm.x*Mathf.Cos(angle)-inverterStartArm.y*Mathf.Sin(angle),inverterStartArm.x*Mathf.Sin(angle)+inverterStartArm.y*Mathf.Cos(angle));
        // Avoid counting the same rotation twice when hand position and wrist both move.
        float positional=Vector2.SignedAngle(inverterStartArm,inverterStartArm+point-startPlane);
        if(Mathf.Abs(positional)>=Mathf.Abs(angle*Mathf.Rad2Deg))return point;
        return startPlane+rotated-inverterStartArm;
        }catch(Exception e){inverterTwistValid=false;Logger.LogWarning("VR inverter wrist fallback to position: "+e.Message);return point;}
    }
    float nextDeviceViewLog; string lastDeviceView="";
    void LogDeviceView(){
        if(Time.unscaledTime<nextDeviceViewLog)return;nextDeviceViewLog=Time.unscaledTime+.5f;
        if(!UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("SCENE_TRACK_",StringComparison.Ordinal)){lastDeviceView="";return;}
        try{
            var cam=Camera.allCameras.FirstOrDefault(c=>c!=null&&c.isActiveAndEnabled&&c.name=="OutsideCamera"&&PathOf(c.transform).StartsWith("ACTORS/Player/PlayerModel/",StringComparison.Ordinal));
            var state=cam==null?"cockpit / no active outside camera":"active outside camera "+PathOf(cam.transform);
            if(state!=lastDeviceView){lastDeviceView=state;Logger.LogInfo("VR device view diagnostic: "+state);}
        }catch(Exception e){Logger.LogWarning("VR device view diagnostic skipped: "+e.Message);}
    }
    void SettingsDevicePage(){
        var slot=deviceSlots[settingsDeviceSlot];
        SettingsChoice(0,"Accessory slot",settingsDeviceSlot==0?"Slot 1":"Slot 2",()=>settingsDeviceSlot=(settingsDeviceSlot+1)%deviceSlots.Length);
        SettingsLabel(1,Localize("Installed: ")+Localize(slot.label));
        SettingsToggle(2,"Accessory positions",deviceLayout);
        SettingsNumber(3,"Accessory up",slot.up,.025f,-.30f,.30f,100," cm");
        SettingsNumber(4,"Accessory closer",slot.closer,.025f,-.30f,.40f,100," cm");
        SettingsNumber(5,"Accessory right",slot.right,.025f,-.35f,.35f,100," cm");
        SettingsNumber(6,"Accessory reach",deviceReach,.01f,.05f,.30f,100," cm");
        SettingsToggle(7,"Inverter wrist twist",inverterWrist);
    }
    ConfigEntry<bool> droneStick, droneChase;
    ConfigEntry<float> droneDistance, droneHeight;
    float nextDronePoseLog;
    void SettingsDroneCameraPage(){
        SettingsChoice(0,"Drone camera settings","BACK",()=>settingsPage=0);
        SettingsToggle(1,"VR chase camera",droneChase);
        SettingsNumber(2,"Drone distance",droneDistance,.25f,2f,8f,1," m");
        SettingsNumber(3,"Drone height",droneHeight,.25f,1f,5f,1," m");
        SettingsChoice(4,"Drone camera preset","RESTORE",()=>{droneChase.Value=true;droneDistance.Value=4f;droneHeight.Value=2.5f;});
    }
    Behaviour droneDevice, droneSwitch;
    bool droneButtonArmed;
    float droneNextScan, droneLastToggle=-100f;
    readonly float[] droneHands=new float[20];
    void ResetDroneView(){droneDevice=null;droneSwitch=null;droneButtonArmed=false;droneNextScan=0;droneLastToggle=-100f;nextDronePoseLog=0;}
    Behaviour LocalCameraSwitch(){
        if(droneSwitch!=null&&(ReadMember(droneSwitch,"mainCamera") as Camera)==source)return droneSwitch;
        droneSwitch=null;
        if(source==null)return null;
        for(var t=source.transform;t!=null;t=t.parent){
            foreach(var b in t.GetComponents<Behaviour>())if(b!=null&&b.GetType().Name=="CameraSwitch"&&(ReadMember(b,"mainCamera") as Camera)==source){droneSwitch=b;return b;}
        }
        return null;
    }
    Camera DroneOutsideCamera(){
        var sw=LocalCameraSwitch();if(sw==null||!Flag(sw,"Outside"))return null;
        var cam=ReadMember(sw,"outsideCamera") as Camera;return cam!=null&&cam.isActiveAndEnabled?cam:null;
    }
    void ScanDroneDevice(){
        droneDevice=null;if(interiorRoot==null||!extraEquipment.Value)return;
        foreach(var b in interiorRoot.GetComponentsInChildren<Behaviour>(false)){
            if(!IsActive(b)||b.GetType().Name!="Drone")continue;
            var branch=ModuleBranch(b.transform);int idx=SlotIndex(b.transform);if(branch==null||idx<0)continue;
            droneDevice=b;deviceBranches[branch]=idx;deviceSlots[idx].label="Drone";
            if(reportedTargets.Add("drone "+PathOf(branch)))Logger.LogInfo("VR drone device (non-Grabbable) "+PathOf(branch));break;
        }
    }
    bool DroneAllowed(){
        var sw=LocalCameraSwitch();if(sw==null)return false;
        var type=sw.GetType().Assembly.GetType("ThirdPerson",false);if(type==null)return false;
        var prop=type.GetProperty("Allowed",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
        return prop!=null&&object.Equals(prop.GetValue(null,null),true);
    }
    bool ToggleDrone(string reason){
        try{
            var sw=LocalCameraSwitch();if(sw==null||!xrKeyboardFocused||Time.timeScale<=0f||IsRacePaused()||Time.unscaledTime-droneLastToggle<.35f)return false;
            bool outside=Flag(sw,"Outside");if(!outside&&!DroneAllowed()){if(IsActive(droneDevice))Logger.LogInfo("VR drone: original ThirdPerson.Allowed is false");return false;}
            if(!outside&&(!extraEquipment.Value||!IsActive(droneDevice)))return false;
            var m=sw.GetType().GetMethod("Toggle",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic,null,Type.EmptyTypes,null);if(m==null)return false;
            StopVehicleGrip("drone view");if(holding!=null)return false;
            ResetPedals();m.Invoke(sw,null);droneLastToggle=Time.unscaledTime;droneButtonArmed=false;nextDronePoseLog=0;
            Logger.LogInfo("VR drone toggled via "+reason+" outside="+Flag(sw,"Outside"));return true;
        }catch(Exception e){Logger.LogWarning("VR drone toggle failed: "+e.Message);return false;}
    }
    bool TryDroneGrab(Vector3 palm,Matrix4x4 map,float scale,float nearestOther){
        if(!IsActive(droneDevice)||!extraEquipment.Value)return false;
        var sprite=droneDevice.GetComponent<SpriteRenderer>();if(sprite==null)sprite=droneDevice.GetComponentInChildren<SpriteRenderer>();
        var point=map.MultiplyPoint3x4(sprite==null?droneDevice.transform.position:sprite.bounds.center)+DeviceLayoutOffset(droneDevice.transform);
        float dist=Vector3.Distance(point,palm)/Mathf.Max(.01f,scale);
        if(dist>Mathf.Clamp(deviceReach.Value,.05f,.30f)||dist>=nearestOther)return false;
        if(!ToggleDrone("physical grip"))return false;
        PulseHaptic(leftHanded.Value?0:1,.45f,65);return true;
    }
    void SampleDroneButton(){
        // Secondary trigger alone toggles the purchased device. Grip+trigger remains recenter.
        try{
            if(Time.unscaledTime>=droneNextScan&&interiorRoot!=null&&DroneOutsideCamera()==null){droneNextScan=Time.unscaledTime+1f;ScanDroneDevice();}
            int hand=leftHanded.Value?1:0,p=hand*10;
            if(HG_GetHands(droneHands,20)!=1||droneHands[p]<.5f||droneHands[p+8]>.25f){droneButtonArmed=false;return;}
            float trigger=droneHands[p+9];if(trigger<.25f){droneButtonArmed=true;return;}
            if(trigger>.75f&&droneButtonArmed){droneButtonArmed=false;ToggleDrone("secondary trigger");}
        }catch(Exception e){droneButtonArmed=false;Logger.LogWarning("VR drone button: "+e.Message);}
    }
    void RenderDroneView(Camera outside,Quaternion inv){
        HideTrackedHands();ResetWeaponSample();if(proxyRoot!=null)proxyRoot.SetActive(false);UpdatePedals();frameUsesOverlay=false;
        // The original outside transform is a flat-game camera, not a VR anchor.
        // Use the already verified cockpit forward axis, projected onto the horizon.
        // No edits to original scene objects or camera; original culling and permissions remain.
        Vector3 anchorPos=outside.transform.position;
        Quaternion anchorRot=outside.transform.rotation;
        float scale=Mathf.Clamp(worldScale.Value,.75f,6f);
        if(droneChase.Value&&carPivot!=null){
            Vector3 forward=Vector3.ProjectOnPlane((carPivot.rotation*anchorLocalRot)*Vector3.forward,Vector3.up);
            if(forward.sqrMagnitude<.0001f)forward=Vector3.ProjectOnPlane(carPivot.forward,Vector3.up);
            if(forward.sqrMagnitude<.0001f)forward=Vector3.forward;
            forward.Normalize();
            Vector3 origin=carPivot.position;
            float distance=Mathf.Clamp(droneDistance.Value,2f,8f)*scale;
            float height=Mathf.Clamp(droneHeight.Value,1f,5f)*scale;
            anchorPos=origin-forward*distance+Vector3.up*height;
            Vector3 look=origin+Vector3.up*(.65f*scale)+forward*(.5f*scale);
            anchorRot=Quaternion.LookRotation(look-anchorPos,Vector3.up);
        }
        for(int i=0;i<2;i++){
            cameraStacks[i].Remove(overlays[i]);overlays[i].enabled=false;
            ConfigureEye(eyes[i],outside,targets[i],i*11,inv,worldScale.Value,false,i,anchorPos,anchorRot,true);
        }
        if(Time.unscaledTime>=nextDronePoseLog){
            nextDronePoseLog=Time.unscaledTime+3f;
            Logger.LogInfo("VR drone pose chase="+droneChase.Value+" car="+(carPivot==null?"none":carPivot.position.ToString())+" original="+outside.transform.position+" anchor="+anchorPos+" rot="+anchorRot.eulerAngles+" eyeL="+eyes[0].transform.position+" eyeR="+eyes[1].transform.position+" distance="+droneDistance.Value+" height="+droneHeight.Value);
        }
    }

}
}
