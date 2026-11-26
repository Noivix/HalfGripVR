using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using UnityEngine;

namespace HalfGripVR {
public sealed partial class Plugin {
    ConfigEntry<bool> russianMenu;
    bool? footerRussian;
    static readonly Dictionary<string,string> RussianLabels=new Dictionary<string,string>{
        {"COLOR","\u0426\u0412\u0415\u0422"},
        {"Color correction","\u0426\u0432\u0435\u0442\u043e\u043a\u043e\u0440\u0440\u0435\u043a\u0446\u0438\u044f"},
        {"Runtime profile","\u041f\u0440\u043e\u0444\u0438\u043b\u044c VR"},
        {"Enable color correction","\u0426\u0432\u0435\u0442\u043e\u043a\u043e\u0440\u0440\u0435\u043a\u0446\u0438\u044f"},
        {"Gamma","\u0413\u0430\u043c\u043c\u0430"},
        {"Brightness","\u042f\u0440\u043a\u043e\u0441\u0442\u044c"},
        {"Contrast","\u041a\u043e\u043d\u0442\u0440\u0430\u0441\u0442"},
        {"Linear to sRGB (test)","\u041b\u0438\u043d\u0435\u0439\u043d\u044b\u0439 \u2192 sRGB (\u0442\u0435\u0441\u0442)"},
        {"Color presets","\u041f\u0440\u0435\u0441\u0435\u0442\u044b \u0446\u0432\u0435\u0442\u0430"},
        {"BRIGHT","\u0421\u0412\u0415\u0422\u041b\u0415\u0415"},
        {"RESET","\u0421\u0411\u0420\u041e\u0421"},
        {"Auto","\u0410\u0432\u0442\u043e"},
        {"Other","\u0414\u0440\u0443\u0433\u043e\u0439"},

        {"Pixel glove fabric","\u041f\u0438\u043a\u0441\u0435\u043b\u044c\u043d\u0430\u044f \u0442\u043a\u0430\u043d\u044c \u043f\u0435\u0440\u0447\u0430\u0442\u043e\u043a"},
        {"Drone camera settings","\u041d\u0430\u0441\u0442\u0440\u043e\u0439\u043a\u0438 \u043a\u0430\u043c\u0435\u0440\u044b \u0434\u0440\u043e\u043d\u0430"},
        {"VR chase camera","VR-\u043a\u0430\u043c\u0435\u0440\u0430 \u043f\u043e\u0437\u0430\u0434\u0438 \u043c\u0430\u0448\u0438\u043d\u044b"},
        {"Drone distance","\u0420\u0430\u0441\u0441\u0442\u043e\u044f\u043d\u0438\u0435 \u0434\u043e \u043c\u0430\u0448\u0438\u043d\u044b"},
        {"Drone height","\u0412\u044b\u0441\u043e\u0442\u0430 \u043a\u0430\u043c\u0435\u0440\u044b \u0434\u0440\u043e\u043d\u0430"},
        {"Drone camera preset","\u041f\u0440\u043e\u0444\u0438\u043b\u044c \u043a\u0430\u043c\u0435\u0440\u044b \u0434\u0440\u043e\u043d\u0430"},
        {"OPEN","\u041e\u0422\u041a\u0420\u042b\u0422\u042c"},
        {"BACK","\u041d\u0410\u0417\u0410\u0414"},
        {"Drone stick steering","\u0420\u0443\u043b\u044c \u0434\u0440\u043e\u043d\u0430 \u043d\u0430 \u0441\u0442\u0438\u043a\u0435"},
        {"Drone","\u0414\u0440\u043e\u043d"},
        {"DEVICES","\u0423\u0421\u0422\u0420\u041e\u0419\u0421\u0422\u0412\u0410"},
        {"Accessory slot","\u0421\u043b\u043e\u0442 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u0430"},
        {"Slot 1","\u0421\u043b\u043e\u0442 1"},
        {"Slot 2","\u0421\u043b\u043e\u0442 2"},
        {"Accessory positions","\u0421\u043c\u0435\u0449\u0435\u043d\u0438\u0435 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432"},
        {"Accessory up","\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u0432\u0432\u0435\u0440\u0445"},
        {"Accessory closer","\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u0431\u043b\u0438\u0436\u0435"},
        {"Accessory right","\u0423\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432\u043e \u0432\u043f\u0440\u0430\u0432\u043e"},
        {"Accessory reach","\u0420\u0430\u0434\u0438\u0443\u0441 \u0437\u0430\u0445\u0432\u0430\u0442\u0430 \u0443\u0441\u0442\u0440\u043e\u0439\u0441\u0442\u0432"},
        {"Inverter wrist twist","\u0412\u0440\u0430\u0449\u0435\u043d\u0438\u0435 \u0438\u043d\u0432\u0435\u0440\u0442\u043e\u0440\u0430 \u043a\u0438\u0441\u0442\u044c\u044e"},
        {"Slow motion","\u0417\u0430\u043c\u0435\u0434\u043b\u0438\u0442\u0435\u043b\u044c"},
        {"Time inverter","\u0418\u043d\u0432\u0435\u0440\u0442\u043e\u0440 \u0432\u0440\u0435\u043c\u0435\u043d\u0438"},
        {"Empty","\u041f\u0443\u0441\u0442\u043e"},
        {"Installed: ","\u0423\u0441\u0442\u0430\u043d\u043e\u0432\u043b\u0435\u043d\u043e: "},
        {"HALF GRIP  /  VR SETTINGS","HALF GRIP / \u041d\u0410\u0421\u0422\u0420\u041e\u0419\u041a\u0418 VR"},
        {"VR SETTINGS","\u041d\u0410\u0421\u0422\u0420\u041e\u0419\u041a\u0418 VR"},
        {"VIEW","\u041a\u0410\u041c\u0415\u0420\u0410"},
        {"HANDS","\u0420\u0423\u041a\u0418"},
        {"DRIVING","\u0412\u041e\u0416\u0414\u0415\u041d\u0418\u0415"},
        {"ITEMS","\u041f\u0420\u0415\u0414\u041c\u0415\u0422\u042b"},
        {"HELP","\u0423\u041f\u0420\u0410\u0412\u041b\u0415\u041d\u0418\u0415"},
        {"COMFORT","\u041a\u041e\u041c\u0424\u041e\u0420\u0422"},
        {"Graphics","\u0413\u0440\u0430\u0444\u0438\u043a\u0430"},
        {"World scale","\u041c\u0430\u0441\u0448\u0442\u0430\u0431 \u043c\u0438\u0440\u0430"},
        {"Seat left / right","\u041f\u043e\u0441\u0430\u0434\u043a\u0430 \u0432\u043b\u0435\u0432\u043e / \u0432\u043f\u0440\u0430\u0432\u043e"},
        {"Seat height","\u0412\u044b\u0441\u043e\u0442\u0430 \u043f\u043e\u0441\u0430\u0434\u043a\u0438"},
        {"Seat back / forward","\u041f\u043e\u0441\u0430\u0434\u043a\u0430 \u043d\u0430\u0437\u0430\u0434 / \u0432\u043f\u0435\u0440\u0451\u0434"},
        {"Recenter head","\u0426\u0435\u043d\u0442\u0440\u0438\u0440\u043e\u0432\u0430\u043d\u0438\u0435"},
        {"RECENTER","\u0426\u0415\u041d\u0422\u0420\u0418\u0420\u041e\u0412\u0410\u0422\u042c"},
        {"Center pitch & roll","\u0426\u0435\u043d\u0442\u0440\u0438\u0440\u043e\u0432\u0430\u0442\u044c \u043d\u0430\u043a\u043b\u043e\u043d"},
        {"Dominant hand","\u0412\u0435\u0434\u0443\u0449\u0430\u044f \u0440\u0443\u043a\u0430"},
        {"Left","\u041b\u0435\u0432\u0430\u044f"},
        {"Right","\u041f\u0440\u0430\u0432\u0430\u044f"},
        {"Finger direction","\u041d\u0430\u043f\u0440\u0430\u0432\u043b\u0435\u043d\u0438\u0435 \u043f\u0430\u043b\u044c\u0446\u0435\u0432"},
        {"Wrist pitch","\u041d\u0430\u043a\u043b\u043e\u043d \u043a\u0438\u0441\u0442\u0438"},
        {"Wrist yaw","\u041f\u043e\u0432\u043e\u0440\u043e\u0442 \u043a\u0438\u0441\u0442\u0438"},
        {"Wrist roll","\u0412\u0440\u0430\u0449\u0435\u043d\u0438\u0435 \u043a\u0438\u0441\u0442\u0438"},
        {"Show second hand","\u041f\u043e\u043a\u0430\u0437\u044b\u0432\u0430\u0442\u044c \u0432\u0442\u043e\u0440\u0443\u044e \u0440\u0443\u043a\u0443"},
        {"Preferred Aim preset","\u0423\u0434\u043e\u0431\u043d\u044b\u0439 \u043f\u0440\u043e\u0444\u0438\u043b\u044c Aim"},
        {"RESTORE","\u0412\u041e\u0421\u0421\u0422\u0410\u041d\u041e\u0412\u0418\u0422\u042c"},
        {"Analog pedals","\u0410\u043d\u0430\u043b\u043e\u0433\u043e\u0432\u044b\u0435 \u043f\u0435\u0434\u0430\u043b\u0438"},
        {"Invert stick","\u0418\u043d\u0432\u0435\u0440\u0441\u0438\u044f \u0441\u0442\u0438\u043a\u0430"},
        {"Stick deadzone","\u041c\u0451\u0440\u0442\u0432\u0430\u044f \u0437\u043e\u043d\u0430 \u0441\u0442\u0438\u043a\u0430"},
        {"Grab reach","\u0420\u0430\u0434\u0438\u0443\u0441 \u0437\u0430\u0445\u0432\u0430\u0442\u0430"},
        {"Equipment reach","\u0420\u0430\u0434\u0438\u0443\u0441 \u0437\u0430\u0445\u0432\u0430\u0442\u0430 \u043f\u0440\u0435\u0434\u043c\u0435\u0442\u043e\u0432"},
        {"Extra equipment","\u0414\u043e\u043f. \u043e\u0431\u043e\u0440\u0443\u0434\u043e\u0432\u0430\u043d\u0438\u0435"},
        {"VR interactions","VR-\u0432\u0437\u0430\u0438\u043c\u043e\u0434\u0435\u0439\u0441\u0442\u0432\u0438\u044f"},
        {"Apply layout to","\u041e\u0431\u043b\u0430\u0441\u0442\u044c \u043d\u0430\u0441\u0442\u0440\u043e\u0435\u043a"},
        {"ALL WEAPONS","\u0412\u0421\u0401 \u041e\u0420\u0423\u0416\u0418\u0415"},
        {"INDIVIDUAL","\u0418\u041d\u0414\u0418\u0412\u0418\u0414\u0423\u0410\u041b\u042c\u041d\u041e"},
        {"Shared profile (same offsets)","\u041e\u0431\u0449\u0438\u0439 \u043f\u0440\u043e\u0444\u0438\u043b\u044c \u0441\u043c\u0435\u0449\u0435\u043d\u0438\u044f"},
        {"Equipment profile","\u041f\u0440\u043e\u0444\u0438\u043b\u044c \u043e\u0431\u043e\u0440\u0443\u0434\u043e\u0432\u0430\u043d\u0438\u044f"},
        {"Mount down","\u041e\u0440\u0443\u0436\u0438\u0435 \u0432\u043d\u0438\u0437"},
        {"Mount closer","\u041e\u0440\u0443\u0436\u0438\u0435 \u0431\u043b\u0438\u0436\u0435"},
        {"Ammo placement","\u041f\u043e\u043b\u043e\u0436\u0435\u043d\u0438\u0435 \u043f\u0430\u0442\u0440\u043e\u043d\u043e\u0432"},
        {"Independent","\u041d\u0435\u0437\u0430\u0432\u0438\u0441\u0438\u043c\u043e"},
        {"Linked","\u0421\u0432\u044f\u0437\u0430\u043d\u043e"},
        {"Ammo down","\u041f\u0430\u0442\u0440\u043e\u043d\u044b \u0432\u043d\u0438\u0437"},
        {"Ammo closer","\u041f\u0430\u0442\u0440\u043e\u043d\u044b \u0431\u043b\u0438\u0436\u0435"},
        {"Ammo right","\u041f\u0430\u0442\u0440\u043e\u043d\u044b \u0432\u043f\u0440\u0430\u0432\u043e"},
        {"Menu button","\u041a\u043d\u043e\u043f\u043a\u0430 \u043c\u0435\u043d\u044e"},
        {"Y (left)","Y (\u043b\u0435\u0432\u0430\u044f)"},
        {"B (right)","B (\u043f\u0440\u0430\u0432\u0430\u044f)"},
        {"UI pointer","\u0423\u043a\u0430\u0437\u0430\u0442\u0435\u043b\u044c \u043c\u0435\u043d\u044e"},
        {"Left trigger","\u041b\u0435\u0432\u044b\u0439 Trigger"},
        {"Right trigger","\u041f\u0440\u0430\u0432\u044b\u0439 Trigger"},
        {"Show VR hands","\u041f\u043e\u043a\u0430\u0437\u044b\u0432\u0430\u0442\u044c VR-\u0440\u0443\u043a\u0438"},
        {"Hide original hand","\u0421\u043a\u0440\u044b\u0432\u0430\u0442\u044c \u0441\u0442\u0430\u0440\u0443\u044e \u0440\u0443\u043a\u0443"},
        {"Spatial reticle","\u041f\u0440\u043e\u0441\u0442\u0440\u0430\u043d\u0441\u0442\u0432\u0435\u043d\u043d\u044b\u0439 \u043f\u0440\u0438\u0446\u0435\u043b"},
        {"Equipment layout","\u0421\u043c\u0435\u0449\u0435\u043d\u0438\u0435 \u043e\u0431\u043e\u0440\u0443\u0434\u043e\u0432\u0430\u043d\u0438\u044f"},
        {"Alternate cabin depth","\u0410\u043b\u044c\u0442\u0435\u0440\u043d\u0430\u0442\u0438\u0432\u043d\u0430\u044f \u0433\u043b\u0443\u0431\u0438\u043d\u0430"},
        {"Invert original pointer Y","\u0418\u043d\u0432\u0435\u0440\u0441\u0438\u044f \u0443\u043a\u0430\u0437\u0430\u0442\u0435\u043b\u044f \u043f\u043e Y"},
        {"BACK TO GAME MENU","\u041d\u0410\u0417\u0410\u0414 \u0412 \u041c\u0415\u041d\u042e \u0418\u0413\u0420\u042b"},
        {"ON","\u0412\u041a\u041b"},
        {"OFF","\u0412\u042b\u041a\u041b"},
        {"Revolver","\u0420\u0435\u0432\u043e\u043b\u044c\u0432\u0435\u0440"},
        {"Pump-action","\u041f\u043e\u043c\u043f\u043e\u0432\u044b\u0439 \u0434\u0440\u043e\u0431\u043e\u0432\u0438\u043a"},
        {"Automatic","\u0410\u0432\u0442\u043e\u043c\u0430\u0442\u0438\u0447\u0435\u0441\u043a\u043e\u0435"},
        {"Break-action","\u041f\u0435\u0440\u0435\u043b\u043e\u043c\u043d\u043e\u0435"},
        {"Sawed-off","\u041e\u0431\u0440\u0435\u0437"},
        {"All weapons","\u0412\u0441\u0451 \u043e\u0440\u0443\u0436\u0438\u0435"},
        {"New glove model","\u041d\u043e\u0432\u0430\u044f \u043c\u043e\u0434\u0435\u043b\u044c \u043f\u0435\u0440\u0447\u0430\u0442\u043e\u043a"},
        {"Collision vibration","\u0412\u0438\u0431\u0440\u0430\u0446\u0438\u044f \u043f\u0440\u0438 \u0441\u0442\u043e\u043b\u043a\u043d\u043e\u0432\u0435\u043d\u0438\u044f\u0445"},
        {"Shot vibration","\u0412\u0438\u0431\u0440\u0430\u0446\u0438\u044f \u043f\u0440\u0438 \u0432\u044b\u0441\u0442\u0440\u0435\u043b\u0430\u0445"},
        {"Cabin details","\u0414\u0435\u0442\u0430\u043b\u0438 \u0441\u0430\u043b\u043e\u043d\u0430"},
        {"Textured gear knob","\u041e\u0431\u044a\u0451\u043c\u043d\u0430\u044f \u0440\u0443\u0447\u043a\u0430 \u041a\u041f\u041f"},
        {"Shifter shaft","\u0421\u0442\u0435\u0440\u0436\u0435\u043d\u044c \u0440\u044b\u0447\u0430\u0433\u0430 \u041a\u041f\u041f"},
        {"3D cabin parts","\u041e\u0431\u044a\u0451\u043c\u043d\u044b\u0435 \u0434\u0435\u0442\u0430\u043b\u0438 \u0441\u0430\u043b\u043e\u043d\u0430"},
        {"Haptic feedback","\u0412\u0438\u0431\u0440\u0430\u0446\u0438\u044f \u043a\u043e\u043d\u0442\u0440\u043e\u043b\u043b\u0435\u0440\u043e\u0432"},
        {"Haptic strength","\u0421\u0438\u043b\u0430 \u0432\u0438\u0431\u0440\u0430\u0446\u0438\u0438"},
        {"Test vibration","\u041f\u0440\u043e\u0432\u0435\u0440\u043a\u0430 \u0432\u0438\u0431\u0440\u0430\u0446\u0438\u0438"},
        {"TEST","\u041f\u0420\u041e\u0412\u0415\u0420\u0418\u0422\u042c"},
        {"Visual only; grip unchanged","\u041c\u043e\u0434\u0435\u043b\u044c \u043d\u0435 \u043c\u0435\u043d\u044f\u0435\u0442 \u0437\u0430\u0445\u0432\u0430\u0442"},
        {"Clear VR","Clear VR"},
        {"Retro","\u0420\u0435\u0442\u0440\u043e"},
        {"Grip","Grip"},
        {"Aim","Aim"}
    };
    string Localize(string value){
        if(russianMenu==null||!russianMenu.Value)return value;
        string translated;
        if(RussianLabels.TryGetValue(value,out translated))return translated;
        if(value.StartsWith("> ")&&RussianLabels.TryGetValue(value.Substring(2),out translated))return "> "+translated;
        if(value.EndsWith(" cm"))return value.Substring(0,value.Length-3)+" \u0441\u043c";
        if(value.EndsWith(" m"))return value.Substring(0,value.Length-2)+" \u043c";
        if(value.EndsWith(" deg"))return value.Substring(0,value.Length-4)+"\u00b0";
        return value;
    }
    void ToggleMenuLanguage(){russianMenu.Value=!russianMenu.Value;settingsDirty=true;UpdateFooterLanguage();Logger.LogInfo("VR settings language="+(russianMenu.Value?"ru":"en"));}
    void UpdateFooterLanguage(){
        if(settingsFooterTexture==null||footerRussian==russianMenu.Value)return;
        using(var raster=new SettingsRaster(424,72,.53f,.09f)){
            raster.Rect(0,0,.53f,.09f,settingsButton);raster.Text(Localize("VR SETTINGS"),0,0,.033f,TextAnchor.MiddleCenter,Color.white);raster.Upload(settingsFooterTexture);
        }
        footerRussian=russianMenu.Value;
    }
    bool settingsOpen,settingsDirty=true,settingsFault;
    int settingsPage,settingsFamily=-1;
    GameObject settingsFooter;
    Material settingsPanelMat,settingsFooterMat;
    Texture2D settingsTexture,settingsFooterTexture;
    SettingsRaster settingsRaster;
    static readonly Color32 settingsBg=new Color32(15,24,35,255),settingsButton=new Color32(39,70,83,255);
    sealed class SettingHit {public Rect rect;public Action action;}
    readonly List<SettingHit> settingsHits=new List<SettingHit>();
    const float SettingsWidth=1.88f,SettingsHeight=1.26f;
    void ToggleVRSettings(){settingsOpen=!settingsOpen;settingsDirty=true;ReleaseMenuClick();menuClickArmed=false;Logger.LogInfo("VR settings open="+settingsOpen);}
    // Use the already verified desktop panel mesh and shader. Draw the custom UI into
    // an opaque texture; do not rely on stripped Unity text shaders or vertex tint.
    Material SettingsMaterial(Texture2D tex){
        var mat=new Material(menuMaterial);mat.name="HGVR settings raster";
        foreach(string prop in new[]{"_MainTex","_BaseMap","_EmissionMap"})if(mat.HasProperty(prop)){
            mat.SetTexture(prop,tex);mat.SetTextureScale(prop,settingsFlip.Value?new Vector2(1,-1):Vector2.one);mat.SetTextureOffset(prop,settingsFlip.Value?new Vector2(0,1):Vector2.zero);
        }
        if(mat.HasProperty("_Color"))mat.SetColor("_Color",Color.white);
        if(mat.IsKeywordEnabled("_EMISSION")){if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",Color.black);if(mat.HasProperty("_EmissionColor"))mat.SetColor("_EmissionColor",Color.white);}
        else if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",Color.white);
        return mat;
    }
    void ApplySettingsOrientation(){
        foreach(var mat in new[]{settingsPanelMat,settingsFooterMat})if(mat!=null)foreach(string prop in new[]{"_MainTex","_BaseMap","_EmissionMap"})if(mat.HasProperty(prop)){mat.SetTextureScale(prop,settingsFlip.Value?new Vector2(1,-1):Vector2.one);mat.SetTextureOffset(prop,settingsFlip.Value?new Vector2(0,1):Vector2.zero);}
    }
    void MakeSettingsUI(){
        if(settingsFooter!=null&&settingsPanelMat!=null&&settingsFooterMat!=null)return;
        settingsTexture=new Texture2D(1504,1008,TextureFormat.RGBA32,false);settingsTexture.name="HGVR settings texture";settingsTexture.filterMode=FilterMode.Bilinear;settingsTexture.wrapMode=TextureWrapMode.Clamp;
        settingsFooterTexture=new Texture2D(424,72,TextureFormat.RGBA32,false);settingsFooterTexture.name="HGVR settings footer";settingsFooterTexture.filterMode=FilterMode.Bilinear;settingsFooterTexture.wrapMode=TextureWrapMode.Clamp;
        footerRussian=null;UpdateFooterLanguage();
        settingsPanelMat=SettingsMaterial(settingsTexture);settingsFooterMat=SettingsMaterial(settingsFooterTexture);
        settingsFooter=MenuPrimitive(PrimitiveType.Quad,"HGVR_SettingsFooter",settingsFooterMat);settingsFooter.transform.localScale=new Vector3(.53f,.09f,1);
        Logger.LogInfo("VR settings raster initialized using "+settingsPanelMat.shader.name);
    }
    void SettingsQuad(float x,float y,float w,float h,Color32 color){settingsRaster.Rect(x,y,w,h,color);}
    void SettingsText(string text,float x,float y,float height,TextAnchor anchor,Color color){settingsRaster.Text(Localize(text),x,y,height,anchor,color);}
    void SettingsButton(float x,float y,float w,float h,string text,Action action){
        SettingsQuad(x,y,w,h,settingsButton);SettingsText(text,x,y,(w<.26f&&h<.07f?.025f:.032f),TextAnchor.MiddleCenter,Color.white);
        settingsHits.Add(new SettingHit{rect=new Rect(x-w/2,y-h/2,w,h),action=action});
    }
    float SettingsRowY(int row){return .355f-row*.108f;}
    void SettingsLabel(int row,string label){SettingsText(label,-.84f,SettingsRowY(row),.032f,TextAnchor.MiddleLeft,new Color(.85f,.93f,1f));}
    void SettingsValue(int row,string label,string value,Action minus,Action plus){
        SettingsLabel(row,label);float y=SettingsRowY(row);
        SettingsButton(.22f,y,.13f,.078f,"-",minus);SettingsText(value,.48f,y,.032f,TextAnchor.MiddleCenter,Color.white);SettingsButton(.74f,y,.13f,.078f,"+",plus);
    }
    void SettingsChoice(int row,string label,string value,Action action){SettingsLabel(row,label);SettingsButton(.48f,SettingsRowY(row),.65f,.078f,value,action);}
    string OnOff(bool value){return value?"ON":"OFF";}
    void SettingsToggle(int row,string label,ConfigEntry<bool> entry,Action after=null){SettingsChoice(row,label,OnOff(entry.Value),()=>{entry.Value=!entry.Value;if(after!=null)after();});}
    void SettingsNumber(int row,string label,ConfigEntry<float> entry,float step,float min,float max,float factor=1f,string suffix=""){
        SettingsValue(row,label,(entry.Value*factor).ToString("0.##")+suffix,()=>entry.Value=Mathf.Clamp(entry.Value-step,min,max),()=>entry.Value=Mathf.Clamp(entry.Value+step,min,max));
    }
    void SettingsScale(float factor){float old=worldScale.Value;float next=Mathf.Clamp(old*factor,.75f,6f);float ratio=old/next;seatX.Value*=ratio;seatY.Value*=ratio;seatZ.Value*=ratio;worldScale.Value=next;wheelProbeLogged=false;}
    void SettingsClear(){clearVR.Value=!clearVR.Value;RestoreQuality();qualityLogged=false;shaderProbeLogged=false;}
    void SettingsCenter(){RequestCenter("VR settings menu");menuAnchored=false;}
    LayoutProfile SettingsLayout(){var all=new[]{revolverProfile,pumpProfile,automaticProfile,breakProfile,sawedProfile};return EffectiveLayout(settingsFamily<0?(activeLayout??all[0]):all[settingsFamily]);}
    void SettingsNextFamily(){var all=new[]{revolverProfile,pumpProfile,automaticProfile,breakProfile,sawedProfile};int current=Array.IndexOf(all,SettingsLayout());settingsFamily=(current+1)%all.Length;}
    void SettingsBuild(){
        settingsRaster=new SettingsRaster(settingsTexture.width,settingsTexture.height,SettingsWidth,SettingsHeight);
        try {
        settingsHits.Clear();SettingsQuad(0,0,SettingsWidth,SettingsHeight,settingsBg);
        SettingsText("HALF GRIP  /  VR SETTINGS",-.84f,.55f,.036f,TextAnchor.MiddleLeft,Color.white);
        SettingsButton(.67f,.55f,.34f,.068f,russianMenu.Value?"RU / EN":"EN / RU",ToggleMenuLanguage);
        string[] names={"VIEW","HANDS","DRIVING","ITEMS","HELP","COMFORT","DEVICES","COLOR"};
        for(int i=0;i<names.Length;i++){int page=i==7?9:i;SettingsButton(-.80f+i*.228f,.456f,.222f,.068f,(settingsPage==page?"> ":"")+names[i],()=>settingsPage=page);}
        switch(settingsPage){
            case 0:
                SettingsChoice(0,"Graphics",clearVR.Value?"Clear VR":"Retro",SettingsClear);
                SettingsValue(1,"World scale",worldScale.Value.ToString("0.00"),()=>SettingsScale(1f/1.1f),()=>SettingsScale(1.1f));
                SettingsNumber(2,"Seat left / right",seatX,.01f,-.5f,.5f,100," cm");SettingsNumber(3,"Seat height",seatY,.01f,-.5f,.5f,100," cm");SettingsNumber(4,"Seat back / forward",seatZ,.01f,-.5f,.5f,100," cm");
                SettingsChoice(5,"Recenter head","RECENTER",SettingsCenter);SettingsToggle(6,"Center pitch & roll",fullCenter,()=>RequestCenter("VR settings center type"));SettingsChoice(7,"Drone camera settings","OPEN",()=>settingsPage=7);break;
            case 1:
                SettingsChoice(0,"Dominant hand",leftHanded.Value?"Left":"Right",()=>{leftHanded.Value=!leftHanded.Value;ResetPedals();StopVehicleGrip("settings hand changed");});
                SettingsChoice(1,"Finger direction",useAimDirection.Value?"Aim":"Grip",()=>useAimDirection.Value=!useAimDirection.Value);
                SettingsNumber(2,"Wrist pitch",ActivePitch(),1,-180,180,1," deg");SettingsNumber(3,"Wrist yaw",ActiveYaw(),1,-180,180,1," deg");SettingsNumber(4,"Wrist roll",ActiveRoll(),1,-180,180,1," deg");
                SettingsToggle(5,"Show second hand",showSecondHand);SettingsChoice(6,"Preferred Aim preset","RESTORE",()=>{useAimDirection.Value=true;aimPitch.Value=10;aimYaw.Value=-5;aimRoll.Value=-85;});break;
            case 2:
                SettingsToggle(0,"Analog pedals",vrPedals,ResetPedals);SettingsToggle(1,"Invert stick",invertStick,ResetPedals);SettingsNumber(2,"Stick deadzone",pedalDeadzone,.025f,.05f,.4f,100," %");
                SettingsNumber(3,"Grab reach",gripReach,.01f,.03f,.20f,100," cm");SettingsNumber(4,"Equipment reach",weaponReach,.01f,.05f,.30f,100," cm");SettingsToggle(5,"Extra equipment",extraEquipment);SettingsToggle(6,"VR interactions",vehicleGrip);SettingsToggle(7,"Drone stick steering",droneStick,ResetPedals);break;
            case 3:
                var p=SettingsLayout();SettingsChoice(0,"Apply layout to",sharedEquipmentLayout.Value?"ALL WEAPONS":"INDIVIDUAL",ToggleSharedLayout);
                if(sharedEquipmentLayout.Value)SettingsLabel(1,"Shared profile (same offsets)");else SettingsChoice(1,"Equipment profile",p.name,SettingsNextFamily);
                SettingsNumber(2,"Mount down",p.down,.025f,-.20f,.40f,100," cm");SettingsNumber(3,"Mount closer",p.back,.025f,-.20f,.40f,100," cm");SettingsChoice(4,"Ammo placement",p.ammoEnabled.Value?"Independent":"Linked",()=>p.ammoEnabled.Value=!p.ammoEnabled.Value);
                SettingsNumber(5,"Ammo down",p.ammoDown,.025f,-.40f,.40f,100," cm");SettingsNumber(6,"Ammo closer",p.ammoBack,.025f,-.30f,.40f,100," cm");SettingsNumber(7,"Ammo right",p.ammoRight,.025f,-.35f,.35f,100," cm");break;
            case 4:
                SettingsChoice(0,"Menu button",MenuHand()==0?"Y (left)":"B (right)",()=>{menuOnDominant.Value=!menuOnDominant.Value;menuButtonArmed=false;});SettingsChoice(1,"UI pointer",PointerHand()==0?"Left trigger":"Right trigger",()=>{pointerOnSecondary.Value=!pointerOnSecondary.Value;menuClickArmed=false;});
                SettingsToggle(2,"Show VR hands",showHands);SettingsToggle(3,"Hide original hand",hideMouseHand);SettingsToggle(4,"Spatial reticle",vrReticle);SettingsToggle(5,"Equipment layout",SettingsLayout().enabled);SettingsToggle(6,"Alternate cabin depth",proxyOverlay);SettingsToggle(7,"Invert original pointer Y",menuPointerInvert);break;
            case 6: SettingsDevicePage();break;
            case 7: SettingsDroneCameraPage();break;
            case 9: SettingsColorPage();break;
            case 8:
                SettingsChoice(0,"Cabin details","BACK",()=>settingsPage=5);
                SettingsToggle(1,"3D cabin parts",volumetricCabin);SettingsToggle(2,"Shifter shaft",shifterRod);SettingsToggle(3,"Textured gear knob",texturedGearKnob);break;
            default:
                SettingsToggle(0,"New glove model",newGloveModel,ResetTrackedHands);
                SettingsToggle(1,"Haptic feedback",enableHaptics);
                SettingsNumber(2,"Haptic strength",hapticStrength,.1f,0f,1f,100," %");
                SettingsChoice(3,"Test vibration","TEST",()=>PulseHaptic(PointerHand(),.7f,120));
                SettingsToggle(4,"Pixel glove fabric",pixelGloves,ResetTrackedHands);
                SettingsToggle(5,"Collision vibration",impactHaptics);SettingsToggle(6,"Shot vibration",shotHaptics);SettingsChoice(7,"Cabin details","OPEN",()=>settingsPage=8);break;
        }
        SettingsButton(0,-.52f,.75f,.08f,"BACK TO GAME MENU",ToggleVRSettings);
        settingsRaster.Upload(settingsTexture);settingsDirty=false;
        Logger.LogInfo("VR settings raster uploaded page="+settingsPage+" buttons="+settingsHits.Count);
        } finally {settingsRaster.Dispose();settingsRaster=null;}
    }
    void UpdateSettingsUI(float w,float h){
        MakeSettingsUI();settingsFooter.transform.localPosition=new Vector3(0,-h/2-.078f,1.65f);settingsFooter.SetActive(!settingsOpen);
        if(settingsOpen&&settingsDirty)SettingsBuild();
        menuPanel.SetActive(true);menuPanel.GetComponent<Renderer>().sharedMaterial=settingsOpen?settingsPanelMat:menuMaterial;
        if(settingsOpen)menuPanel.transform.localScale=new Vector3(SettingsWidth,SettingsHeight,1);
    }
    bool HandleSettingsPointer(Vector3 hit,float trigger,float height){
        bool footer=!settingsOpen&&Mathf.Abs(hit.x)<.265f&&Mathf.Abs(hit.y+height/2+.078f)<.045f;
        if(!settingsOpen&&!footer)return false;
        ReleaseMenuClick();
        bool inPanel=settingsOpen&&Mathf.Abs(hit.x)<SettingsWidth/2&&Mathf.Abs(hit.y)<SettingsHeight/2;
        if(inPanel||footer){menuDot.transform.position=hit-Vector3.forward*.018f;menuDot.SetActive(true);menuRay.SetPosition(1,menuDot.transform.position);menuRay.enabled=true;}
        if(trigger>.65f&&menuClickArmed){menuClickArmed=false;if(footer){ToggleVRSettings();return true;}if(inPanel){foreach(var entry in settingsHits){if(entry.rect.Contains(new Vector2(hit.x,settingsFlip.Value?-hit.y:hit.y))){StopVehicleGrip("VR settings");ResetPedals();entry.action();Config.Save();settingsDirty=true;break;}}}}
        return true;
    }
    void ResetSettingsUI(){
        if(menuPanel!=null&&menuMaterial!=null)menuPanel.GetComponent<Renderer>().sharedMaterial=menuMaterial;
        if(settingsFooter!=null){settingsFooter.SetActive(false);Destroy(settingsFooter);}settingsFooter=null;
        if(settingsPanelMat!=null)Destroy(settingsPanelMat);if(settingsFooterMat!=null)Destroy(settingsFooterMat);
        if(settingsTexture!=null)Destroy(settingsTexture);if(settingsFooterTexture!=null)Destroy(settingsFooterTexture);
        settingsPanelMat=settingsFooterMat=null;settingsTexture=settingsFooterTexture=null;footerRussian=null;
        settingsHits.Clear();settingsOpen=false;settingsDirty=true;settingsFault=false;settingsFamily=-1;
    }
    // Windows GDI rasterizes text with an installed OS font. No external font or shader asset.
    // A top-down DIB is explicitly converted to bottom-up, opaque RGBA for Unity.
    sealed class SettingsRaster : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct BitmapHeader {public uint size;public int width,height;public ushort planes,bits;public uint compression,imageSize;public int xppm,yppm;public uint used,important;}
        [StructLayout(LayoutKind.Sequential)] struct R {public int left,top,right,bottom;}
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapHeader info,uint usage,out IntPtr bits,IntPtr section,uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("user32.dll")] static extern int FillRect(IntPtr dc,ref R rect,IntPtr brush);
        [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc,int mode);
        [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc,uint color);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern IntPtr CreateFontW(int height,int width,int escapement,int orientation,int weight,uint italic,uint underline,uint strike,uint charset,uint outPrecision,uint clipPrecision,uint quality,uint pitch,string face);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int DrawTextW(IntPtr dc,string text,int len,ref R rect,uint format);
        readonly int w,h;readonly float worldW,worldH;IntPtr dc,bitmap,bits,oldBitmap;
        public SettingsRaster(int width,int height,float ww,float wh){
            w=width;h=height;worldW=ww;worldH=wh;
            try{dc=CreateCompatibleDC(IntPtr.Zero);if(dc==IntPtr.Zero)throw new Exception("GDI CreateCompatibleDC failed");
                var info=new BitmapHeader{size=40,width=w,height=-h,planes=1,bits=32};
                bitmap=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if(bitmap==IntPtr.Zero||bits==IntPtr.Zero)throw new Exception("GDI CreateDIBSection failed");
                oldBitmap=SelectObject(dc,bitmap);if(oldBitmap==IntPtr.Zero||oldBitmap==new IntPtr(-1))throw new Exception("GDI SelectObject failed");SetBkMode(dc,1);
            }catch{Dispose();throw;}
        }
        int X(float x){return Mathf.RoundToInt((x/worldW+.5f)*w);}
        int Y(float y){return Mathf.RoundToInt((.5f-y/worldH)*h);}
        static uint RGB(Color32 c){return (uint)(c.r|(c.g<<8)|(c.b<<16));}
        public void Rect(float x,float y,float width,float height,Color32 color){
            var r=new R{left=X(x-width/2),right=X(x+width/2),top=Y(y+height/2),bottom=Y(y-height/2)};
            var brush=CreateSolidBrush(RGB(color));if(brush==IntPtr.Zero)throw new Exception("GDI brush failed");try{if(FillRect(dc,ref r,brush)==0)throw new Exception("GDI FillRect failed");}finally{DeleteObject(brush);}
        }
        public void Text(string value,float x,float y,float height,TextAnchor anchor,Color color){
            int px=Mathf.Max(12,Mathf.RoundToInt(height/worldH*h));bool left=anchor==TextAnchor.MiddleLeft;
            var r=new R{left=left?X(x):0,right=left?w:2*X(x),top=Y(y)-px,bottom=Y(y)+px};
            if(!left){int mid=X(x),half=Mathf.Min(mid,w-mid);r.left=mid-half;r.right=mid+half;}
            var font=CreateFontW(-px,0,0,0,500,0,0,0,1,0,0,4,0,"Segoe UI");if(font==IntPtr.Zero)throw new Exception("GDI font failed");
            var old=SelectObject(dc,font);try{if(old==IntPtr.Zero||old==new IntPtr(-1))throw new Exception("GDI select font failed");SetTextColor(dc,RGB((Color32)color));if(DrawTextW(dc,value,value.Length,ref r,(left?0u:1u)|4u|32u|2048u|256u)==0)throw new Exception("GDI DrawText failed");}finally{if(old!=IntPtr.Zero&&old!=new IntPtr(-1))SelectObject(dc,old);DeleteObject(font);}
        }
        public void Upload(Texture2D tex){
            GdiFlush();var raw=new byte[w*h*4];Marshal.Copy(bits,raw,0,raw.Length);var rgba=new byte[raw.Length];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){int s=(y*w+x)*4,d=((h-1-y)*w+x)*4;rgba[d]=raw[s+2];rgba[d+1]=raw[s+1];rgba[d+2]=raw[s];rgba[d+3]=255;}
            tex.LoadRawTextureData(rgba);tex.Apply(false,false);
        }
        public void Dispose(){if(dc!=IntPtr.Zero&&oldBitmap!=IntPtr.Zero&&oldBitmap!=new IntPtr(-1))SelectObject(dc,oldBitmap);if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(dc!=IntPtr.Zero)DeleteDC(dc);dc=bitmap=bits=oldBitmap=IntPtr.Zero;}
    }
}
}
