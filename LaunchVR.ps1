$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ResolveGame.ps1')
$p=Resolve-HGGame
if(Get-Process HalfGrip -ErrorAction SilentlyContinue){throw 'Close the running game first'}
$expected='09fa41dc14e93ee76374070c3a4b9b836f193f8aac59c72be413794b696f89a9'
if((Get-FileHash -LiteralPath (Join-Path $p 'HalfGrip_Data\Managed\Assembly-CSharp.dll') -Algorithm SHA256).Hash -ne $expected){throw 'Unsupported game version. Do not start VR until a compatible update is available.'}
foreach($name in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){if(!(Test-Path -LiteralPath (Join-Path $p "BepInEx\plugins\HalfGripVR\$name"))){throw "VR installation incomplete: $name"}}
$runtime=(Get-ItemProperty 'HKLM:\SOFTWARE\Khronos\OpenXR\1' -ErrorAction SilentlyContinue).ActiveRuntime
if(!$runtime -or $runtime -notmatch 'virtualdesktop|virtual.desktop|vdxr'){Write-Warning "Only VDXR is validated. Active runtime: $runtime";if((Read-Host 'Continue with unverified runtime? [y/N]') -notmatch '^[yY]$'){return}}
Start-Process -FilePath (Join-Path $p 'HalfGrip.exe') -WorkingDirectory $p -ArgumentList '-force-d3d11','-force-gfx-direct','-screen-fullscreen','0'
