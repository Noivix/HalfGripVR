function Resolve-HGGame {
 $stored=Join-Path $PSScriptRoot 'game-path.txt'
 if(Test-Path -LiteralPath $stored){$p=(Get-Content -LiteralPath $stored -Raw).Trim();if(Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe')){return $p}}
 $steam=(Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
 $libs=@();if($steam){$libs+=($steam -replace '/','\');$vdf=Join-Path $steam 'steamapps\libraryfolders.vdf';if(Test-Path -LiteralPath $vdf){$libs+=@([regex]::Matches((Get-Content -LiteralPath $vdf -Raw),'"path"\s*"([^"]+)"')|ForEach-Object{$_.Groups[1].Value.Replace('\\','\')})}}
 foreach($lib in ($libs|Select-Object -Unique)){foreach($name in @('Half Grip Demo','Half Grip','HalfGrip Demo','HalfGrip')){$p=Join-Path $lib "steamapps\common\$name";if(Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe')){return $p}}}
 $p=(Read-Host 'Full path to folder containing HalfGrip.exe').Trim('"');if(!$p -or !(Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe'))){throw 'Game folder not found'};return (Resolve-Path -LiteralPath $p).Path
}
