using System;
using System.Runtime.InteropServices;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using BepInEx.Configuration;
using UnityEngine;
namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> enableHaptics, impactHaptics, shotHaptics;
    static Plugin extendedHapticOwner;
    Harmony extendedHapticHarmony;
    bool extendedHapticAttempted;
    float lastImpactPulse=-100f;
    bool shotPulseReported,impactPulseReported;
    ConfigEntry<float> hapticStrength;
    bool hapticsUnavailable,hapticsReported;
    float[] lastHapticTime={-100f,-100f};
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern int HG_PulseHaptic(int hand,float amplitude,int milliseconds);
    void BindHapticConfig(){
        enableHaptics=Config.Bind("Comfort","EnableHaptics",true,"Controller feedback for grab, release, gear changes and optional race effects.");
        impactHaptics=Config.Bind("Comfort","ImpactHaptics",true,"Vibration on local car collisions.");
        shotHaptics=Config.Bind("Comfort","ShotHaptics",true,"Vibration on original game shot effects.");
        hapticStrength=Config.Bind("Comfort","HapticStrength",.65f,"Vibration amplitude multiplier, 0 to 1.");
    }
    void SetupExtendedHaptics(){
        if(extendedHapticAttempted)return;extendedHapticAttempted=true;
        try{
            var asm=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Assembly-CSharp");
            extendedHapticOwner=this;extendedHapticHarmony=new Harmony("noivi.halfgripvr.haptics");
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var car=asm.GetType("CarControllerNew",true);var gun=asm.GetType("Gun",true);
            var collision=car.GetMethod("OnCollisionEnter",MemberFlags,null,new[]{typeof(Collision)},null);
            var effects=gun.GetMethod("FireEffects",MemberFlags,null,new[]{typeof(Vector3)},null);
            if(collision!=null)try{extendedHapticHarmony.Patch(collision,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("ImpactHapticPostfix",flags)));Logger.LogInfo("VR impact haptics hook ready");}catch(Exception e){Logger.LogWarning("VR impact haptics hook skipped: "+e.Message);}
            if(effects!=null)try{extendedHapticHarmony.Patch(effects,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("ShotHapticPostfix",flags)));Logger.LogInfo("VR shot haptics hook ready");}catch(Exception e){Logger.LogWarning("VR shot haptics hook skipped: "+e.Message);}
        }catch(Exception e){Logger.LogWarning("VR extended haptics unavailable; gameplay unchanged: "+e.Message);}
    }
    bool RaceHapticsAllowed(){return active&&!failed&&!stopRequested&&!shuttingDown&&xrKeyboardFocused&&wasCentered&&!menuMode&&Time.timeScale>0f&&enableHaptics.Value&&!hapticsUnavailable;}
    static void ImpactHapticPostfix(object __instance,Collision __0){
        var p=extendedHapticOwner;if(p==null||__0==null)return;
        try{
            if(!p.impactHaptics.Value||!p.RaceHapticsAllowed()||!Flag(__instance,"isPlayer"))return;
            var car=__instance as Component;if(car==null||!PathOf(car.transform).StartsWith("ACTORS/Player/PlayerModel/",StringComparison.Ordinal))return;
            float now=Time.realtimeSinceStartup;if(now-p.lastImpactPulse<.22f)return;
            float speed=__0.relativeVelocity.magnitude/Mathf.Clamp(p.worldScale.Value,.75f,6f);if(!Finite(speed)||speed<.9f)return;
            p.lastImpactPulse=now;float strength=Mathf.Lerp(.23f,1f,Mathf.InverseLerp(.9f,12f,speed));int duration=Mathf.RoundToInt(Mathf.Lerp(45,150,strength));
            p.PulseHaptic(0,strength,duration);p.PulseHaptic(1,strength,duration);
            if(!p.impactPulseReported){p.impactPulseReported=true;p.Logger.LogInfo("VR collision feedback first event strength="+strength+" relative speed="+speed);}
        }catch(Exception e){p.Logger.LogDebug("VR impact haptic skipped: "+e.Message);}
    }
    static void ShotHapticPostfix(object __instance){
        var p=extendedHapticOwner;if(p==null)return;
        try{
            if(!p.shotHaptics.Value||!p.RaceHapticsAllowed()||p.holding==null||p.holding.gun==null||!object.ReferenceEquals(p.holding.gun,__instance)||p.owningHand<0)return;
            p.PulseHaptic(p.owningHand,.86f,55);
            if(!p.shotPulseReported){p.shotPulseReported=true;p.Logger.LogInfo("VR shot feedback first original FireEffects event");}
        }catch(Exception e){p.Logger.LogDebug("VR shot haptic skipped: "+e.Message);}
    }
    void DisposeExtendedHaptics(){if(extendedHapticOwner==this)extendedHapticOwner=null;if(extendedHapticHarmony!=null){try{extendedHapticHarmony.UnpatchSelf();}catch(Exception e){Logger.LogDebug(e.Message);}extendedHapticHarmony=null;}}
    object HapticGear(Behaviour owner){
        if(hapticsUnavailable||enableHaptics==null||!enableHaptics.Value)return null;
        try{return ReadMember(owner,"gear");}catch{return null;}
    }
    void PulseHaptic(int hand,float amplitude,int milliseconds){
        if(hapticsUnavailable||enableHaptics==null||!enableHaptics.Value||hand<0||hand>1||stopRequested)return;
        float now=Time.realtimeSinceStartup;if(now-lastHapticTime[hand]<.075f)return;
        if(!Finite(hapticStrength.Value)||hapticStrength.Value<=0f)return;
        lastHapticTime[hand]=now;
        try{
            int result=HG_PulseHaptic(hand,Mathf.Clamp01(amplitude*hapticStrength.Value),milliseconds);
            if(result<0){hapticsUnavailable=true;Logger.LogWarning("VR haptics disabled after OpenXR error "+result+"; input unchanged");}
            else if(result==1&&!hapticsReported){hapticsReported=true;Logger.LogInfo("VR haptics: first pulse accepted by runtime");}
        }catch(Exception e){hapticsUnavailable=true;Logger.LogWarning("VR haptics unavailable; gameplay unchanged: "+e.Message);}
    }
}}
