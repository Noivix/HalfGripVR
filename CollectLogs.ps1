$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ResolveGame.ps1')
$p=Resolve-HGGame
$stage=Join-Path $PSScriptRoot 'logs';if(Test-Path $stage){Remove-Item -LiteralPath $stage -Recurse -Force};New-Item -ItemType Directory -Force $stage|Out-Null
foreach($f in @((Join-Path $p 'BepInEx\LogOutput.log'),(Join-Path $PSScriptRoot 'compile-managed.log'),(Join-Path $PSScriptRoot 'install.log'),(Join-Path $PSScriptRoot 'compile-native.log'),(Join-Path $env:USERPROFILE 'AppData\LocalLow\Half Games\HalfGrip\Player.log'))){if(Test-Path $f){Copy-Item $f $stage -Force}}
# Include only this mod's own calibration settings, not other plugin configs.
$cfg=Join-Path $p 'BepInEx\config\noivi.halfgripvr.cfg';if(Test-Path $cfg){Copy-Item $cfg $stage -Force}
foreach($f in @('HGVR-eye-clear.png','HGVR-eye-baseline.png','HGVR-eye-menu.png','HGVR-eye-settings.png')){$src=Join-Path $p "BepInEx\plugins\HalfGripVR\$f";if(Test-Path $src){Copy-Item $src $stage -Force}}
Write-Host 'Review logs for private paths/usernames before sharing.'
$zip=Join-Path $PSScriptRoot ('HalfGripVR-logs-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.zip');if(Test-Path (Join-Path $stage '*')){Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force;Write-Host $zip}else{Write-Host 'No logs found'}
