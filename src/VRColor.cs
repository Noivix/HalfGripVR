
using System;
using System.Text;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using UnityEngine;

namespace HalfGripVR {
public sealed partial class Plugin {
    sealed class ColorProfile {
        public ConfigEntry<bool> enabled, srgb;
        public ConfigEntry<float> gamma, brightness, contrast;
    }
    ColorProfile colorVDXR,colorSteam,colorOther;
    ConfigEntry<int> colorProfileOverride;
    int detectedColorProfile=2;
    string colorRuntime="Unknown";
    bool colorNativeFault;
    float lastGamma=-1,lastBrightness=-999,lastContrast=-1;int lastSRGB=-1;
    string lastColorStatus="";float nextColorStatus;
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl)] static extern void HG_SetColor(float gamma,float brightness,float contrast,int srgb);
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Ansi)] static extern void HG_GetRuntime(StringBuilder b,int n);
    [DllImport("HalfGripXR",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Ansi)] static extern void HG_ColorStatus(StringBuilder b,int n);
    ColorProfile BindColorProfile(string section){
        var p=new ColorProfile();p.enabled=Config.Bind(section,"Enabled",false,"Optional final eye color correction. Off preserves the RC1 output.");
        p.gamma=Config.Bind(section,"Gamma",1f,"1 = original; above 1 lifts midtones.");
        p.brightness=Config.Bind(section,"Brightness",0f,"Additive offset, -0.2 to 0.2.");
        p.contrast=Config.Bind(section,"Contrast",1f,"Contrast around 0.5, 0.5 to 1.5.");
        p.srgb=Config.Bind(section,"EncodeSRGB",false,"Experimental linear-to-sRGB encoding before manual correction. May be wrong for already encoded frames.");return p;
    }
    void BindColorConfig(){
        colorProfileOverride=Config.Bind("Color","ProfileOverride",0,"0 auto runtime; 1 VDXR; 2 SteamVR; 3 Other.");
        colorVDXR=BindColorProfile("ColorVDXR");colorSteam=BindColorProfile("ColorSteamVR");colorOther=BindColorProfile("ColorOther");
    }
    void DetectColorRuntime(){
        try{var b=new StringBuilder(256);HG_GetRuntime(b,b.Capacity);colorRuntime=b.ToString();string n=colorRuntime.ToLowerInvariant();
            detectedColorProfile=n.Contains("steamvr")||n.Contains("steam vr")?1:n.Contains("vdxr")||n.Contains("virtual desktop")||n.Contains("virtualdesktop")?0:2;
            Logger.LogInfo("XR color runtime="+colorRuntime+" auto profile="+ColorProfileName(detectedColorProfile));
        }catch(Exception e){colorNativeFault=true;Logger.LogWarning("XR color unavailable: "+e.Message);}
    }
    int ActiveColorIndex(){int p=colorProfileOverride.Value;return p>=1&&p<=3?p-1:detectedColorProfile;}
    string ColorProfileName(int i){return i==0?"VDXR":i==1?"SteamVR":"Other";}
    ColorProfile ActiveColor(){int i=ActiveColorIndex();return i==0?colorVDXR:i==1?colorSteam:colorOther;}
    void ResetColorProfile(){var p=ActiveColor();p.enabled.Value=false;p.gamma.Value=1;p.brightness.Value=0;p.contrast.Value=1;p.srgb.Value=false;}
    void BrightColorPreset(){var p=ActiveColor();p.enabled.Value=true;p.gamma.Value=1.6f;p.brightness.Value=0;p.contrast.Value=1;p.srgb.Value=false;}
    float SafeColor(float v,float fallback,float min,float max){return float.IsNaN(v)||float.IsInfinity(v)?fallback:Mathf.Clamp(v,min,max);}
    void ApplyEyeColor(){
        if(colorNativeFault)return;
        try{var p=ActiveColor();float g=p.enabled.Value?SafeColor(p.gamma.Value,1,.5f,3):1;float b=p.enabled.Value?SafeColor(p.brightness.Value,0,-.2f,.2f):0;float c=p.enabled.Value?SafeColor(p.contrast.Value,1,.5f,1.5f):1;int e=p.enabled.Value&&p.srgb.Value?1:0;
            if(g!=lastGamma||b!=lastBrightness||c!=lastContrast||e!=lastSRGB){HG_SetColor(g,b,c,e);lastGamma=g;lastBrightness=b;lastContrast=c;lastSRGB=e;Logger.LogInfo("XR color profile="+ColorProfileName(ActiveColorIndex())+" gamma="+g+" brightness="+b+" contrast="+c+" encodeSRGB="+e);}
            if(Time.realtimeSinceStartup>=nextColorStatus){nextColorStatus=Time.realtimeSinceStartup+3;var text=new StringBuilder(256);HG_ColorStatus(text,text.Capacity);if(text.ToString()!=lastColorStatus){lastColorStatus=text.ToString();Logger.LogInfo("XR color backend: "+lastColorStatus);}}
        }catch(Exception ex){colorNativeFault=true;Logger.LogWarning("XR color correction unavailable; continuing original renderer: "+ex.Message);}
    }
    void SettingsColorPage(){
        var p=ActiveColor();int selection=colorProfileOverride.Value;string label=(selection<1||selection>3?Localize("Auto")+" / ":"")+Localize(ColorProfileName(ActiveColorIndex()));
        SettingsChoice(0,"Color correction","BACK",()=>settingsPage=0);
        SettingsChoice(1,"Runtime profile",label,()=>colorProfileOverride.Value=(Mathf.Clamp(colorProfileOverride.Value,0,3)+1)%4);
        SettingsToggle(2,"Enable color correction",p.enabled);
        SettingsNumber(3,"Gamma",p.gamma,.1f,.5f,3f);
        SettingsNumber(4,"Brightness",p.brightness,.02f,-.2f,.2f);
        SettingsNumber(5,"Contrast",p.contrast,.05f,.5f,1.5f);
        SettingsToggle(6,"Linear to sRGB (test)",p.srgb);
        SettingsLabel(7,"Color presets");float y=SettingsRowY(7);SettingsButton(.30f,y,.32f,.078f,"BRIGHT",BrightColorPreset);SettingsButton(.67f,y,.32f,.078f,"RESET",ResetColorProfile);
    }
}
}
