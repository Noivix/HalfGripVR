using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> vrPedals, invertStick;
    ConfigEntry<float> pedalDeadzone;
    readonly float[] stickPoses=new float[6];
    Harmony pedalHarmony;
    static Plugin pedalOwner;
    static bool localPedalScope;
    PropertyInfo gameInputMuted;
    FieldInfo pedalCarController, pedalPlayerFlag;
    float droneSteer; bool droneSteerArmed;
    float gas, brake, pedalSampleTime=-100f, nextPedalLog;
    bool pedalArmed, pedalFault, pedalValid;
    int pedalHand=-1, pedalApplied;
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern int HG_GetSticks([Out] float[] data,int count);
    float WristStep(){return (GetAsyncKeyState(0x10)&0x8000)!=0?1f:5f;}
    void BindPedalConfig(){
        vrPedals=Config.Bind("Driving","EnableVRPedals",true,"Ctrl+P: enable/disable analog pedals on nondominant controller.");
        invertStick=Config.Bind("Driving","InvertStick",false,"Ctrl+I: invert forward/backward pedal axis.");
        pedalDeadzone=Config.Bind("Driving","StickDeadzone",.15f,"Ctrl+N/M: reduce/increase stick deadzone by .025.");
    }
    void PedalHotkeys(bool ctrl){
        bool p=KeyEdge(0x50),i=KeyEdge(0x49),n=KeyEdge(0x4E),m=KeyEdge(0x4D);
        if(!ctrl||stopRequested)return;
        if(p)vrPedals.Value=!vrPedals.Value;
        if(i)invertStick.Value=!invertStick.Value;
        if(n||m)pedalDeadzone.Value=Mathf.Clamp(pedalDeadzone.Value+(n?-.025f:.025f),.05f,.4f);
        if(p||i||n||m){ResetPedals();Config.Save();Logger.LogInfo("VR pedals enabled="+vrPedals.Value+" invert="+invertStick.Value+" deadzone="+pedalDeadzone.Value);}
    }
    void ClearPedalSample(){pedalValid=false;gas=brake=droneSteer=0;}
    void ResetPedals(){ClearPedalSample();pedalArmed=false;droneSteerArmed=false;pedalHand=-1;pedalSampleTime=-100f;}
    bool PedalsAllowed(){return active&&!failed&&!stopRequested&&!stopComplete&&wasCentered&&vrPedals.Value&&!pedalFault&&Time.timeScale>0f&&source!=null&&cabin!=null&&(source.isActiveAndEnabled&&cabin.isActiveAndEnabled||DroneOutsideCamera()!=null)&&SceneManager.GetActiveScene().name.StartsWith("SCENE_TRACK_",StringComparison.Ordinal);}
    bool PedalInputsMuted(){return (bool)gameInputMuted.GetValue(null,null);}
    void SetupPedalHooks(){
        if(pedalHarmony!=null)return;
        var asm=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="Assembly-CSharp");
        var input=asm.GetType("GameInput",true);var link=asm.GetType("CarLink",true);var cc=asm.GetType("CarControllerNew",true);
        var flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        var key=input.GetMethod("GetKeyValue",flags,null,new[]{typeof(KeyCode)},null);
        gameInputMuted=input.GetProperty("Muted",flags);
        if(key==null||key.ReturnType!=typeof(float)||gameInputMuted==null||gameInputMuted.PropertyType!=typeof(bool))throw new MissingMemberException("GameInput.GetKeyValue / Muted");
        pedalCarController=NeedField(link,"cc");pedalPlayerFlag=NeedField(cc,"isPlayer");
        var fixedUpdate=NeedMethod(link,"FixedUpdate");
        var methods=BindingFlags.Static|BindingFlags.NonPublic;
        pedalOwner=this;pedalHarmony=new Harmony("noivi.halfgripvr.pedals");
        // Scope the analog input patch to the actual local player's original physics method.
        pedalHarmony.Patch(fixedUpdate,prefix:new HarmonyMethod(typeof(Plugin).GetMethod("PedalScopeEnter",methods)),finalizer:new HarmonyMethod(typeof(Plugin).GetMethod("PedalScopeExit",methods)));
        pedalHarmony.Patch(key,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("PedalValuePostfix",methods)));
        var steer=input.GetProperty("Steer",flags);var getter=steer==null?null:steer.GetGetMethod(true);
        if(getter!=null&&getter.ReturnType==typeof(float)){try{pedalHarmony.Patch(getter,postfix:new HarmonyMethod(typeof(Plugin).GetMethod("DroneSteerPostfix",methods)));}catch(Exception e){Logger.LogWarning("VR drone steering patch unavailable: "+e.Message);}}
        else Logger.LogWarning("VR drone steering unavailable: GameInput.Steer getter missing");
        Logger.LogInfo("VR pedals hooks installed: CarLink.FixedUpdate -> GameInput.GetKeyValue(W/S), local player only");
    }
    static void PedalScopeEnter(object __instance,out bool __state){
        __state=localPedalScope;localPedalScope=false;var p=pedalOwner;
        if(p==null||!p.PedalsAllowed())return;
        try{
            var car=p.pedalCarController.GetValue(__instance) as Component;
            localPedalScope=car!=null&&PathOf(car.transform).StartsWith("ACTORS/Player/PlayerModel/",StringComparison.Ordinal)&&(bool)p.pedalPlayerFlag.GetValue(car);
        }catch(Exception e){p.DisablePedals(e);}
    }
    static Exception PedalScopeExit(Exception __exception,bool __state){localPedalScope=__state;return __exception;}
    static void PedalValuePostfix(KeyCode __0,ref float __result){
        var p=pedalOwner;if(!localPedalScope||p==null||!p.pedalValid||!p.pedalArmed||!p.PedalsAllowed()||Time.realtimeSinceStartup-p.pedalSampleTime>.25f)return;
        if(__0!=KeyCode.W&&__0!=KeyCode.S)return;
        try{
            if(p.PedalInputsMuted()){p.ResetPedals();return;}
            // Preserve original keyboard/pedal input. VR axes supplement only these two values.
            float value=__0==KeyCode.W?p.gas:p.brake;
            if(value>0f) p.pedalApplied++;
            __result=Mathf.Max(__result,value);
        }catch(Exception e){p.DisablePedals(e);}
    }
    static void DroneSteerPostfix(ref float __result){
        var p=pedalOwner;if(!localPedalScope||p==null||!p.pedalValid||!p.droneSteerArmed||!p.PedalsAllowed()||!p.droneStick.Value||p.DroneOutsideCamera()==null||Time.realtimeSinceStartup-p.pedalSampleTime>.25f)return;
        try{if(p.PedalInputsMuted())return;
        __result=Mathf.Clamp(__result+p.droneSteer,-1f,1f);}catch(Exception e){p.ResetPedals();p.Logger.LogWarning("VR drone steering skipped: "+e.Message);}
    }
    void DisablePedals(Exception e){if(!pedalFault)Logger.LogWarning("VR pedals disabled; original input retained: "+e);pedalFault=true;ResetPedals();}
    void UpdatePedals(){
        if(!PedalsAllowed()){ResetPedals();return;}
        try{
            SetupPedalHooks();
            if(PedalInputsMuted()){ResetPedals();return;}
            int hand=leftHanded.Value?1:0;int idx=hand*3;
            if(pedalHand!=hand){ResetPedals();pedalHand=hand;}
            if(HG_GetSticks(stickPoses,stickPoses.Length)!=1||stickPoses[idx]<.5f||!Finite(stickPoses[idx+2])){ResetPedals();return;}
            float y=Mathf.Clamp(stickPoses[idx+2]*(invertStick.Value?-1:1),-1f,1f);
            float dz=Mathf.Clamp(pedalDeadzone.Value,.05f,.4f);
            if(Mathf.Abs(y)<=dz)pedalArmed=true;
            float x=stickPoses[idx+1];
            if(Finite(x)&&DroneOutsideCamera()!=null){x=Mathf.Clamp(x,-1f,1f);if(Mathf.Abs(x)<=dz)droneSteerArmed=true;droneSteer=droneSteerArmed?Mathf.Sign(x)*Mathf.Clamp01((Mathf.Abs(x)-dz)/(1f-dz)):0f;}else{droneSteer=0;droneSteerArmed=false;}
            float mapped=pedalArmed?Mathf.Sign(y)*Mathf.Clamp01((Mathf.Abs(y)-dz)/(1f-dz)):0;
            gas=Mathf.Max(0,mapped);brake=Mathf.Max(0,-mapped);pedalValid=true;pedalSampleTime=Time.realtimeSinceStartup;
            if(Time.unscaledTime>=nextPedalLog){nextPedalLog=Time.unscaledTime+2f;Logger.LogInfo("VR pedals hand="+hand+" raw="+y.ToString("F2")+" gas="+gas.ToString("F2")+" brake="+brake.ToString("F2")+" droneSteer="+droneSteer.ToString("F2")+" armed="+pedalArmed+" applied="+pedalApplied);}
        }catch(Exception e){DisablePedals(e);}
    }
    void DisposePedals(){ResetPedals();if(pedalOwner==this){pedalOwner=null;localPedalScope=false;}}
}}
