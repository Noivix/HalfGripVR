$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ResolveGame.ps1')
if(Get-Process HalfGrip -ErrorAction SilentlyContinue){throw 'Close game first'}
$p=Resolve-HGGame
Write-Host "Remove Half Grip VR from $p ?"
if((Read-Host 'Continue? [y/N]') -notmatch '^[yY]$'){return}
foreach($name in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){$file=Join-Path $p "BepInEx\plugins\HalfGripVR\$name";if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file -Force}}
Write-Host 'HalfGripVR binaries removed. Configuration, BepInEx, other mods and saves left intact.'
