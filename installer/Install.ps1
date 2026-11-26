param([string]$GamePath, [switch]$Stereo, [switch]$Prebuilt, [switch]$ExportRelease, [switch]$GuiConsent, [switch]$RussianDefault)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$rollback=$null;$plugin=$null;$cfg=$null;$committed=$false
$loaderAdded = New-Object System.Collections.Generic.List[string]
$newLoaderStarted=$false
if($Prebuilt -and $ExportRelease){throw 'Choose either prebuilt installation or developer build.'}
if($Prebuilt){$Stereo=$true}
Start-Transcript -Path (Join-Path $root 'install.log') -Force | Out-Null
function Download($Url,$File){
  Write-Host "Download: $Url"
  [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
  $part=$File+'.part'
  try { Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $part -TimeoutSec 120; Move-Item -LiteralPath $part -Destination $File -Force }
  finally { if(Test-Path -LiteralPath $part){Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue} }
}
function IsX64($file){
  $s=[IO.File]::OpenRead($file);$r=New-Object IO.BinaryReader($s)
  try { $s.Position=0x3c;$off=$r.ReadInt32();$s.Position=$off+4;return ($r.ReadUInt16() -eq 0x8664) } finally {$r.Dispose()}
}
try {
 if(!$GamePath){
  $steam=(Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
  $libs=@();if($steam){$libs+=($steam -replace '/','\');$vdf=Join-Path $steam 'steamapps\libraryfolders.vdf';if(Test-Path $vdf){$libs+=@([regex]::Matches((Get-Content $vdf -Raw),'"path"\s*"([^"]+)"')|ForEach-Object{$_.Groups[1].Value.Replace('\\','\')})}}
  foreach($lib in ($libs|Select-Object -Unique)){foreach($name in @('Half Grip Demo','Half Grip','HalfGrip Demo','HalfGrip')){$p=Join-Path $lib "steamapps\common\$name";if(Test-Path (Join-Path $p 'HalfGrip.exe')){$GamePath=$p;break}}if($GamePath){break}}
  if($GamePath){Write-Host "Found: $GamePath";if((Read-Host 'Use this folder? [Y/n]') -eq 'n'){$GamePath=$null}}
  if(!$GamePath){$GamePath=Read-Host 'Paste the full path to the folder containing HalfGrip.exe'}
 }
 $GamePath=(Resolve-Path ($GamePath.Trim('"'))).Path
 if(!(Test-Path (Join-Path $GamePath 'HalfGrip.exe'))){throw 'HalfGrip.exe not found'}
 if(Get-Process HalfGrip -ErrorAction SilentlyContinue){throw 'Close Half Grip before installation'}
 Set-Content (Join-Path $root 'game-path.txt') $GamePath -Encoding UTF8
 $managed=Join-Path $GamePath 'HalfGrip_Data\Managed';$gameDll=Join-Path $managed 'Assembly-CSharp.dll'
 $hash=(Get-FileHash $gameDll -Algorithm SHA256).Hash.ToLowerInvariant()
 if($hash -ne '09fa41dc14e93ee76374070c3a4b9b836f193f8aac59c72be413794b696f89a9'){throw "This build has not been audited. SHA256=$hash"}
 $cache=Join-Path $root 'cache';$out=Join-Path $root 'build';New-Item -ItemType Directory -Force $cache,$out|Out-Null
 if($Prebuilt){
  $bin=Join-Path $root 'bin';$manifest=Get-Content (Join-Path $bin 'manifest.json') -Raw|ConvertFrom-Json
  if($manifest.version -ne '1.0.0' -or $manifest.gameSha256 -ne $hash){throw 'Binary package version or game hash mismatch.'}
  foreach($name in @('HalfGripVR.dll','HalfGripXR.dll')){
   $file=Join-Path $bin $name;$entry=$manifest.files.PSObject.Properties[$name]
   if(!$entry -or !(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne [string]$entry.Value){throw "Invalid or missing binary: $name"}
   Copy-Item -LiteralPath $file -Destination $out -Force
  }
  if(!(IsX64 (Join-Path $out 'HalfGripXR.dll'))){throw 'Native bridge is not x64'}
  # Obtain the exact third-party runtime loader from its upstream package; no compiler needed.
  $zip=Join-Path $cache 'OpenXR.zip'
  if(!(Test-Path -LiteralPath $zip)){
   if(!$GuiConsent -and (Read-Host 'Download official Khronos OpenXR loader 1.1.47? [y/N]') -notmatch '^[yY]$'){throw 'OpenXR loader is required.'}
   Download 'https://github.com/KhronosGroup/OpenXR-SDK-Source/releases/download/release-1.1.47/OpenXR.Loader.1.1.47.nupkg' $zip
  }
  $sdk=Join-Path $cache 'OpenXR';if(Test-Path -LiteralPath $sdk){Remove-Item -LiteralPath $sdk -Recurse -Force};try {Expand-Archive -LiteralPath $zip -DestinationPath $sdk -Force} catch {Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue;throw}
  $loader=Get-ChildItem $sdk -Recurse -Filter openxr_loader.dll|Where-Object{IsX64 $_.FullName}|Select-Object -First 1
  if(!$loader){throw 'x64 loader not found in SDK'}
  Copy-Item -LiteralPath $loader.FullName -Destination (Join-Path $out 'openxr_loader.dll') -Force
 }
 $core=Join-Path $GamePath 'BepInEx\core\BepInEx.dll' 
 if(!(Test-Path $core)){
  foreach($x in @('winhttp.dll','doorstop_config.ini','version.dll','BepInEx')){if(Test-Path (Join-Path $GamePath $x)){throw "Existing loader component '$x'; refusing to overwrite. Install BepInEx 5 manually or use a clean game folder."}}
  if(!$GuiConsent -and (Read-Host 'Download and install BepInEx 5.4.23.3 from official GitHub? [y/N]') -notmatch '^[yY]$'){throw 'BepInEx is required.'}
  $zip=Join-Path $cache 'BepInEx.zip';Download 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip' $zip
  $loaderStage=Join-Path $cache 'BepInEx';if(Test-Path -LiteralPath $loaderStage){Remove-Item -LiteralPath $loaderStage -Recurse -Force};Expand-Archive -LiteralPath $zip -DestinationPath $loaderStage -Force
  if(!(Test-Path -LiteralPath (Join-Path $loaderStage 'BepInEx\core\BepInEx.dll'))){throw 'Invalid BepInEx download.'}
  # Only new files; never overwrite existing files.
  $items=@(Get-ChildItem $loaderStage -File -Recurse -Force)
  foreach($item in $items){$rel=$item.FullName.Substring($loaderStage.Length+1);if(Test-Path (Join-Path $GamePath $rel)){throw "Conflicting file: $rel"}}
  $newLoaderStarted=$true
  foreach($item in $items){$rel=$item.FullName.Substring($loaderStage.Length+1);$dest=Join-Path $GamePath $rel;New-Item -ItemType Directory -Force (Split-Path $dest)|Out-Null;$loaderAdded.Add($dest);Copy-Item -LiteralPath $item.FullName -Destination $dest}
  $items|ForEach-Object{$_.FullName.Substring($loaderStage.Length+1)}|Set-Content (Join-Path $root 'loader-installed-files.txt') -Encoding UTF8
 }
 if(!(Test-Path -LiteralPath $core)){throw 'BepInEx core DLL missing'}
 if(!(Test-Path -LiteralPath (Join-Path $GamePath 'BepInEx\core\0Harmony.dll'))){throw 'Harmony missing from BepInEx core'}
 if(!([Reflection.AssemblyName]::GetAssemblyName($core).Version.Major -eq 5)){throw 'BepInEx 5 required; do not overwrite existing loader'}
 if(!$Prebuilt){
 $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe';if(!(Test-Path $csc)){throw '.NET Framework C# compiler not found'}
 $refs=@('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','System.Runtime.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.SharedInternalsModule.dll','UnityEngine.XRModule.dll','UnityEngine.SubsystemsModule.dll','UnityEngine.InputLegacyModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.SpriteMaskModule.dll','UnityEngine.IMGUIModule.dll','UnityEngine.ImageConversionModule.dll','UnityEngine.ScreenCaptureModule.dll','UnityEngine.TextRenderingModule.dll','Unity.InputSystem.dll')|ForEach-Object{Join-Path $managed $_}|Where-Object{Test-Path $_}
 $refs+= $core
 $harmony=Join-Path $GamePath 'BepInEx\core\0Harmony.dll';if(!(Test-Path $harmony)){throw '0Harmony.dll missing from BepInEx core'};$refs+=$harmony
 $argsC=@('/nologo','/target:library','/platform:anycpu','/optimize+','/nostdlib+','/noconfig',"/out:$out\HalfGripVR.dll")+@($refs|ForEach-Object{"/reference:$_"})+@((Join-Path $root 'src\HalfGripVR.cs'),(Join-Path $root 'src\VRHands.cs'),(Join-Path $root 'src\VRInteractions.cs'),(Join-Path $root 'src\VRPedals.cs'),(Join-Path $root 'src\VRWeapons.cs'),(Join-Path $root 'src\VRMenu.cs'),(Join-Path $root 'src\VRSettings.cs'),(Join-Path $root 'src\VRHaptics.cs'),(Join-Path $root 'src\VRDevices.cs'),(Join-Path $root 'src\VRCabinVolume.cs'),(Join-Path $root 'src\VRColor.cs'))
 & $csc @argsC 2>&1|Tee-Object (Join-Path $root 'compile-managed.log')
 if($LASTEXITCODE -ne 0){throw 'Managed compilation failed; send compile-managed.log'}
 if($Stereo){
  $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
  if(!(Test-Path $vswhere)){throw 'Visual Studio Build Tools with Desktop development with C++ is required for the experimental stereo bridge.'}
  $vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
  if(!$vs){throw 'Install Visual Studio Build Tools with MSVC x64 and Windows SDK.'}
  $vc=Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat';if(!(Test-Path $vc)){throw 'vcvars64.bat missing'}
  $zip=Join-Path $cache 'OpenXR.zip'
  if(!(Test-Path $zip)){
    if(!$GuiConsent -and (Read-Host 'Download official Khronos OpenXR SDK loader 1.1.47? [y/N]') -notmatch '^[yY]$'){throw 'OpenXR SDK is required.'}
    Download 'https://github.com/KhronosGroup/OpenXR-SDK-Source/releases/download/release-1.1.47/OpenXR.Loader.1.1.47.nupkg' $zip
  }
  $sdk=Join-Path $cache 'OpenXR';if(Test-Path -LiteralPath $sdk){Remove-Item -LiteralPath $sdk -Recurse -Force};try {Expand-Archive -LiteralPath $zip -DestinationPath $sdk -Force} catch {Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue;throw}
  $header=Get-ChildItem $sdk -Recurse -Filter openxr.h |Select-Object -First 1
  if(!$header){throw 'OpenXR headers not in package'};$include=Split-Path $header.DirectoryName
  $loader=Get-ChildItem $sdk -Recurse -Filter openxr_loader.dll|Where-Object{IsX64 $_.FullName}|Select-Object -First 1
  if(!$loader){throw 'x64 loader not found in SDK'}
  $src=Join-Path $root 'native\HalfGripXR.cpp';$cmdFile=Join-Path $out 'native-build.cmd'
  @('@echo off',"call `"$vc`"",'if errorlevel 1 exit /b 1',"cd /d `"$out`"", "cl /nologo /std:c++17 /EHsc /O2 /MT /LD /I`"$include`" `"$src`" /link /OUT:HalfGripXR.dll",'exit /b %errorlevel%')|Set-Content $cmdFile -Encoding ASCII
  & cmd.exe /d /c "`"$cmdFile`"" 2>&1|Tee-Object (Join-Path $root 'compile-native.log')
  if($LASTEXITCODE -ne 0){throw 'Native compilation failed; send compile-native.log'}
  Copy-Item $loader.FullName (Join-Path $out 'openxr_loader.dll') -Force
 }
 }
 $plugin=Join-Path $GamePath 'BepInEx\plugins\HalfGripVR';New-Item -ItemType Directory -Force $plugin|Out-Null
 $configDir=Join-Path $GamePath 'BepInEx\config';New-Item -ItemType Directory -Force $configDir|Out-Null
 $cfg=Join-Path $configDir 'noivi.halfgripvr.cfg'
 # Keep a persistent backup outside the plugin directory (BepInEx must not load old DLLs).
 $backupRoot=Join-Path $GamePath 'HalfGripVR-backups';$rollback=Join-Path $backupRoot ((Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8));New-Item -ItemType Directory -Force $rollback|Out-Null
 foreach($name in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){ $file=Join-Path $plugin $name;if(Test-Path -LiteralPath $file){Copy-Item -LiteralPath $file -Destination $rollback -ErrorAction Stop} }
 if(Test-Path -LiteralPath $cfg){Copy-Item -LiteralPath $cfg -Destination $rollback -ErrorAction Stop}
 $committed=$true
 Copy-Item (Join-Path $out 'HalfGripVR.dll') $plugin -Force
 if($Stereo){Copy-Item (Join-Path $out 'HalfGripXR.dll'),(Join-Path $out 'openxr_loader.dll') $plugin -Force}
 $configDir=Join-Path $GamePath 'BepInEx\config';New-Item -ItemType Directory -Force $configDir|Out-Null
 $cfg=Join-Path $configDir 'noivi.halfgripvr.cfg';$val=if($Stereo){'true'}else{'false'}
 # Preserve the last seat calibration and translate old world-space offsets into new scale.
 $old=@{};if(Test-Path $cfg){Get-Content $cfg | ForEach-Object {if($_ -match '^\s*([^#;=]+?)\s*=\s*(.*?)\s*$'){$old[$matches[1]]=$matches[2]}}}
 $colorOld=@{};$colorSection='';if(Test-Path $cfg){Get-Content $cfg | ForEach-Object {if($_ -match '^\s*\[([^\]]+)\]\s*$'){$colorSection=$matches[1]}elseif($_ -match '^\s*([^#;=]+?)\s*=\s*(.*?)\s*$'){$colorOld[($colorSection+'/'+$matches[1])]=$matches[2]}}}
 function ColorNum($section,$key,$default,$min,$max){$n=0.0;$k=$section+'/'+$key;if($colorOld.ContainsKey($k) -and [double]::TryParse($colorOld[$k],[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$n) -and ![double]::IsNaN($n) -and ![double]::IsInfinity($n)){return [Math]::Max($min,[Math]::Min($max,$n))};return $default}
 function ColorBool($section,$key){$k=$section+'/'+$key;if($colorOld.ContainsKey($k) -and $colorOld[$k] -match '^(true|false)$'){return $colorOld[$k].ToLowerInvariant()};return 'false'}
 function Num($key,$default){$n=0.0;if($old.ContainsKey($key) -and [double]::TryParse($old[$key],[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$n) -and ![double]::IsNaN($n) -and ![double]::IsInfinity($n)){return $n};return $default}
 function BoolText($key,$default){if($old.ContainsKey($key) -and $old[$key] -match '^(true|false)$'){return $old[$key].ToLowerInvariant()};return $default}
 function Fmt($n){return $n.ToString('0.####',[Globalization.CultureInfo]::InvariantCulture)}
 $oldScale=[Math]::Max(.75,[Math]::Min(6,(Num 'WorldUnitsPerMeter' 1.5)));$newScale=3.0
 if($old.ContainsKey('ClearVRRendering')){$newScale=[Math]::Max(.75,[Math]::Min(6,$oldScale))}
 $ratio=$oldScale/$newScale
 $sx=-.075;$sy=.10;$sz=.25
 if($old.ContainsKey('RightMeters') -or $old.ContainsKey('ForwardMeters')){
   $x=Num 'RightMeters' 0;$y=Num 'UpMeters' 0;$z=Num 'ForwardMeters' 0
   if([Math]::Abs($x)+[Math]::Abs($y)+[Math]::Abs($z) -gt .001 -or $old.ContainsKey('ClearVRRendering')){$sx=$x*$ratio;$sy=$y*$ratio;$sz=$z*$ratio}
 }
 # One-time 10 cm seat lift for an existing profile, not repeated on reinstall.
 if($old.ContainsKey('UpMeters') -and !$old.ContainsKey('SeatHeightMigration015')){$sy=[Math]::Max(-.5,[Math]::Min(.5,$sy+.10))}
 # One-time upgrade: enable the expanded weapons adapter; later installs keep the explicit toggle.
 $weaponsEnabled=if($old.ContainsKey('WeaponReachMeters')){BoolText 'EnableExperimentalWeapons' 'true'}else{'true'}
 $configLines=@('[Experimental]',"EnableStereo = $val",("WorldUnitsPerMeter = "+(Fmt $newScale)),'CabinRelativeScale = 4.76',("FlipOutputY = "+(BoolText 'FlipOutputY' 'true')),'DisableScreenPixelation = true',("ClearVRRendering = "+(BoolText 'ClearVRRendering' 'true')),("CenterPitchAndRoll = "+(BoolText 'CenterPitchAndRoll' 'true')),("ProxyDepthOverlay = "+(BoolText 'ProxyDepthOverlay' 'false')),'','[Seat]',("RightMeters = "+(Fmt $sx)),("UpMeters = "+(Fmt $sy)),("ForwardMeters = "+(Fmt $sz)),'SeatHeightMigration015 = true','','[Hands]',("NewGloveModel = "+(BoolText 'NewGloveModel' 'true')),("PixelGloveTexture = "+(BoolText 'PixelGloveTexture' 'true')),("ShowTrackedHands = "+(BoolText 'ShowTrackedHands' 'true')),("LeftHanded = "+(BoolText 'LeftHanded' 'false')),("ShowSecondaryHand = "+(BoolText 'ShowSecondaryHand' 'false')),("HideOriginalHand = "+(BoolText 'HideOriginalHand' 'true')),("GripPitchDegrees = "+(Fmt ([Math]::Max(-180,[Math]::Min(180,(Num 'GripPitchDegrees' 0)))))),("GripYawDegrees = "+(Fmt (Num 'GripYawDegrees' 0))),("GripRollDegrees = "+(Fmt (Num 'GripRollDegrees' 0))),("UseAimDirection = "+(BoolText 'UseAimDirection' 'true')),("AimPitchDegrees = "+(Fmt (Num 'AimPitchDegrees' 10))),("AimYawDegrees = "+(Fmt (Num 'AimYawDegrees' -5))),("AimRollDegrees = "+(Fmt (Num 'AimRollDegrees' -85))),'','[Interactions]',("EnableVehicleGrip = "+(BoolText 'EnableVehicleGrip' 'true')),("EnableExperimentalWeapons = "+$weaponsEnabled),("ReachMeters = "+(Fmt ([Math]::Max(.03,[Math]::Min(.20,(Num 'ReachMeters' .09)))))),("WeaponReachMeters = "+(Fmt ([Math]::Max(.05,[Math]::Min(.30,(Num 'WeaponReachMeters' .20)))))),("EnableExtraEquipment = "+(BoolText 'EnableExtraEquipment' 'true')),("ShowSpatialReticle = "+(BoolText 'ShowSpatialReticle' 'true')),("ReticleDistanceMeters = "+(Fmt (Num 'ReticleDistanceMeters' 8))),("RevolverLayoutEnabled = "+(BoolText 'RevolverLayoutEnabled' 'true')),("RevolverDownMeters = "+(Fmt (Num 'RevolverDownMeters' .10))),("RevolverBackMeters = "+(Fmt (Num 'RevolverBackMeters' .15))),("PumpLayoutEnabled = "+(BoolText 'PumpLayoutEnabled' 'true')),("PumpDownMeters = "+(Fmt (Num 'PumpDownMeters' .10))),("PumpBackMeters = "+(Fmt (Num 'PumpBackMeters' .15))),("AutomaticGunLayoutEnabled = "+(BoolText 'AutomaticGunLayoutEnabled' 'true')),("AutomaticGunDownMeters = "+(Fmt (Num 'AutomaticGunDownMeters' .10))),("AutomaticGunBackMeters = "+(Fmt (Num 'AutomaticGunBackMeters' .15))),("BreakGunLayoutEnabled = "+(BoolText 'BreakGunLayoutEnabled' 'true')),("BreakGunDownMeters = "+(Fmt (Num 'BreakGunDownMeters' .10))),("BreakGunBackMeters = "+(Fmt (Num 'BreakGunBackMeters' .15))),("SawedOffLayoutEnabled = "+(BoolText 'SawedOffLayoutEnabled' 'true')),("SawedOffDownMeters = "+(Fmt (Num 'SawedOffDownMeters' .10))),("SawedOffBackMeters = "+(Fmt (Num 'SawedOffBackMeters' .15))))
 foreach($family in @('Revolver','Pump','AutomaticGun','BreakGun','SawedOff')){
   $configLines+=@(("${family}AmmoLayoutEnabled = "+(BoolText "${family}AmmoLayoutEnabled" 'true')),("${family}AmmoDownMeters = "+(Fmt (Num "${family}AmmoDownMeters" 0))),("${family}AmmoBackMeters = "+(Fmt (Num "${family}AmmoBackMeters" .10))),("${family}AmmoRightMeters = "+(Fmt (Num "${family}AmmoRightMeters" 0))))
 }
 # First shared profile inherits the last tested Revolver settings; existing shared/individual profiles survive upgrades.
 $configLines+=@(("UseSharedEquipmentLayout = "+(BoolText 'UseSharedEquipmentLayout' 'true')))
 foreach($suffix in @('LayoutEnabled','AmmoLayoutEnabled')){
   $configLines+=@(("SharedEquipment${suffix} = "+(BoolText "SharedEquipment${suffix}" (BoolText "Revolver${suffix}" 'true'))))
 }
 $sharedDefaults=@{DownMeters=.10;BackMeters=.15;AmmoDownMeters=0;AmmoBackMeters=.10;AmmoRightMeters=0}
 foreach($suffix in @('DownMeters','BackMeters','AmmoDownMeters','AmmoBackMeters','AmmoRightMeters')){
   $configLines+=@(("SharedEquipment${suffix} = "+(Fmt (Num "SharedEquipment${suffix}" (Num "Revolver${suffix}" $sharedDefaults[$suffix])))))
 }
 $configLines+=@('','[Driving]',("EnableVRPedals = "+(BoolText 'EnableVRPedals' 'true')),("StickDeadzone = "+(Fmt (Num 'StickDeadzone' .15))),("InvertStick = "+(BoolText 'InvertStick' 'false')),'','[Controls]',("AllowHotkeysWhileXRFocused = "+(BoolText 'AllowHotkeysWhileXRFocused' 'true')))
 $configLines+=@('','[Menu]',("EnableVRMenu = "+(BoolText 'EnableVRMenu' 'true')),("FlipMenuCaptureY = "+(BoolText 'FlipMenuCaptureY' 'true')),("InvertPointerY = "+(BoolText 'InvertPointerY' 'false')),("FlipSettingsTextureY = "+(BoolText 'FlipSettingsTextureY' 'false')),("MenuOnDominantHand = "+(BoolText 'MenuOnDominantHand' 'false')),("PointerOnSecondaryHand = "+(BoolText 'PointerOnSecondaryHand' 'false')))
 $configLines+=@(("UpgradeVirtualMouse = "+(BoolText 'UpgradeVirtualMouse' 'true')), ("RussianSettings = "+(BoolText 'RussianSettings' $(if($RussianDefault){'true'}else{'false'}))),'','[Comfort]',("EnableHaptics = "+(BoolText 'EnableHaptics' 'true')),("HapticStrength = "+(Fmt (Num 'HapticStrength' .65))))
 $configLines+=@(("ImpactHaptics = "+(BoolText 'ImpactHaptics' 'true')),("ShotHaptics = "+(BoolText 'ShotHaptics' 'true')),("VolumetricCabin = "+(BoolText 'VolumetricCabin' 'false')),("ShowShifterRod = "+(BoolText 'ShowShifterRod' 'true')),("TexturedGearKnob = "+(BoolText 'TexturedGearKnob' 'true')))
 $configLines+=@('','[Devices]',("EnableSlotLayout = "+(BoolText 'EnableSlotLayout' 'true')),("ReachMetersDevices = "+(Fmt (Num 'ReachMetersDevices' .18))),("InverterWristTwist = "+(BoolText 'InverterWristTwist' 'true')),("DroneStickSteering = "+(BoolText 'DroneStickSteering' 'true')))
 $configLines+=@(("DroneChaseCamera = "+(BoolText 'DroneChaseCamera' 'true')),("DroneDistanceMeters = "+(Fmt (Num 'DroneDistanceMeters' 4))),("DroneHeightMeters = "+(Fmt (Num 'DroneHeightMeters' 2.5))))
 foreach($slot in @('Slot1','Slot2')){
   $configLines+=@(("${slot}UpMeters = "+(Fmt (Num "${slot}UpMeters" .08))),("${slot}CloserMeters = "+(Fmt (Num "${slot}CloserMeters" .10))),("${slot}RightMeters = "+(Fmt (Num "${slot}RightMeters" 0))))
 }
 $configLines+=@('','[Diagnostics]',("VerboseSceneDiagnostics = "+(BoolText 'VerboseSceneDiagnostics' 'false')))
 $configLines+=@('','[Color]',("ProfileOverride = "+(Fmt (ColorNum 'Color' 'ProfileOverride' 0 0 3))))
 foreach($section in @('ColorVDXR','ColorSteamVR','ColorOther')){
  $configLines+=@('',("["+$section+"]"),("Enabled = "+(ColorBool $section 'Enabled')),("Gamma = "+(Fmt (ColorNum $section 'Gamma' 1 .5 3))),("Brightness = "+(Fmt (ColorNum $section 'Brightness' 0 -.2 .2))),("Contrast = "+(Fmt (ColorNum $section 'Contrast' 1 .5 1.5))),("EncodeSRGB = "+(ColorBool $section 'EncodeSRGB')))
 }
 $configLines|Set-Content $cfg -Encoding ASCII
 $committed=$false
 Write-Host "Previous mod files/settings backed up: $rollback"
 Set-Content (Join-Path $root 'game-path.txt') $GamePath -Encoding UTF8
 Write-Host "Installed HalfGripVR 1.0.0. Stereo=$val" -ForegroundColor Green
 Write-Host 'Launch using LaunchVR.cmd with VDXR selected. Send BepInEx\LogOutput.log if needed.'
 if($ExportRelease){try{& (Join-Path $root 'ExportRelease.ps1') -BuildDir $out -GameHash $hash}catch{Write-Warning "Installation succeeded but release export failed: $_"}}
} catch {
 Write-Host $_ -ForegroundColor Red
 if($committed -and $rollback -and (Test-Path -LiteralPath $rollback)){
  try{foreach($name in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){$prior=Join-Path $rollback $name;$dest=Join-Path $plugin $name;if(Test-Path -LiteralPath $prior){Copy-Item -LiteralPath $prior -Destination $dest -Force}elseif(Test-Path -LiteralPath $dest){Remove-Item -LiteralPath $dest -Force}}
   $prior=Join-Path $rollback 'noivi.halfgripvr.cfg';if(Test-Path -LiteralPath $prior){Copy-Item -LiteralPath $prior -Destination $cfg -Force}elseif(Test-Path -LiteralPath $cfg){Remove-Item -LiteralPath $cfg -Force}
   Write-Warning 'Previous mod DLLs and configuration restored.'
  }catch{Write-Warning "Automatic rollback failed. Backup: $rollback; $_"}
 }
 if($loaderAdded.Count -gt 0){foreach($file in $loaderAdded){if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue}};Write-Warning 'New loader files rolled back.'}
 if($newLoaderStarted){$ld=Join-Path $GamePath 'BepInEx';if(Test-Path -LiteralPath $ld){Get-ChildItem -LiteralPath $ld -Directory -Recurse -Force|Sort-Object FullName -Descending|ForEach-Object{if(@(Get-ChildItem -LiteralPath $_.FullName -Force).Count -eq 0){Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue}};if(@(Get-ChildItem -LiteralPath $ld -Force).Count -eq 0){Remove-Item -LiteralPath $ld -Force -ErrorAction SilentlyContinue}}}
 exit 1} finally {Stop-Transcript | Out-Null}
