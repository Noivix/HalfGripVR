param([Parameter(Mandatory=$true)][string]$BuildDir,[Parameter(Mandatory=$true)][string]$GameHash)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$stage=Join-Path $root ('release-stage-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Join-Path $stage 'bin')|Out-Null
try{
 $files=[ordered]@{}
 foreach($name in @('HalfGripVR.dll','HalfGripXR.dll')){$src=Join-Path $BuildDir $name;Copy-Item -LiteralPath $src -Destination (Join-Path $stage 'bin');$files[$name]=(Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash}
 @{version='1.0.0';gameSha256=$GameHash;files=$files}|ConvertTo-Json -Depth 4|Set-Content (Join-Path $stage 'bin\manifest.json') -Encoding ASCII
 foreach($name in @('Install.cmd','Install.ps1','ResolveGame.ps1','LaunchVR.cmd','LaunchVR.ps1','RemoveMod.cmd','RemoveMod.ps1','CollectLogs.cmd','CollectLogs.ps1','README_RU.md','README_EN.md','THIRD_PARTY.md','CHANGELOG.md','COMPATIBILITY.md','TEST_REPORT.md')){Copy-Item -LiteralPath (Join-Path $root $name) -Destination $stage}
 $dist=Join-Path $root 'dist';New-Item -ItemType Directory -Force $dist|Out-Null
 $zip=Join-Path $dist 'HalfGripVR_1.0.0_Windows_x64.zip'
 Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
 Write-Host "Binary release created: $zip" -ForegroundColor Green
}finally{if(Test-Path -LiteralPath $stage){Remove-Item -LiteralPath $stage -Recurse -Force}}
