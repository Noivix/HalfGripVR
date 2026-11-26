using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> vehicleGrip, extraEquipment;
    ConfigEntry<float> weaponReach;
    readonly HashSet<string> reportedTargets=new HashSet<string>();
    int lastTargetCount=-1;
    ConfigEntry<float> gripReach, handYaw, handRoll;
    static Plugin interactionOwner;
    Harmony interactionHarmony;
    Type grabberType, grabbableType, colliderType, clickableType;
    MethodInfo clickMethod, clickableRightMethod, grabRightMethod;
    sealed class ClickTarget {public Behaviour item,collider;}
    readonly List<ClickTarget> clickTargets=new List<ClickTarget>();
    bool accessoryTriggerArmed;

    MethodInfo grabMethod, moveMethod, releaseMethod, planeMethod, worldMethod, gripWorldMethod, colliderPlane, colliderWorld, colliderGrip, colliderBorder;
    PropertyInfo heldProperty, hoveredProperty, hoverPointProperty, grabbedProperty;
    FieldInfo rawHandField;
    Behaviour vrGrabber;
    bool ownsGrabber, interactionFault, gripArmed;
    int owningHand=-1;
    GripTarget holding;
    Vector2 startPlane, startHandPlane;
    Vector3 startHandCar;
    float shiftUnitsX, shiftUnitsY, shiftSignX, shiftSignY;
    bool shiftLongitudinal;
    float nextTargetScan, nextGripTrace;
    readonly List<GripTarget> gripTargets=new List<GripTarget>();
    sealed class GripTarget {public Behaviour item, collider, owner;public bool wheel,shifter,weapon,extra;public Behaviour gun;public string label;}
    const BindingFlags MemberFlags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    void BindInteractionConfig(){
        handYaw=Config.Bind("Hands","GripYawDegrees",0f,"Ctrl+7/8: wrist yaw in 5 degree steps.");
        handRoll=Config.Bind("Hands","GripRollDegrees",0f,"Ctrl+9/0: wrist roll in 5 degree steps.");
        vehicleGrip=Config.Bind("Interactions","EnableVehicleGrip",true,"Ctrl+G: physical wheel / H shifter interactions; only dominant hand.");
        gripReach=Config.Bind("Interactions","ReachMeters",.09f,"Ctrl+J/K: physical vehicle reach radius in meters.");
        weaponReach=Config.Bind("Interactions","WeaponReachMeters",.20f,"Ctrl+Shift+J/K: separate weapon and ammo reach in meters.");
        extraEquipment=Config.Bind("Interactions","EnableExtraEquipment",true,"Ctrl+E: additional installed vehicle controls.");
    }
    void InteractionHotkeys(bool ctrl){
        bool a=KeyEdge(0x37),b=KeyEdge(0x38),c=KeyEdge(0x39),d=KeyEdge(0x30),g=KeyEdge(0x47),j=KeyEdge(0x4A),k=KeyEdge(0x4B),e=KeyEdge(0x45);
        if(!ctrl||stopRequested)return;
        if(a||b)ActiveYaw().Value=Mathf.Repeat(ActiveYaw().Value+(a?-WristStep():WristStep())+180f,360f)-180f;
        if(c||d)ActiveRoll().Value=Mathf.Repeat(ActiveRoll().Value+(c?-WristStep():WristStep())+180f,360f)-180f;
        if(g){vehicleGrip.Value=!vehicleGrip.Value;StopVehicleGrip("toggle");Logger.LogInfo("VR vehicle interaction enabled="+vehicleGrip.Value);}
        if(j||k){if((GetAsyncKeyState(0x10)&0x8000)!=0)weaponReach.Value=Mathf.Clamp(weaponReach.Value+(j?-.01f:.01f),.05f,.30f);else gripReach.Value=Mathf.Clamp(gripReach.Value+(j?-.01f:.01f),.03f,.20f);}
        if(e){StopVehicleGrip("equipment mode toggle");extraEquipment.Value=!extraEquipment.Value;nextTargetScan=0;Config.Save();Logger.LogInfo("VR extra equipment enabled="+extraEquipment.Value);}
        if(a||b||c||d||j||k)StopVehicleGrip("wrist / reach adjustment");
        if(a||b||c||d||g||j||k){Config.Save();Logger.LogInfo("VR wrist pitch/yaw/roll="+ActivePitch().Value+"/"+ActiveYaw().Value+"/"+ActiveRoll().Value+" aim="+useAimDirection.Value+" reach="+gripReach.Value+" weaponReach="+weaponReach.Value);}
    }
    static bool MouseGrabberPrefix(object __instance){var p=interactionOwner;return p==null||!p.ownsGrabber||!ReferenceEquals(__instance,p.vrGrabber);}
    static MethodInfo NeedMethod(Type t,string n,params Type[] args){var m=t.GetMethod(n,MemberFlags,null,args,null);if(m==null)throw new MissingMethodException(t.Name,n);return m;}
    static PropertyInfo NeedProperty(Type t,string n){var p=t.GetProperty(n,MemberFlags);if(p==null)throw new MissingMemberException(t.Name,n);return p;}
    static FieldInfo NeedField(Type t,string n){var f=t.GetField(n,MemberFlags);if(f==null)throw new MissingFieldException(t.Name,n);return f;}
    void SetupInteractionHooks(){
        if(interactionHarmony!=null)return;
        var asm=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Assembly-CSharp");
        grabberType=asm.GetType("Grabber",true);grabbableType=asm.GetType("Grabbable",true);colliderType=asm.GetType("InteriorCollider",true);
        grabMethod=NeedMethod(grabbableType,"Grab",typeof(Vector2));moveMethod=NeedMethod(grabbableType,"UpdateGrab",typeof(Vector2));releaseMethod=NeedMethod(grabbableType,"Release");
        planeMethod=NeedMethod(grabbableType,"WorldToPlane",typeof(Vector3));worldMethod=NeedMethod(grabbableType,"PlaneToWorld",typeof(Vector2));gripWorldMethod=NeedMethod(grabbableType,"GripWorldPoint");
        colliderPlane=NeedMethod(colliderType,"WorldToPlane",typeof(Vector3));colliderWorld=NeedMethod(colliderType,"PlaneToWorld",typeof(Vector2));colliderGrip=NeedMethod(colliderType,"GetGripPoint",typeof(Vector2));colliderBorder=NeedMethod(colliderType,"ClosestPointOnBorder",typeof(Vector2));
        heldProperty=NeedProperty(grabberType,"Held");hoveredProperty=NeedProperty(grabberType,"Hovered");hoverPointProperty=NeedProperty(grabberType,"HoverPlanePoint");grabbedProperty=NeedProperty(grabbableType,"IsGrabbed");rawHandField=NeedField(grabberType,"rawHandPlanePoint");
        clickableType=asm.GetType("Clickable",false);
        if(clickableType!=null){clickMethod=clickableType.GetMethod("Click",MemberFlags,null,Type.EmptyTypes,null);clickableRightMethod=clickableType.GetMethod("RightClick",MemberFlags,null,Type.EmptyTypes,null);}
        grabRightMethod=grabbableType.GetMethod("RightClick",MemberFlags,null,Type.EmptyTypes,null);
        var prefix=new HarmonyMethod(typeof(Plugin).GetMethod("MouseGrabberPrefix",BindingFlags.Static|BindingFlags.NonPublic));
        interactionOwner=this;interactionHarmony=new Harmony("noivi.halfgripvr.vehicle");
        interactionHarmony.Patch(NeedMethod(grabberType,"Update"),prefix:prefix);interactionHarmony.Patch(NeedMethod(grabberType,"LateUpdate"),prefix:prefix);
        Logger.LogInfo("VR interaction hooks installed; original mouse Grabber suppressed only while VR owns this instance");
    }
    static bool IsActive(Behaviour b){return b!=null&&b.isActiveAndEnabled;}
    bool IsGrabbed(Behaviour b){return b!=null&&(bool)grabbedProperty.GetValue(b,null);}
    static bool Flag(object o,string n){return object.Equals(ReadMember(o,n),true);}
    void AddGripTarget(Behaviour owner,string member,bool wheel){
        var item=ReadMember(owner,member) as Behaviour;AddGripTargetItem(owner,item,wheel,!wheel,null,wheel?"Wheel":"H shifter");
    }
    void AddGripTargetItem(Behaviour owner,Behaviour item,bool wheel,bool shifter,Behaviour gun,string label,bool extra=false){
        if(!IsActive(item)||!grabbableType.IsInstanceOfType(item)||gripTargets.Any(x=>x.item==item))return;
        var col=ReadMember(item,"attachedCollider") as Behaviour;
        if(!IsActive(col))col=item.GetComponent(colliderType) as Behaviour;
        if(!IsActive(col))col=item.GetComponentInChildren(colliderType,false) as Behaviour;
        if(!IsActive(col)){string missing="missing collider "+PathOf(item.transform);if(reportedTargets.Add(missing))Logger.LogWarning("VR grip target "+missing);return;}
        if(!col.transform.IsChildOf(interiorRoot)&&col.transform!=interiorRoot)return;
        gripTargets.Add(new GripTarget{item=item,collider=col,owner=owner,wheel=wheel,shifter=shifter,weapon=!wheel&&!shifter&&!extra,extra=extra,gun=gun,label=label});
        string key=label+" item="+PathOf(item.transform)+" collider="+PathOf(col.transform);
        if(reportedTargets.Add(key))Logger.LogInfo("VR grip target "+key);
    }
    bool PrepareGripTargets(bool refresh){
        SetupInteractionHooks();
        if(!IsActive(vrGrabber)){
            StopVehicleGrip("grabber changed");
            vrGrabber=interiorRoot.GetComponentsInChildren(grabberType,false).OfType<Behaviour>().FirstOrDefault(IsActive);
            nextTargetScan=0;
        }
        if(!IsActive(vrGrabber)){if(Time.unscaledTime>=nextGripTrace){Logger.LogWarning("VR grip: player Grabber unavailable");nextGripTrace=Time.unscaledTime+5f;}return false;}
        if(holding==null&&(refresh||Time.unscaledTime>=nextTargetScan)){
            gripTargets.Clear();foreach(var b in interiorRoot.GetComponentsInChildren<Behaviour>(false)){
                if(!IsActive(b))continue;string n=b.GetType().Name;
                if(n=="NSteeringWheel"){AddGripTarget(b,"wheel",true);if(extraEquipment.Value)AddExtra(b,ReadMember(b,"lockButton") as Behaviour,n+" lock");}
                else if(n=="NShifter")AddGripTarget(b,"gate",false);
                else if(extraEquipment.Value){
                    if(n=="NAutomaticShifter"||n=="NSequentialShifter")AddExtra(b,ReadMember(b,"lever") as Behaviour,n+" lever");
                    else if(n=="NLencoShifter"){
                        var levers=ReadMember(b,"levers") as System.Collections.IEnumerable;if(levers!=null)foreach(var lever in levers)AddExtra(b,lever as Behaviour,n+" lever");
                        AddExtra(b,ReadMember(b,"reverseToggle") as Behaviour,n+" reverse");
                    }else if(n=="NClaxon"||n=="NInverter"||n=="BeerBottle")AddExtra(b,b,n);
                    else if(n=="NHandBrake"||n=="NJumpButton"||n=="NCanisterLever"||n=="NNitroLever"||n=="NGlueLever"||n=="NDrainNitroLever"||n=="NLeechNitroLever"||n=="NAmmoEaterLever"||n=="NMagnet"||n=="NMagnetLever"||n=="NSlowMoLever"){
                        AddExtra(b,ReadMember(b,"lever") as Behaviour,n+" lever");
                        if(n=="NHandBrake")AddExtra(b,ReadMember(b,"lockButton") as Behaviour,n+" lock");
                    }
                }
            }
            if(vrWeapons.Value&&!weaponFault)ScanWeaponTargets();
            try{ScanClickableTargets();ScanDeviceTargets();}catch(Exception e){deviceBranches.Clear();Logger.LogWarning("VR accessory scan skipped: "+e.Message);}
            // Identify unhandled equipment without bypassing the game's own interaction checks.
            foreach(var item in interiorRoot.GetComponentsInChildren(grabbableType,false).OfType<Behaviour>()){
                if(!IsActive(item)||gripTargets.Any(x=>x.item==item))continue;
                string key="unmapped "+item.GetType().Name+" "+PathOf(item.transform);
                if(reportedTargets.Add(key))Logger.LogInfo("VR equipment inventory "+key+" canGrab="+Flag(item,"canBeGrabbed"));
            }
            nextTargetScan=Time.unscaledTime+1f;
            if(lastTargetCount!=gripTargets.Count){lastTargetCount=gripTargets.Count;Logger.LogInfo("VR grip targets ready="+gripTargets.Count+" weapons="+gripTargets.Count(x=>x.weapon)+" extra="+gripTargets.Count(x=>x.extra));}
        }
        return gripTargets.Count>0||clickTargets.Count>0;
    }
    void ScanClickableTargets(){
        clickTargets.Clear();if(!extraEquipment.Value||clickableType==null||clickMethod==null)return;
        foreach(var item in interiorRoot.GetComponentsInChildren(clickableType,false).OfType<Behaviour>()){
            if(!IsActive(item))continue;
            // Do not alter tested weapon interaction paths. Only discover original cabin buttons.
            if(item.GetComponentsInParent<Behaviour>(true).Any(b=>b!=null&&IsWeaponFamily(b.GetType())))continue;
            var col=ReadMember(item,"attachedCollider") as Behaviour;
            if(!IsActive(col))col=item.GetComponent(colliderType) as Behaviour;
            if(!IsActive(col))col=item.GetComponentInChildren(colliderType,false) as Behaviour;
            if(!IsActive(col)||!InLayoutTree(col.transform,interiorRoot)){if(reportedTargets.Add("click missing "+PathOf(item.transform)))Logger.LogWarning("VR clickable has no active interior collider: "+PathOf(item.transform));continue;}
            clickTargets.Add(new ClickTarget{item=item,collider=col});
            if(reportedTargets.Add("clickable "+PathOf(item.transform)))Logger.LogInfo("VR clickable target "+PathOf(item.transform)+" collider="+PathOf(col.transform));
        }
    }
    ClickTarget NearestClickable(Vector3 palm,Matrix4x4 map,Matrix4x4 inverse,float scale,float limit,out float bestDistance){
        bestDistance=limit;ClickTarget best=null;if(!extraEquipment.Value)return null;
        foreach(var t in clickTargets){
            if(!IsActive(t.item)||!IsActive(t.collider))continue;
            try{
                var offset=InteractionLayoutOffset(t.collider.transform);
                var plane=(Vector2)colliderPlane.Invoke(t.collider,new object[]{inverse.MultiplyPoint3x4(palm-offset)});
                var point=(Vector2)colliderGrip.Invoke(t.collider,new object[]{plane});
                var world=(Vector3)colliderWorld.Invoke(t.collider,new object[]{point});
                float dist=Vector3.Distance(palm,map.MultiplyPoint3x4(world)+offset)/scale;
                float reach=SlotIndex(t.item.transform)>=0?Mathf.Clamp(deviceReach.Value,.05f,.30f):Mathf.Clamp(gripReach.Value,.03f,.20f);
                if(dist<=reach&&dist<bestDistance){best=t;bestDistance=dist;}
            }catch(Exception e){if(reportedTargets.Add("click probe "+PathOf(t.item.transform)))Logger.LogWarning("VR clickable probe: "+e.Message);}
        }return best;
    }
    bool ActivateClickable(ClickTarget target,int hand,bool right){
        if(target==null||!IsActive(target.item))return false;
        var method=right?clickableRightMethod:clickMethod;if(method==null)return false;
        try{method.Invoke(target.item,null);PulseHaptic(hand,.48f,45);Logger.LogInfo("VR accessory "+(right?"right-click":"click")+" "+PathOf(target.item.transform));return true;}
        catch(Exception e){Logger.LogWarning("VR accessory click refused: "+e.Message);return false;}
    }
    void AccessoryRightClick(GripTarget target,int hand){
        if(!extraEquipment.Value||target==null||target.weapon||(!target.wheel&&!target.extra)||!IsActive(target.item)||grabRightMethod==null)return;
        try{grabRightMethod.Invoke(target.item,null);PulseHaptic(hand,.35f,40);Logger.LogInfo("VR accessory right-click "+target.label);}catch(Exception e){Logger.LogWarning("VR accessory right-click refused: "+e.Message);}
    }
    void AddExtra(Behaviour owner,Behaviour item,string label){AddGripTargetItem(owner,item,false,false,null,label,true);}
    float ReachFor(GripTarget t){return t.weapon?Mathf.Clamp(weaponReach.Value,.05f,.30f):t.extra&&SlotIndex(t.item.transform)>=0?Mathf.Clamp(deviceReach.Value,.05f,.30f):Mathf.Clamp(gripReach.Value,.03f,.20f);}
    Vector2 OnPlane(Behaviour item,Vector3 cabinPoint){return (Vector2)planeMethod.Invoke(item,new object[]{cabinPoint});}
    Vector3 OnWorld(Behaviour item,Vector2 point){return (Vector3)worldMethod.Invoke(item,new object[]{point});}
    Vector3 GripWorld(Behaviour item){return (Vector3)gripWorldMethod.Invoke(item,null);}
    // A locked wheel is still a valid candidate for a deliberate new Grip near its rim.
    bool CanUnlockWheel(GripTarget t){
        return t!=null&&t.wheel&&IsActive(t.owner)&&IsActive(t.item)&&IsActive(t.collider)&&
            Flag(t.owner,"hasSteerLock")&&Flag(t.item,"frozen")&&Flag(t.item,"canBeGrabbed")&&Flag(t.item,"planeReady")&&!IsGrabbed(t.item);
    }
    bool UnlockWheel(GripTarget t){
        if(!CanUnlockWheel(t))return false;
        try{
            // Use the original game action, including its own visual and tutorial state.
            var toggle=t.owner.GetType().GetMethod("ToggleLock",MemberFlags,null,Type.EmptyTypes,null);
            if(toggle==null)return false;
            toggle.Invoke(t.owner,null);
            bool ok=CanUse(t);Logger.LogInfo("VR wheel unlock via Grip success="+ok+" frozen="+Flag(t.item,"frozen"));return ok;
        }catch(Exception e){Logger.LogWarning("VR wheel unlock refused: "+e.Message);return false;}
    }
    bool CanUse(GripTarget t){return t!=null&&(!t.weapon||(vrWeapons.Value&&!weaponFault))&&(!t.extra||extraEquipment.Value)&&IsActive(t.owner)&&IsActive(t.item)&&IsActive(t.collider)&&Flag(t.item,"canBeGrabbed")&&!Flag(t.item,"frozen")&&Flag(t.item,"planeReady");}
    bool ReleaseVehicleGrip(string reason){
        ResetWeaponSample();
        if(holding==null){EndAmmoLayoutDrag();return true;}
        var old=holding;
        try{
            if(old.gun!=null&&Flag(old.gun,"grabbed")&&!Flag(old.item,"blockRelease"))ExitWeaponAim(old.gun);
            if(old.item!=null&&IsGrabbed(old.item)&&!(bool)releaseMethod.Invoke(old.item,null)){
                if(Time.unscaledTime>=nextGripTrace){Logger.LogWarning("VR grip release refused by game: "+old.label+" ("+reason+")");nextGripTrace=Time.unscaledTime+1;}
                return false;
            }
            if(vrGrabber!=null&&heldProperty!=null&&ReferenceEquals(heldProperty.GetValue(vrGrabber,null),old.item))heldProperty.SetValue(vrGrabber,null,null);
            Logger.LogInfo("VR grip released "+old.label+" reason="+reason);
            if(reason=="grip up")PulseHaptic(owningHand,.22f,35);
        }catch(Exception e){Logger.LogWarning("VR release failed: "+e);return false;}
        holding=null;owningHand=-1;EndAmmoLayoutDrag();return true;
    }
    void StopVehicleGrip(string reason){
        gripArmed=false;accessoryTriggerArmed=false;
        bool hadOwnership=ownsGrabber||holding!=null;
        if(ReleaseVehicleGrip(reason)){ownsGrabber=false;if(hadOwnership&&vrGrabber!=null&&hoveredProperty!=null)try{hoveredProperty.SetValue(vrGrabber,null,null);}catch(Exception e){Logger.LogWarning("VR hover clear: "+e.Message);}}
    }
    void ResetVehicleGrip(){StopVehicleGrip("scene reset");if(holding!=null){Logger.LogWarning("VR grip still held during scene change; returning original input");}holding=null;ownsGrabber=false;owningHand=-1;vrGrabber=null;gripTargets.Clear();clickTargets.Clear();reportedTargets.Clear();lastTargetCount=-1;ClearWeaponLayouts();ClearDeviceLayouts();nextTargetScan=0;gripArmed=false;}
    void DisposeVehicleGrip(){ResetVehicleGrip();if(interactionOwner==this)interactionOwner=null;}
    // Hand coordinates are in the same exterior space as the rendered proxy. The game expects its separate interior coordinates.
    Vector3 VehicleGripTick(int hand,bool tracked,bool gripping,bool newGrip,Vector3 palm,Quaternion anchorRot,float scale,Quaternion wrist,bool trigger){
        if(interactionFault||!vehicleGrip.Value||!showHands.Value||!tracked||!proxyReady||Time.timeScale<=0f){StopVehicleGrip("inactive / tracking / pause");return palm;}
        try{
            if(!PrepareGripTargets(newGrip&&holding==null)){StopVehicleGrip("no targets");return palm;}
            if(holding!=null&&owningHand!=hand){StopVehicleGrip("hand switch");return palm;}
            var current=heldProperty.GetValue(vrGrabber,null) as Behaviour;
            if(holding==null&&current!=null){ownsGrabber=false;gripArmed=false;return palm;} // do not steal an active mouse grab
            ownsGrabber=true;
            bool rightClick=trigger&&accessoryTriggerArmed;if(!trigger)accessoryTriggerArmed=true;else accessoryTriggerArmed=false;
            if(!gripping){if(ReleaseVehicleGrip("grip up"))gripArmed=true;}
            var map=exteriorRef.localToWorldMatrix*interiorRef.worldToLocalMatrix;
            var inverse=interiorRef.localToWorldMatrix*exteriorRef.worldToLocalMatrix;
            Vector3 cabinPalm=inverse.MultiplyPoint3x4(palm);
            if(holding!=null){
                if((!CanUse(holding)&&!(holding.gun!=null&&IsActive(holding.gun)&&Flag(holding.gun,"grabbed")&&IsActive(holding.item)))||!IsGrabbed(holding.item)||!ReferenceEquals(heldProperty.GetValue(vrGrabber,null),holding.item)){StopVehicleGrip("target unavailable");return palm;}
                if(gripping){
                    // A natural squeeze of the trigger while steering must never lock the wheel.
                    if(rightClick&&!holding.wheel)AccessoryRightClick(holding,hand);
                    if(holding.gun!=null&&Flag(holding.gun,"grabbed"))return palm;
                    UpdateAmmoLayoutDrag(palm,anchorRot,scale);
                    Vector3 heldOffset=InteractionLayoutOffset(holding.item.transform);
                    Vector2 point=startPlane+OnPlane(holding.item,inverse.MultiplyPoint3x4(palm-heldOffset))-startHandPlane;
                    if(holding.shifter&&shiftLongitudinal){
                        Vector3 local=Quaternion.Inverse(anchorRot)*(palm-exteriorRef.position);Vector3 delta=local-startHandCar;
                        point=startPlane+new Vector2(delta.x*shiftSignX/shiftUnitsX,delta.z*shiftSignY/shiftUnitsY);
                    }
                    point=ApplyInverterTwist(holding,point,palm,wrist,inverse);
                    object oldGear=holding.shifter?HapticGear(holding.owner):null;
                    rawHandField.SetValue(vrGrabber,point);moveMethod.Invoke(holding.item,new object[]{point});
                    if(holding.shifter&&oldGear!=null){var newGear=HapticGear(holding.owner);if(newGear!=null&&!object.Equals(oldGear,newGear))PulseHaptic(hand,.78f,65);}
                    if(Time.unscaledTime>=nextGripTrace){Logger.LogInfo("VR grip move "+holding.label+" point="+point+" value="+ReadMember(holding.item,"value")+" steer="+ReadMember(holding.owner,"steerDir")+" gear="+ReadMember(holding.owner,"gear"));nextGripTrace=Time.unscaledTime+.5f;}
                }
                return map.MultiplyPoint3x4(GripWorld(holding.item))+InteractionLayoutOffset(holding.item.transform);
            }
            GripTarget best=null, nearest=null;Vector2 bestPoint=Vector2.zero,bestCol=Vector2.zero;float distance=float.PositiveInfinity,nearestDistance=float.PositiveInfinity;
            foreach(var t in gripTargets){
                if((!CanUse(t)&&!CanUnlockWheel(t))||IsGrabbed(t.item)){if(newGrip&&t.extra&&SlotIndex(t.item.transform)>=0)Logger.LogInfo("VR accessory blocked "+t.label+" canGrab="+Flag(t.item,"canBeGrabbed")+" planeReady="+Flag(t.item,"planeReady")+" frozen="+Flag(t.item,"frozen"));continue;}
                Vector3 colOffset=InteractionLayoutOffset(t.collider.transform);
                Vector2 c=(Vector2)colliderPlane.Invoke(t.collider,new object[]{inverse.MultiplyPoint3x4(palm-colOffset)});
                Vector2 cg=(Vector2)(t.wheel?colliderBorder:colliderGrip).Invoke(t.collider,new object[]{c});
                Vector3 p=(Vector3)colliderWorld.Invoke(t.collider,new object[]{cg});
                float dist=Vector3.Distance(palm,map.MultiplyPoint3x4(p)+colOffset)/scale;
                if(newGrip&&t.extra&&SlotIndex(t.item.transform)>=0)Logger.LogInfo("VR accessory candidate "+t.label+" slot="+(SlotIndex(t.item.transform)+1)+" distance(m)="+dist.ToString("F3")+" reach(m)="+ReachFor(t));
                if(dist<nearestDistance){nearestDistance=dist;nearest=t;}
                if(dist<=ReachFor(t)&&dist<distance){distance=dist;best=t;var itemOffset=InteractionLayoutOffset(t.item.transform);bestPoint=OnPlane(t.item,colOffset==itemOffset?p:p+inverse.MultiplyVector(colOffset-itemOffset));bestCol=cg;}
            }
            float clickDistance;var click=NearestClickable(palm,map,inverse,scale,distance,out clickDistance);
            if(newGrip&&gripArmed&&TryDroneGrab(palm,map,scale,Mathf.Min(distance,clickDistance))){gripArmed=false;return palm;}
            if(click!=null){
                if(newGrip&&gripArmed){gripArmed=false;ActivateClickable(click,hand,false);return palm;}
                if(rightClick){ActivateClickable(click,hand,true);return palm;}
                if(!gripping){hoveredProperty.SetValue(vrGrabber,click.collider,null);return palm;}
            }
            if(rightClick&&best!=null&&!gripping){
                if(CanUnlockWheel(best))UnlockWheel(best);else AccessoryRightClick(best,hand);
            }

            bool near=best!=null;
            hoveredProperty.SetValue(vrGrabber,near?best.collider:null,null);
            if(near)hoverPointProperty.SetValue(vrGrabber,bestCol,null);
            if(!newGrip||!gripArmed)return palm;
            gripArmed=false;
            if(!near){Logger.LogInfo("VR grip miss nearest="+(nearest==null?"none":nearest.label)+" distance(m)="+nearestDistance.ToString("F3")+" reach(m)="+(nearest==null?0f:ReachFor(nearest))+" palm="+palm+" interior="+cabinPalm+" blocked="+string.Join(",",gripTargets.Where(t=>!CanUse(t)).Select(t=>t.label).Distinct().ToArray()));return palm;}
            if(!CanUse(best)){
                if(!CanUnlockWheel(best)||!UnlockWheel(best)){Logger.LogInfo("VR grip unavailable "+best.label+" frozen="+Flag(best.item,"frozen")+" canGrab="+Flag(best.item,"canBeGrabbed")+" planeReady="+Flag(best.item,"planeReady"));return palm;}
            }
            // Honor redirects only to a registered local target in the same category.
            var redirect=ReadMember(best.item,"grabRedirect") as Delegate;
            if(redirect!=null){var redirected=redirect.DynamicInvoke() as Behaviour;if(redirected!=null&&redirected!=best.item){var target=gripTargets.FirstOrDefault(x=>x.item==redirected&&CanUse(x)&&x.weapon==best.weapon);if(target==null){Logger.LogInfo("VR grip redirected to unsupported object; ignored");return palm;}bestPoint=OnPlane(target.item,OnWorld(best.item,bestPoint)+inverse.MultiplyVector(InteractionLayoutOffset(best.item.transform)-InteractionLayoutOffset(target.item.transform)));best=target;}}
            if(IsInverter(best)&&inverterWrist.Value){
                // Some colliders snap to the hinge centre; choose a legal border point for leverage instead.
                var a=ReadMember(best.item,"anchor");
                if(a is Vector2&&(bestPoint-(Vector2)a).sqrMagnitude<.0001f){
                    var co=InteractionLayoutOffset(best.collider.transform);var io=InteractionLayoutOffset(best.item.transform);
                    var cp=(Vector2)colliderPlane.Invoke(best.collider,new object[]{inverse.MultiplyPoint3x4(palm-co)});
                    var edge=(Vector2)colliderBorder.Invoke(best.collider,new object[]{cp});
                    var edgeWorld=(Vector3)colliderWorld.Invoke(best.collider,new object[]{edge});
                    bestPoint=OnPlane(best.item,edgeWorld+inverse.MultiplyVector(co-io));
                }
            }
            startPlane=bestPoint;startHandPlane=OnPlane(best.item,inverse.MultiplyPoint3x4(palm-InteractionLayoutOffset(best.item.transform)));startHandCar=Quaternion.Inverse(anchorRot)*(palm-exteriorRef.position);
            shiftLongitudinal=false;
            if(best.shifter){
                Vector3 origin=map.MultiplyPoint3x4(OnWorld(best.item,bestPoint));
                Vector3 dx=Quaternion.Inverse(anchorRot)*(map.MultiplyPoint3x4(OnWorld(best.item,bestPoint+Vector2.right))-origin);
                Vector3 dy=Quaternion.Inverse(anchorRot)*(map.MultiplyPoint3x4(OnWorld(best.item,bestPoint+Vector2.up))-origin);
                shiftUnitsX=Mathf.Max(.001f,dx.magnitude);shiftUnitsY=Mathf.Max(.001f,dy.magnitude);
                shiftSignX=dx.x<0?-1f:1f;shiftSignY=Mathf.Abs(dy.z)>Mathf.Abs(dy.y)?(dy.z<0?-1f:1f):(dy.y<0?-1f:1f);
                // The original H gate may be drawn on a vertical sprite plane. Map physical fore/aft to its vertical axis then.
                shiftLongitudinal=Mathf.Abs(dy.z)<Mathf.Abs(dy.y);
            }
            BeginInverterTwist(best,palm,wrist,inverse);
            BeginAmmoLayoutDrag(best,palm,anchorRot,scale);
            holding=best;owningHand=hand;rawHandField.SetValue(vrGrabber,bestPoint);
            grabMethod.Invoke(best.item,new object[]{bestPoint});
            if(!IsGrabbed(best.item)){Logger.LogInfo("VR grip refused by game: "+best.label);holding=null;owningHand=-1;EndAmmoLayoutDrag();return palm;}
            heldProperty.SetValue(vrGrabber,best.item,null);hoveredProperty.SetValue(vrGrabber,null,null);PulseHaptic(hand,.48f,45);
            if(best.gun!=null&&Flag(best.gun,"grabbed")){Logger.LogInfo("VR weapon aim mode entered: "+best.label);return palm;}
            Logger.LogInfo("VR grip acquired "+best.label+" distance(m)="+distance.ToString("F3")+" point="+bestPoint+" longitudinal="+shiftLongitudinal);
            return map.MultiplyPoint3x4(GripWorld(best.item))+InteractionLayoutOffset(best.item.transform);
        }catch(Exception e){
            if(vrWeapons.Value&&!weaponFault){weaponFault=true;StopVehicleGrip("experimental adapter exception");nextTargetScan=0;Logger.LogWarning("VR experimental interactions disabled; retry wheel/shifter: "+e);}
            else {interactionFault=true;StopVehicleGrip("adapter exception");Logger.LogWarning("VR vehicle grip disabled; rendering unaffected: "+e);}return palm;}
    }
}}
