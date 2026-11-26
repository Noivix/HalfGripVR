// Half Grip-specific experimental D3D11/OpenXR transport. No injection library.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <d3dcompiler.h>
#include <cmath>
#pragma comment(lib,"d3dcompiler.lib")
#define XR_NO_PROTOTYPES
#define XR_USE_PLATFORM_WIN32
#define XR_USE_GRAPHICS_API_D3D11
#include <openxr/openxr.h>
#include <openxr/openxr_platform.h>
#include <mutex>
#include <vector>
#include <cstring>
#include <cstdio>
#include <algorithm>
#define API extern "C" __declspec(dllexport)
#define FNS(X) X(xrDestroyInstance) X(xrGetSystem) X(xrEnumerateViewConfigurationViews) X(xrGetD3D11GraphicsRequirementsKHR) X(xrCreateSession) X(xrDestroySession) X(xrEnumerateReferenceSpaces) X(xrCreateReferenceSpace) X(xrDestroySpace) X(xrEnumerateSwapchainFormats) X(xrCreateSwapchain) X(xrDestroySwapchain) X(xrEnumerateSwapchainImages) X(xrPollEvent) X(xrBeginSession) X(xrEndSession) X(xrRequestExitSession) X(xrWaitFrame) X(xrBeginFrame) X(xrLocateViews) X(xrAcquireSwapchainImage) X(xrWaitSwapchainImage) X(xrReleaseSwapchainImage) X(xrEndFrame)
#define INPUT_FNS(X) X(xrStringToPath) X(xrCreateActionSet) X(xrDestroyActionSet) X(xrCreateAction) X(xrSuggestInteractionProfileBindings) X(xrAttachSessionActionSets) X(xrCreateActionSpace) X(xrSyncActions) X(xrGetActionStatePose) X(xrGetActionStateFloat) X(xrGetActionStateBoolean) X(xrGetActionStateVector2f) X(xrLocateSpace)
#define DECL(n) static PFN_##n n=nullptr;
FNS(DECL)
INPUT_FNS(DECL)
static PFN_xrGetInstanceProcAddr gpa=nullptr;
static XrInstance inst=XR_NULL_HANDLE; static XrSystemId sys=XR_NULL_SYSTEM_ID;
static XrSession session=XR_NULL_HANDLE; static XrSpace space=XR_NULL_HANDLE;
static XrSwapchain chains[2]={}; static std::vector<XrSwapchainImageD3D11KHR> images[2];
static ID3D11Texture2D* textures[2]={}; static ID3D11Device* device=nullptr;
static ID3D11DeviceContext* ctx=nullptr; static HMODULE loader=nullptr;
static XrView views[2]={{XR_TYPE_VIEW},{XR_TYPE_VIEW}}; static XrFrameState frame={XR_TYPE_FRAME_STATE};
static int sentFrames=0,emptyFrames=0,errorFrames=0;static bool fatalFrame=false;
static bool running=false, pending=false, visible=false, stopping=false, stopRequested=false, exitSent=false, stopDone=false; static int width=0,height=0;
static XrSessionState state=XR_SESSION_STATE_UNKNOWN; static std::mutex guard; static char status[512]="Not initialized";
static void msg(const char* x){strncpy_s(status,x,_TRUNCATE);}
static bool ok(XrResult r,const char* call){if(XR_FAILED(r)){sprintf_s(status,"%s failed: %d",call,(int)r);return false;} return true;}
#define CHECK(x) if(!ok((x),#x))return 0;
// Input is optional: an unsupported profile or input error must not stop stereo.
static XrActionSet handSet=XR_NULL_HANDLE;
static XrAction gripPose=XR_NULL_HANDLE, squeezeAction=XR_NULL_HANDLE, triggerAction=XR_NULL_HANDLE, stickAction=XR_NULL_HANDLE;
static PFN_xrApplyHapticFeedback applyHaptic=nullptr;
static XrAction hapticAction=XR_NULL_HANDLE;
static XrAction menuAction=XR_NULL_HANDLE; static float menuData[4]={}; // active, pressed per hand
static XrAction aimPose=XR_NULL_HANDLE; static XrSpace aimSpaces[2]={};
static float aimData[10]={}; // valid and orientation XYZW, per hand
static float stickData[6]={}; // active, X, Y for each hand
static XrPath handPaths[2]={}; static XrSpace handSpaces[2]={};
static bool inputReady=false; static float handData[20]={};
static char inputStatus[256]="Input not initialized";
static int inputSamples=0,inputErrors=0;
static bool inputOk(XrResult r,const char* where){
 if(XR_FAILED(r)){sprintf_s(inputStatus,"%s: %d",where,(int)r);inputErrors++;return false;}return true;
}
static bool makeAction(XrAction& action,XrActionType type,const char* name,const char* label){
 XrActionCreateInfo a={XR_TYPE_ACTION_CREATE_INFO};a.actionType=type;
 strcpy_s(a.actionName,name);strcpy_s(a.localizedActionName,label);a.countSubactionPaths=2;a.subactionPaths=handPaths;
 return inputOk(xrCreateAction(handSet,&a,&action),"create action");
}
static bool suggestProfile(const char* profile,const char* squeeze,const char* trigger,const char* stick,bool withAim=true,bool withMenu=true,bool withHaptic=true){
 XrPath p=XR_NULL_PATH;if(!inputOk(xrStringToPath(inst,profile,&p),"profile path"))return false;
 std::vector<XrActionSuggestedBinding> bindings;
 for(int i=0;i<2;i++){
  const char* base=i?"/user/hand/right":"/user/hand/left";
  const char* suffixes[]={"/input/grip/pose",squeeze,trigger,stick,withAim?"/input/aim/pose":nullptr,(withMenu&&strcmp(profile,"/interaction_profiles/oculus/touch_controller")==0)?(i?"/input/b/click":"/input/y/click"):(withMenu&&strcmp(profile,"/interaction_profiles/valve/index_controller")==0?"/input/b/click":nullptr),withHaptic?"/output/haptic":nullptr};XrAction actions[]={gripPose,squeezeAction,triggerAction,stickAction,aimPose,menuAction,hapticAction};
  for(int j=0;j<7;j++){if(!suffixes[j]||!actions[j])continue;char path[XR_MAX_PATH_LENGTH];sprintf_s(path,"%s%s",base,suffixes[j]);XrPath v=XR_NULL_PATH;
   if(!inputOk(xrStringToPath(inst,path,&v),"binding path"))return false;bindings.push_back({actions[j],v});}
 }
 XrInteractionProfileSuggestedBinding b={XR_TYPE_INTERACTION_PROFILE_SUGGESTED_BINDING};b.interactionProfile=p;b.countSuggestedBindings=(uint32_t)bindings.size();b.suggestedBindings=bindings.data();
 XrResult result=xrSuggestInteractionProfileBindings(inst,&b);
 if(XR_FAILED(result)&&withHaptic&&hapticAction)return suggestProfile(profile,squeeze,trigger,stick,withAim,withMenu,false);
 return inputOk(result,profile);
}
static void initInput(){
 #define INPUT_LOAD(n) if(!inputOk(gpa(inst,#n,(PFN_xrVoidFunction*)&n),#n)||!n)return;
 INPUT_FNS(INPUT_LOAD)
 #undef INPUT_LOAD
 if(!inputOk(xrStringToPath(inst,"/user/hand/left",&handPaths[0]),"left path")||!inputOk(xrStringToPath(inst,"/user/hand/right",&handPaths[1]),"right path"))return;
 XrActionSetCreateInfo set={XR_TYPE_ACTION_SET_CREATE_INFO};strcpy_s(set.actionSetName,"hgvr_hands");strcpy_s(set.localizedActionSetName,"Half Grip VR Hands");
 if(!inputOk(xrCreateActionSet(inst,&set,&handSet),"create action set"))return;
 if(!makeAction(gripPose,XR_ACTION_TYPE_POSE_INPUT,"grip_pose","Hand pose")||!makeAction(squeezeAction,XR_ACTION_TYPE_FLOAT_INPUT,"squeeze","Grip")||!makeAction(triggerAction,XR_ACTION_TYPE_FLOAT_INPUT,"trigger","Trigger"))return;
 // Quest Touch (also Quest 3 via VDXR), Index, and portable pose-only fallback.
 bool stickCreated=makeAction(stickAction,XR_ACTION_TYPE_VECTOR2F_INPUT,"thumbstick","Driving thumbstick");
 makeAction(aimPose,XR_ACTION_TYPE_POSE_INPUT,"aim_pose","Controller direction");
 makeAction(menuAction,XR_ACTION_TYPE_BOOLEAN_INPUT,"menu_button","Pause or back");
 if(XR_SUCCEEDED(gpa(inst,"xrApplyHapticFeedback",(PFN_xrVoidFunction*)&applyHaptic))&&applyHaptic){
  // Optional output action; failure must not block stereo or input.
  XrActionCreateInfo a={XR_TYPE_ACTION_CREATE_INFO};a.actionType=XR_ACTION_TYPE_VIBRATION_OUTPUT;
  strcpy_s(a.actionName,"haptic");strcpy_s(a.localizedActionName,"Controller vibration");a.countSubactionPaths=2;a.subactionPaths=handPaths;
  if(XR_FAILED(xrCreateAction(handSet,&a,&hapticAction)))hapticAction=XR_NULL_HANDLE;
 }
 bool touch=suggestProfile("/interaction_profiles/oculus/touch_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr);
 if(!touch)touch=suggestProfile("/interaction_profiles/oculus/touch_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr,true,false);
 if(!touch)touch=suggestProfile("/interaction_profiles/oculus/touch_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr,false,false);
 if(!touch&&stickCreated)touch=suggestProfile("/interaction_profiles/oculus/touch_controller","/input/squeeze/value","/input/trigger/value",nullptr,false,false);
 bool index=suggestProfile("/interaction_profiles/valve/index_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr);
 if(!index)index=suggestProfile("/interaction_profiles/valve/index_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr,true,false);
 if(!index)index=suggestProfile("/interaction_profiles/valve/index_controller","/input/squeeze/value","/input/trigger/value",stickCreated?"/input/thumbstick":nullptr,false,false);
 if(!index&&stickCreated)index=suggestProfile("/interaction_profiles/valve/index_controller","/input/squeeze/value","/input/trigger/value",nullptr,false,false);
 bool simple=suggestProfile("/interaction_profiles/khr/simple_controller",nullptr,nullptr,nullptr);
 if(!simple)simple=suggestProfile("/interaction_profiles/khr/simple_controller",nullptr,nullptr,nullptr,false,false);
 if(!touch&&!index&&!simple)return;
 for(int i=0;i<2;i++){XrActionSpaceCreateInfo a={XR_TYPE_ACTION_SPACE_CREATE_INFO};a.action=gripPose;a.subactionPath=handPaths[i];a.poseInActionSpace.orientation.w=1;
  if(!inputOk(xrCreateActionSpace(session,&a,&handSpaces[i]),"create hand space"))return;}
 if(aimPose)for(int i=0;i<2;i++){XrActionSpaceCreateInfo a={XR_TYPE_ACTION_SPACE_CREATE_INFO};a.action=aimPose;a.subactionPath=handPaths[i];a.poseInActionSpace.orientation.w=1;
  if(!inputOk(xrCreateActionSpace(session,&a,&aimSpaces[i]),"create aim space"))aimSpaces[i]=XR_NULL_HANDLE;}
 XrSessionActionSetsAttachInfo attach={XR_TYPE_SESSION_ACTION_SETS_ATTACH_INFO};attach.countActionSets=1;attach.actionSets=&handSet;
 if(!inputOk(xrAttachSessionActionSets(session,&attach),"attach actions"))return;
 inputReady=true;sprintf_s(inputStatus,"Actions attached; Touch=%d Index=%d Simple=%d",(int)touch,(int)index,(int)simple);
}
static float analog(XrAction action,int i){
 XrActionStateGetInfo a={XR_TYPE_ACTION_STATE_GET_INFO};a.action=action;a.subactionPath=handPaths[i];XrActionStateFloat value={XR_TYPE_ACTION_STATE_FLOAT};
 if(!inputOk(xrGetActionStateFloat(session,&a,&value),"read analog")||!value.isActive)return 0.f;
 return std::max(0.f,std::min(1.f,value.currentState));
}
static void sampleInput(){
 if(!inputReady||state!=XR_SESSION_STATE_FOCUSED)return;
 XrActiveActionSet active={};active.actionSet=handSet;active.subactionPath=XR_NULL_PATH;
 XrActionsSyncInfo sync={XR_TYPE_ACTIONS_SYNC_INFO};sync.countActiveActionSets=1;sync.activeActionSets=&active;
 XrResult result=xrSyncActions(session,&sync);if(result==XR_SESSION_NOT_FOCUSED||!inputOk(result,"sync actions"))return;
 inputSamples++;
 for(int i=0;i<2;i++){
  if(menuAction){XrActionStateGetInfo a={XR_TYPE_ACTION_STATE_GET_INFO};a.action=menuAction;a.subactionPath=handPaths[i];XrActionStateBoolean value={XR_TYPE_ACTION_STATE_BOOLEAN};
   if(inputOk(xrGetActionStateBoolean(session,&a,&value),"read menu button")&&value.isActive){menuData[i*2]=1;menuData[i*2+1]=value.currentState?1.f:0.f;}}
  // Read axes independently of pose validity: an occluded controller can still have live buttons.
  if(stickAction){XrActionStateGetInfo a={XR_TYPE_ACTION_STATE_GET_INFO};a.action=stickAction;a.subactionPath=handPaths[i];XrActionStateVector2f value={XR_TYPE_ACTION_STATE_VECTOR2F};
   if(inputOk(xrGetActionStateVector2f(session,&a,&value),"read stick")&&value.isActive){stickData[i*3]=1;stickData[i*3+1]=value.currentState.x;stickData[i*3+2]=value.currentState.y;}}
  if(aimPose&&aimSpaces[i]){
   XrActionStateGetInfo aa={XR_TYPE_ACTION_STATE_GET_INFO};aa.action=aimPose;aa.subactionPath=handPaths[i];XrActionStatePose ap={XR_TYPE_ACTION_STATE_POSE};
   if(inputOk(xrGetActionStatePose(session,&aa,&ap),"read aim pose")&&ap.isActive){
    XrSpaceLocation al={XR_TYPE_SPACE_LOCATION};const XrSpaceLocationFlags af=XR_SPACE_LOCATION_ORIENTATION_VALID_BIT|XR_SPACE_LOCATION_ORIENTATION_TRACKED_BIT;
    if(inputOk(xrLocateSpace(aimSpaces[i],space,frame.predictedDisplayTime,&al),"locate aim")&&(al.locationFlags&af)==af){
     float* d=aimData+i*5;d[0]=1;d[1]=al.pose.orientation.x;d[2]=al.pose.orientation.y;d[3]=al.pose.orientation.z;d[4]=al.pose.orientation.w;
    }
   }
  }
  float* p=handData+i*10;XrActionStateGetInfo a={XR_TYPE_ACTION_STATE_GET_INFO};a.action=gripPose;a.subactionPath=handPaths[i];XrActionStatePose pose={XR_TYPE_ACTION_STATE_POSE};
  if(!inputOk(xrGetActionStatePose(session,&a,&pose),"read hand pose")||!pose.isActive)continue;
  XrSpaceLocation loc={XR_TYPE_SPACE_LOCATION};if(!inputOk(xrLocateSpace(handSpaces[i],space,frame.predictedDisplayTime,&loc),"locate hand"))continue;
  const XrSpaceLocationFlags required=XR_SPACE_LOCATION_POSITION_VALID_BIT|XR_SPACE_LOCATION_ORIENTATION_VALID_BIT|XR_SPACE_LOCATION_POSITION_TRACKED_BIT|XR_SPACE_LOCATION_ORIENTATION_TRACKED_BIT;
  if((loc.locationFlags&required)!=required)continue;
  p[0]=1;p[1]=loc.pose.position.x;p[2]=loc.pose.position.y;p[3]=loc.pose.position.z;p[4]=loc.pose.orientation.x;p[5]=loc.pose.orientation.y;p[6]=loc.pose.orientation.z;p[7]=loc.pose.orientation.w;p[8]=analog(squeezeAction,i);p[9]=analog(triggerAction,i);
 }
}
API int HG_PulseHaptic(int hand,float amplitude,int milliseconds){
 std::lock_guard<std::mutex> l(guard);
 if(hand<0||hand>1||!inputReady||!running||stopping||stopRequested||state!=XR_SESSION_STATE_FOCUSED||!hapticAction||!applyHaptic)return 0;
 XrHapticActionInfo info={XR_TYPE_HAPTIC_ACTION_INFO};info.action=hapticAction;info.subactionPath=handPaths[hand];
 XrHapticVibration vibration={XR_TYPE_HAPTIC_VIBRATION};vibration.amplitude=std::max(0.f,std::min(1.f,amplitude));vibration.frequency=XR_FREQUENCY_UNSPECIFIED;vibration.duration=(XrDuration)std::max(10,std::min(200,milliseconds))*1000000;
 XrResult result=applyHaptic(session,&info,(const XrHapticBaseHeader*)&vibration);
 return result==XR_SUCCESS?1:(XR_FAILED(result)?(int)result:0);
}
API int HG_GetMenu(float* data,int count){std::lock_guard<std::mutex> l(guard);if(!data||count<4)return 0;memcpy(data,menuData,sizeof(menuData));return inputReady&&menuAction?1:0;}
API int HG_GetHands(float* data,int count){std::lock_guard<std::mutex> l(guard);if(!data||count<20)return 0;memcpy(data,handData,sizeof(handData));return inputReady?1:0;}
API int HG_GetAim(float* data,int count){std::lock_guard<std::mutex> l(guard);if(!data||count<10)return 0;memcpy(data,aimData,sizeof(aimData));return inputReady&&aimPose?1:0;}
API int HG_GetSticks(float* data,int count){std::lock_guard<std::mutex> l(guard);if(!data||count<6)return 0;memcpy(data,stickData,sizeof(stickData));return inputReady&&stickAction?1:0;}
API void HG_InputStatus(char* out,int n,int* samples,int* errors){std::lock_guard<std::mutex> l(guard);if(n>0)strncpy_s(out,n,inputStatus,_TRUNCATE);*samples=inputSamples;*errors=inputErrors;}

// Optional final-eye color pass. All resources are owned by this bridge.
// Raw RGBA8 copies preserve the existing swapchain contract and avoid implicit sRGB conversions.
static char runtimeName[XR_MAX_RUNTIME_NAME_SIZE]="Unknown";
static char colorStatus[256]="Bypass";
static float colorGamma=1.f,colorBrightness=0.f,colorContrast=1.f;
static bool colorSRGB=false,colorFailed=false;
static ID3D11DeviceContext* colorDeferred=nullptr;
static ID3D11Texture2D *colorInput=nullptr,*colorOutput=nullptr;
static ID3D11ShaderResourceView* colorSRV=nullptr;
static ID3D11RenderTargetView* colorRTV=nullptr;
static ID3D11VertexShader* colorVS=nullptr;
static ID3D11PixelShader* colorPS=nullptr;
static ID3D11Buffer* colorCB=nullptr;
static ID3D11RasterizerState* colorRaster=nullptr;
static ID3D11BlendState* colorBlend=nullptr;
static ID3D11DepthStencilState* colorDepth=nullptr;
template<class T> static void colorRelease(T*& p){if(p){p->Release();p=nullptr;}}
static void releaseColor(){
 colorRelease(colorDeferred);colorRelease(colorSRV);colorRelease(colorRTV);colorRelease(colorInput);colorRelease(colorOutput);
 colorRelease(colorVS);colorRelease(colorPS);colorRelease(colorCB);colorRelease(colorRaster);colorRelease(colorBlend);colorRelease(colorDepth);
 colorFailed=false;strcpy_s(colorStatus,"Bypass");
}
static bool colorCheck(HRESULT hr,const char* label){
 if(SUCCEEDED(hr))return true;sprintf_s(colorStatus,"Color pass %s failed: 0x%08X; original frames retained",label,(unsigned)hr);colorFailed=true;return false;
}
static const char colorShader[]=R"HLSL(
cbuffer Correction : register(b0) { float invGamma; float brightness; float contrast; float encodeSRGB; };
Texture2D<float4> inputEye : register(t0);
float4 VS(uint id:SV_VertexID):SV_Position {
 float2 p=float2((id<<1)&2,id&2);return float4(p*float2(2,-2)+float2(-1,1),0,1);
}
float4 PS(float4 pos:SV_Position):SV_Target {
 float4 src=inputEye.Load(int3(int2(pos.xy),0));
 float3 c=saturate(src.rgb);
 if(encodeSRGB>0.5){float3 hi=1.055*pow(c,1.0/2.4)-0.055;float3 lo=12.92*c;c=lerp(lo,hi,step(0.0031308,c));}
 c=pow(saturate(c),invGamma);
 c=saturate((c-0.5)*contrast+0.5+brightness);
 return float4(c,src.a);
}
)HLSL";
static bool initColor(){
 if(colorFailed)return false;if(colorDeferred)return true;
 ID3DBlob *vs=nullptr,*ps=nullptr,*err=nullptr;
 HRESULT hr=D3DCompile(colorShader,sizeof(colorShader)-1,"HGVRColor",nullptr,nullptr,"VS","vs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&vs,&err);colorRelease(err);
 if(!colorCheck(hr,"vertex shader compile")){colorRelease(vs);return false;}
 hr=D3DCompile(colorShader,sizeof(colorShader)-1,"HGVRColor",nullptr,nullptr,"PS","ps_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&ps,&err);colorRelease(err);
 if(!colorCheck(hr,"pixel shader compile")){colorRelease(vs);colorRelease(ps);return false;}
 hr=device->CreateVertexShader(vs->GetBufferPointer(),vs->GetBufferSize(),nullptr,&colorVS);colorRelease(vs);
 if(!colorCheck(hr,"vertex shader")){colorRelease(ps);return false;}
 hr=device->CreatePixelShader(ps->GetBufferPointer(),ps->GetBufferSize(),nullptr,&colorPS);colorRelease(ps);if(!colorCheck(hr,"pixel shader"))return false;
 D3D11_TEXTURE2D_DESC d={};d.Width=width;d.Height=height;d.MipLevels=1;d.ArraySize=1;d.Format=DXGI_FORMAT_R8G8B8A8_UNORM;d.SampleDesc.Count=1;d.Usage=D3D11_USAGE_DEFAULT;d.BindFlags=D3D11_BIND_SHADER_RESOURCE;
 if(!colorCheck(device->CreateTexture2D(&d,nullptr,&colorInput),"input texture")||!colorCheck(device->CreateShaderResourceView(colorInput,nullptr,&colorSRV),"input SRV"))return false;
 d.BindFlags=D3D11_BIND_RENDER_TARGET;
 if(!colorCheck(device->CreateTexture2D(&d,nullptr,&colorOutput),"output texture")||!colorCheck(device->CreateRenderTargetView(colorOutput,nullptr,&colorRTV),"output RTV"))return false;
 D3D11_BUFFER_DESC cb={};cb.ByteWidth=16;cb.Usage=D3D11_USAGE_DEFAULT;cb.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
 if(!colorCheck(device->CreateBuffer(&cb,nullptr,&colorCB),"constant buffer"))return false;
 D3D11_RASTERIZER_DESC raster={};raster.FillMode=D3D11_FILL_SOLID;raster.CullMode=D3D11_CULL_NONE;raster.DepthClipEnable=TRUE;
 if(!colorCheck(device->CreateRasterizerState(&raster,&colorRaster),"raster state"))return false;
 D3D11_BLEND_DESC blend={};auto& rt=blend.RenderTarget[0];rt.SrcBlend=rt.SrcBlendAlpha=D3D11_BLEND_ONE;rt.DestBlend=rt.DestBlendAlpha=D3D11_BLEND_ZERO;rt.BlendOp=rt.BlendOpAlpha=D3D11_BLEND_OP_ADD;rt.RenderTargetWriteMask=D3D11_COLOR_WRITE_ENABLE_ALL;
 if(!colorCheck(device->CreateBlendState(&blend,&colorBlend),"blend state"))return false;
 D3D11_DEPTH_STENCIL_DESC depth={};depth.DepthEnable=FALSE;depth.DepthWriteMask=D3D11_DEPTH_WRITE_MASK_ZERO;depth.DepthFunc=D3D11_COMPARISON_ALWAYS;depth.StencilEnable=FALSE;depth.StencilReadMask=D3D11_DEFAULT_STENCIL_READ_MASK;depth.StencilWriteMask=D3D11_DEFAULT_STENCIL_WRITE_MASK;
 depth.FrontFace.StencilFailOp=depth.FrontFace.StencilDepthFailOp=depth.FrontFace.StencilPassOp=D3D11_STENCIL_OP_KEEP;depth.FrontFace.StencilFunc=D3D11_COMPARISON_ALWAYS;depth.BackFace=depth.FrontFace;
 if(!colorCheck(device->CreateDepthStencilState(&depth,&colorDepth),"depth state"))return false;
 if(!colorCheck(device->CreateDeferredContext(0,&colorDeferred),"deferred context"))return false;
 strcpy_s(colorStatus,"GPU correction ready");return true;
}
static bool colorCopy(ID3D11Texture2D* dest,ID3D11Texture2D* src){
 if(!initColor())return false;
 auto c=colorDeferred;c->ClearState();c->CopyResource(colorInput,src);
 float v[4]={1.f/colorGamma,colorBrightness,colorContrast,colorSRGB?1.f:0.f};c->UpdateSubresource(colorCB,0,nullptr,v,0,0);
 D3D11_VIEWPORT vp={0,0,(float)width,(float)height,0,1};c->RSSetViewports(1,&vp);c->RSSetState(colorRaster);
 c->OMSetBlendState(colorBlend,nullptr,0xffffffff);c->OMSetDepthStencilState(colorDepth,0);c->OMSetRenderTargets(1,&colorRTV,nullptr);
 c->IASetInputLayout(nullptr);c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);c->VSSetShader(colorVS,nullptr,0);c->PSSetShader(colorPS,nullptr,0);
 c->PSSetConstantBuffers(0,1,&colorCB);c->PSSetShaderResources(0,1,&colorSRV);c->Draw(3,0);
 ID3D11ShaderResourceView* nullSRV=nullptr;c->PSSetShaderResources(0,1,&nullSRV);c->OMSetRenderTargets(0,nullptr,nullptr);c->CopyResource(dest,colorOutput);
 ID3D11CommandList* commands=nullptr;HRESULT hr=c->FinishCommandList(FALSE,&commands);
 if(!colorCheck(hr,"command list")){colorRelease(commands);return false;}
 ctx->ExecuteCommandList(commands,TRUE);commands->Release();strcpy_s(colorStatus,"GPU correction active");return true;
}
API void HG_SetColor(float gamma,float brightness,float contrast,int srgb){
 std::lock_guard<std::mutex> l(guard);
 colorGamma=std::isfinite(gamma)?std::max(.5f,std::min(3.f,gamma)):1.f;
 colorBrightness=std::isfinite(brightness)?std::max(-.2f,std::min(.2f,brightness)):0.f;
 colorContrast=std::isfinite(contrast)?std::max(.5f,std::min(1.5f,contrast)):1.f;colorSRGB=srgb!=0;
}
API void HG_GetRuntime(char* out,int n){std::lock_guard<std::mutex> l(guard);if(n>0)strncpy_s(out,n,runtimeName,_TRUNCATE);}
API void HG_ColorStatus(char* out,int n){std::lock_guard<std::mutex> l(guard);if(n>0)strncpy_s(out,n,colorStatus,_TRUNCATE);}

static void finish(bool submit){
 if(!pending)return;
 XrCompositionLayerProjectionView pv[2]={{XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW},{XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW}};
 bool good=submit&&visible;
 for(int i=0;i<2&&good;i++){
  uint32_t idx=0; XrSwapchainImageAcquireInfo a={XR_TYPE_SWAPCHAIN_IMAGE_ACQUIRE_INFO};
  if(!ok(xrAcquireSwapchainImage(chains[i],&a,&idx),"acquire")){good=false;break;}
  XrSwapchainImageWaitInfo w={XR_TYPE_SWAPCHAIN_IMAGE_WAIT_INFO};w.timeout=XR_INFINITE_DURATION;
  if(!ok(xrWaitSwapchainImage(chains[i],&w),"wait swapchain")){good=false;break;}
  const bool neutral=colorGamma==1.f&&colorBrightness==0.f&&colorContrast==1.f&&!colorSRGB;
  if(neutral&&!colorFailed)strcpy_s(colorStatus,"Bypass");
  if(neutral||!colorCopy(images[i][idx].texture,textures[i]))ctx->CopyResource(images[i][idx].texture,textures[i]);
  XrSwapchainImageReleaseInfo r={XR_TYPE_SWAPCHAIN_IMAGE_RELEASE_INFO};
  if(!ok(xrReleaseSwapchainImage(chains[i],&r),"release")){good=false;break;}
  pv[i].pose=views[i].pose;pv[i].fov=views[i].fov;pv[i].subImage.swapchain=chains[i];pv[i].subImage.imageRect.extent={width,height};
 }
 XrCompositionLayerProjection proj={XR_TYPE_COMPOSITION_LAYER_PROJECTION};proj.space=space;proj.viewCount=2;proj.views=pv;
 const XrCompositionLayerBaseHeader* layers[]={reinterpret_cast<const XrCompositionLayerBaseHeader*>(&proj)};
 XrFrameEndInfo e={XR_TYPE_FRAME_END_INFO};e.displayTime=frame.predictedDisplayTime;e.environmentBlendMode=XR_ENVIRONMENT_BLEND_MODE_OPAQUE;e.layerCount=good?1:0;e.layers=good?layers:nullptr;
 bool ended=ok(xrEndFrame(session,&e),"end frame");if(!ended||(submit&&visible&&!good)){errorFrames++;fatalFrame=true;}else if(good){sentFrames++;}else{emptyFrames++;}pending=false;
}
static void cleanup(){
 if(pending&&session)finish(false);
 for(int i=0;i<2;i++){if(chains[i])xrDestroySwapchain(chains[i]);chains[i]=XR_NULL_HANDLE;images[i].clear();if(textures[i])textures[i]->Release();textures[i]=nullptr;}
 for(auto& as:aimSpaces){if(as&&xrDestroySpace)xrDestroySpace(as);as=XR_NULL_HANDLE;}
 for(auto& hs:handSpaces){if(hs&&xrDestroySpace)xrDestroySpace(hs);hs=XR_NULL_HANDLE;}
 if(space)xrDestroySpace(space);space=XR_NULL_HANDLE;
 if(session)xrDestroySession(session);session=XR_NULL_HANDLE;
 if(handSet&&xrDestroyActionSet)xrDestroyActionSet(handSet);handSet=XR_NULL_HANDLE;hapticAction=XR_NULL_HANDLE;applyHaptic=nullptr;gripPose=squeezeAction=triggerAction=stickAction=aimPose=menuAction=XR_NULL_HANDLE;memset(aimData,0,sizeof(aimData));memset(stickData,0,sizeof(stickData));memset(menuData,0,sizeof(menuData));inputReady=false;inputSamples=inputErrors=0;memset(handData,0,sizeof(handData));strcpy_s(inputStatus,"Input not initialized");
 releaseColor();if(ctx)ctx->Release();ctx=nullptr;if(device)device->Release();device=nullptr;
 if(inst&&xrDestroyInstance)xrDestroyInstance(inst);inst=XR_NULL_HANDLE;sys=XR_NULL_SYSTEM_ID;
 /* Only reached before initial probe in this build; never called after F9. */ if(loader)FreeLibrary(loader);loader=nullptr;running=false;pending=false;visible=false;stopping=false;state=XR_SESSION_STATE_UNKNOWN;
}
API int HG_Probe(const wchar_t* path,int* w,int* h){
 std::lock_guard<std::mutex> l(guard);cleanup(); sentFrames=emptyFrames=errorFrames=0;fatalFrame=false;stopRequested=exitSent=stopDone=false; loader=LoadLibraryW(path);if(!loader){msg("Cannot load OpenXR loader DLL");return 0;}
 gpa=(PFN_xrGetInstanceProcAddr)GetProcAddress(loader,"xrGetInstanceProcAddr");if(!gpa){msg("Missing xrGetInstanceProcAddr");return 0;}
 PFN_xrCreateInstance create=nullptr; CHECK(gpa(XR_NULL_HANDLE,"xrCreateInstance",(PFN_xrVoidFunction*)&create));
 PFN_xrEnumerateInstanceExtensionProperties ext=nullptr;CHECK(gpa(XR_NULL_HANDLE,"xrEnumerateInstanceExtensionProperties",(PFN_xrVoidFunction*)&ext));
 uint32_t n=0;CHECK(ext(nullptr,0,&n,nullptr));std::vector<XrExtensionProperties> ex(n,{XR_TYPE_EXTENSION_PROPERTIES});CHECK(ext(nullptr,n,&n,ex.data()));
 if(std::none_of(ex.begin(),ex.end(),[](auto& x){return strcmp(x.extensionName,XR_KHR_D3D11_ENABLE_EXTENSION_NAME)==0;})){msg("Runtime has no XR_KHR_D3D11_enable");return 0;}
 const char* extensions[]={XR_KHR_D3D11_ENABLE_EXTENSION_NAME};XrInstanceCreateInfo ci={XR_TYPE_INSTANCE_CREATE_INFO};strcpy_s(ci.applicationInfo.applicationName,"Half Grip VR");ci.applicationInfo.applicationVersion=9;ci.applicationInfo.apiVersion=XR_MAKE_VERSION(1,0,0);ci.enabledExtensionCount=1;ci.enabledExtensionNames=extensions;CHECK(create(&ci,&inst));
 #define LOAD(n) CHECK(gpa(inst,#n,(PFN_xrVoidFunction*)&n));
 FNS(LOAD)
 strcpy_s(runtimeName,"Unknown");PFN_xrGetInstanceProperties props=nullptr;
 if(XR_SUCCEEDED(gpa(inst,"xrGetInstanceProperties",(PFN_xrVoidFunction*)&props))&&props){XrInstanceProperties ip={XR_TYPE_INSTANCE_PROPERTIES};if(XR_SUCCEEDED(props(inst,&ip)))strncpy_s(runtimeName,ip.runtimeName,_TRUNCATE);}
 XrSystemGetInfo si={XR_TYPE_SYSTEM_GET_INFO};si.formFactor=XR_FORM_FACTOR_HEAD_MOUNTED_DISPLAY;CHECK(xrGetSystem(inst,&si,&sys));
 uint32_t count=0;CHECK(xrEnumerateViewConfigurationViews(inst,sys,XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO,0,&count,nullptr));if(count!=2){msg("Runtime does not provide two stereo views");return 0;}
 XrViewConfigurationView cfg[2]={{XR_TYPE_VIEW_CONFIGURATION_VIEW},{XR_TYPE_VIEW_CONFIGURATION_VIEW}};CHECK(xrEnumerateViewConfigurationViews(inst,sys,XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO,2,&count,cfg));
 width=(int)std::min(cfg[0].recommendedImageRectWidth,cfg[1].recommendedImageRectWidth);height=(int)std::min(cfg[0].recommendedImageRectHeight,cfg[1].recommendedImageRectHeight);*w=width;*h=height;msg("OpenXR HMD found");return 1;
}
API int HG_Init(void* left,void* right){
 std::lock_guard<std::mutex> l(guard);if(!inst||session||!left||!right){msg("Invalid initialization state");return 0;}
 textures[0]=(ID3D11Texture2D*)left;textures[1]=(ID3D11Texture2D*)right;for(auto t:textures)t->AddRef();textures[0]->GetDevice(&device);device->GetImmediateContext(&ctx);
 XrGraphicsRequirementsD3D11KHR req={XR_TYPE_GRAPHICS_REQUIREMENTS_D3D11_KHR};CHECK(xrGetD3D11GraphicsRequirementsKHR(inst,sys,&req));
 IDXGIDevice* dx=nullptr;IDXGIAdapter* adapter=nullptr;DXGI_ADAPTER_DESC desc={};if(FAILED(device->QueryInterface(__uuidof(IDXGIDevice),(void**)&dx))){msg("No DXGI device");return 0;}HRESULT hr=dx->GetAdapter(&adapter);dx->Release();if(FAILED(hr)){msg("No DXGI adapter");return 0;}hr=adapter->GetDesc(&desc);adapter->Release();if(FAILED(hr)||memcmp(&desc.AdapterLuid,&req.adapterLuid,sizeof(LUID))||device->GetFeatureLevel()<req.minFeatureLevel){msg("OpenXR GPU/feature level mismatch");return 0;}
 XrGraphicsBindingD3D11KHR bind={XR_TYPE_GRAPHICS_BINDING_D3D11_KHR};bind.device=device;XrSessionCreateInfo sc={XR_TYPE_SESSION_CREATE_INFO};sc.next=&bind;sc.systemId=sys;CHECK(xrCreateSession(inst,&sc,&session));
 XrReferenceSpaceCreateInfo rs={XR_TYPE_REFERENCE_SPACE_CREATE_INFO};rs.referenceSpaceType=XR_REFERENCE_SPACE_TYPE_LOCAL;rs.poseInReferenceSpace.orientation.w=1;CHECK(xrCreateReferenceSpace(session,&rs,&space));
 uint32_t n=0;CHECK(xrEnumerateSwapchainFormats(session,0,&n,nullptr));std::vector<int64_t> formats(n);CHECK(xrEnumerateSwapchainFormats(session,n,&n,formats.data()));
 int64_t fmt=0;for(auto f:{DXGI_FORMAT_R8G8B8A8_UNORM,DXGI_FORMAT_R8G8B8A8_UNORM_SRGB})if(std::find(formats.begin(),formats.end(),f)!=formats.end()){fmt=f;break;}if(!fmt){msg("No compatible RGBA8 swapchain format");return 0;}
 for(int i=0;i<2;i++){
  D3D11_TEXTURE2D_DESC d={};textures[i]->GetDesc(&d);if(d.Width!=(UINT)width||d.Height!=(UINT)height||d.SampleDesc.Count!=1||d.ArraySize!=1||d.MipLevels!=1||(d.Format!=DXGI_FORMAT_R8G8B8A8_UNORM&&d.Format!=DXGI_FORMAT_R8G8B8A8_UNORM_SRGB&&d.Format!=DXGI_FORMAT_R8G8B8A8_TYPELESS)){msg("Unexpected Unity render texture layout");return 0;}
  XrSwapchainCreateInfo c={XR_TYPE_SWAPCHAIN_CREATE_INFO};c.usageFlags=XR_SWAPCHAIN_USAGE_COLOR_ATTACHMENT_BIT|XR_SWAPCHAIN_USAGE_TRANSFER_DST_BIT;c.format=fmt;c.sampleCount=1;c.width=width;c.height=height;c.faceCount=1;c.arraySize=1;c.mipCount=1;CHECK(xrCreateSwapchain(session,&c,&chains[i]));
  uint32_t count=0;CHECK(xrEnumerateSwapchainImages(chains[i],0,&count,nullptr));images[i].resize(count,{XR_TYPE_SWAPCHAIN_IMAGE_D3D11_KHR});CHECK(xrEnumerateSwapchainImages(chains[i],count,&count,(XrSwapchainImageBaseHeader*)images[i].data()));
 }
 initInput();
 msg("Session created; waiting for READY");return 1;
}
// 0 = wait, 1 = render and submit, -1 = empty frame, -2 = fatal.
API int HG_Begin(float* data){
 std::lock_guard<std::mutex> l(guard);if(stopDone)return -3;if(!session||stopping||fatalFrame)return -2;if(pending)return 0;memset(aimData,0,sizeof(aimData));memset(handData,0,sizeof(handData));memset(stickData,0,sizeof(stickData));memset(menuData,0,sizeof(menuData));
 XrEventDataBuffer e={XR_TYPE_EVENT_DATA_BUFFER};XrResult eventResult;
 while((eventResult=xrPollEvent(inst,&e))==XR_SUCCESS){
  if(e.type==XR_TYPE_EVENT_DATA_SESSION_STATE_CHANGED){state=((XrEventDataSessionStateChanged*)&e)->state;
   if(state==XR_SESSION_STATE_READY&&!running){XrSessionBeginInfo b={XR_TYPE_SESSION_BEGIN_INFO};b.primaryViewConfigurationType=XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;if(!ok(xrBeginSession(session,&b),"begin session"))return -2;running=true;msg("Session running");}
   if(state==XR_SESSION_STATE_STOPPING&&running){if(!ok(xrEndSession(session),"end session"))return -2;running=false;if(stopRequested){stopDone=true;msg("Session ended after STOPPING; resources retained");return -3;}}
   if(state==XR_SESSION_STATE_EXITING||state==XR_SESSION_STATE_LOSS_PENDING){stopping=true;if(stopRequested){stopDone=true;msg("Session exited; resources retained");return -3;}msg("XR session lost or exiting");return -2;}
  }else if(e.type==XR_TYPE_EVENT_DATA_INSTANCE_LOSS_PENDING){stopping=true;msg("XR instance lost");return -2;}e={XR_TYPE_EVENT_DATA_BUFFER};
 }
 if(XR_FAILED(eventResult)){ok(eventResult,"poll event");return -2;}
 if(stopRequested&&running&&!exitSent){exitSent=true;if(!ok(xrRequestExitSession(session),"request exit session")){msg("Exit request failed; continuing empty frames until game closes");}}
 if(!running){if(stopRequested){stopDone=true;msg("Session not running; resources retained");return -3;}return 0;}
 XrFrameWaitInfo wi={XR_TYPE_FRAME_WAIT_INFO};frame={XR_TYPE_FRAME_STATE};if(!ok(xrWaitFrame(session,&wi,&frame),"wait frame"))return -2;
 XrFrameBeginInfo bi={XR_TYPE_FRAME_BEGIN_INFO};if(!ok(xrBeginFrame(session,&bi),"begin frame"))return -2;pending=true;visible=false;
 if(!frame.shouldRender||stopRequested||state!=XR_SESSION_STATE_FOCUSED)return -1;
 XrViewLocateInfo li={XR_TYPE_VIEW_LOCATE_INFO};li.viewConfigurationType=XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;li.displayTime=frame.predictedDisplayTime;li.space=space;XrViewState vs={XR_TYPE_VIEW_STATE};uint32_t count=0;
 if(!ok(xrLocateViews(session,&li,&vs,2,&count,views),"locate views"))return -1;
 if(count!=2||!(vs.viewStateFlags&XR_VIEW_STATE_POSITION_VALID_BIT)||!(vs.viewStateFlags&XR_VIEW_STATE_ORIENTATION_VALID_BIT)||!(vs.viewStateFlags&XR_VIEW_STATE_POSITION_TRACKED_BIT)||!(vs.viewStateFlags&XR_VIEW_STATE_ORIENTATION_TRACKED_BIT))return -1;
 for(int i=0;i<2;i++){auto& v=views[i];float* p=data+i*11;p[0]=v.pose.position.x;p[1]=v.pose.position.y;p[2]=v.pose.position.z;p[3]=v.pose.orientation.x;p[4]=v.pose.orientation.y;p[5]=v.pose.orientation.z;p[6]=v.pose.orientation.w;p[7]=v.fov.angleLeft;p[8]=v.fov.angleRight;p[9]=v.fov.angleDown;p[10]=v.fov.angleUp;}
 sampleInput();visible=true;return 1;
}
static void __stdcall RenderEvent(int eventId){std::lock_guard<std::mutex> l(guard);if(eventId==1)finish(true);else if(eventId==2)finish(false);}
API void* HG_RenderEvent(){return (void*)&RenderEvent;}
API int HG_RequestStop(){std::lock_guard<std::mutex> l(guard);if(!session)return 0;stopRequested=true;return 1;}
API void HG_Shutdown(){std::lock_guard<std::mutex> l(guard);stopRequested=true;}
API void HG_Status(char* out,int n){std::lock_guard<std::mutex> l(guard);if(n>0)strncpy_s(out,n,status,_TRUNCATE);}

API void HG_Stats(int* sent,int* empty,int* errors,int* outState){std::lock_guard<std::mutex> l(guard);*sent=sentFrames;*empty=emptyFrames;*errors=errorFrames;*outState=(int)state;}
