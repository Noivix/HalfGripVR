$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$root=$PSScriptRoot
$state=Join-Path $root 'setup-state.json'
$manifest=Get-Content -LiteralPath (Join-Path $root 'bin\manifest.json') -Raw|ConvertFrom-Json
$script:ru=([Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -eq 'ru')
$script:job=$null
$script:savedPath=''
if(Test-Path -LiteralPath $state){try{$s=Get-Content -LiteralPath $state -Raw|ConvertFrom-Json;$script:ru=($s.language -eq 'RU');$script:savedPath=[string]$s.gamePath}catch{}}
function T([string]$en,[string]$ru){if($script:ru){return $ru};return $en}
function Save-State { @{language=$(if($script:ru){'RU'}else{'EN'});gamePath=$path.Text.Trim().Trim('"')}|ConvertTo-Json|Set-Content -LiteralPath $state -Encoding UTF8 }
function Find-Game {
 if($script:savedPath -and (Test-Path -LiteralPath (Join-Path $script:savedPath 'HalfGrip.exe'))){return $script:savedPath}
 $steam=(Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
 $libs=@();if($steam){$libs+=($steam -replace '/','\');$vdf=Join-Path $steam 'steamapps\libraryfolders.vdf';if(Test-Path -LiteralPath $vdf){$libs+=@([regex]::Matches((Get-Content -LiteralPath $vdf -Raw),'"path"\s*"([^"]+)"')|ForEach-Object{$_.Groups[1].Value.Replace('\\','\')})}}
 foreach($lib in ($libs|Select-Object -Unique)){foreach($name in @('Half Grip Demo','Half Grip','HalfGrip Demo','HalfGrip')){$p=Join-Path $lib "steamapps\common\$name";if(Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe')){return $p}}}
 return ''
}
function Is-Installed([string]$p){
 if(!$p){return $false}
 try{foreach($n in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){if(!(Test-Path -LiteralPath (Join-Path $p "BepInEx\plugins\HalfGripVR\$n") -PathType Leaf)){return $false}};return $true}catch{return $false}
}
function Check-Game([bool]$checkVersion=$true){
 $p=$path.Text.Trim().Trim('"')
 if(!$p -or !(Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe') -PathType Leaf)){throw (T 'Select the folder containing HalfGrip.exe.' 'Выберите папку, в которой находится HalfGrip.exe.')}
 $p=(Resolve-Path -LiteralPath $p).Path
 if(Get-Process -Name HalfGrip -ErrorAction SilentlyContinue){throw (T 'Close Half Grip before continuing.' 'Закройте Half Grip перед продолжением.')}
 if($checkVersion){$dll=Join-Path $p 'HalfGrip_Data\Managed\Assembly-CSharp.dll';if(!(Test-Path -LiteralPath $dll -PathType Leaf) -or (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne $manifest.gameSha256){throw (T 'Unsupported game build. This mod supports the tested Half Grip Demo 0.419 build only. No files changed.' 'Несовместимая сборка игры. Поддерживается проверенная демоверсия Half Grip 0.419. Файлы не изменены.')}}
 return $p
}
function Ask([string]$message){return ([Windows.Forms.MessageBox]::Show($form,$message,'Half Grip VR',[Windows.Forms.MessageBoxButtons]::YesNo,[Windows.Forms.MessageBoxIcon]::Question,[Windows.Forms.MessageBoxDefaultButton]::Button2) -eq [Windows.Forms.DialogResult]::Yes)}
function Error-Box([string]$message){[void][Windows.Forms.MessageBox]::Show($form,$message,'Half Grip VR',[Windows.Forms.MessageBoxButtons]::OK,[Windows.Forms.MessageBoxIcon]::Error)}
function Make-Control([string]$type,[int]$x,[int]$y,[int]$w,[int]$h){$c=New-Object "System.Windows.Forms.$type";$c.Location=New-Object Drawing.Point($x,$y);$c.Size=New-Object Drawing.Size($w,$h);$form.Controls.Add($c);return $c}
$form=New-Object Windows.Forms.Form
$form.Text='Half Grip VR | Setup 1.0.0';$form.ClientSize=New-Object Drawing.Size(750,544);$form.StartPosition='CenterScreen';$form.FormBorderStyle='FixedDialog';$form.MaximizeBox=$false;$form.Font=New-Object Drawing.Font('Segoe UI',10);$form.BackColor=[Drawing.Color]::FromArgb(245,247,249);$form.AutoScaleMode='Dpi'
$title=Make-Control Label 22 15 550 44;$title.Font=New-Object Drawing.Font('Segoe UI',23,[Drawing.FontStyle]::Bold);$title.Text='HALF GRIP VR';$title.ForeColor=[Drawing.Color]::FromArgb(28,43,55)
$lang=Make-Control Button 627 22 100 34
$subtitle=Make-Control Label 24 62 700 45
$folderLabel=Make-Control Label 24 113 680 25;$folderLabel.Font=New-Object Drawing.Font('Segoe UI',11,[Drawing.FontStyle]::Bold)
$path=Make-Control TextBox 24 142 583 28
$browse=Make-Control Button 617 138 110 35
$info=Make-Control Label 24 185 700 45;$info.ForeColor=[Drawing.Color]::FromArgb(63,80,95)
$install=Make-Control Button 24 240 339 49;$install.BackColor=[Drawing.Color]::FromArgb(32,99,94);$install.ForeColor=[Drawing.Color]::White;$install.FlatStyle='Flat';$install.Font=New-Object Drawing.Font('Segoe UI',12,[Drawing.FontStyle]::Bold)
$launch=Make-Control Button 375 240 352 49;$launch.Font=New-Object Drawing.Font('Segoe UI',12,[Drawing.FontStyle]::Bold)
$progress=Make-Control ProgressBar 24 302 703 12;$progress.Style='Blocks'
$status=Make-Control Label 24 323 703 26;$status.Font=New-Object Drawing.Font('Segoe UI',10,[Drawing.FontStyle]::Bold)
$log=Make-Control TextBox 24 355 703 120;$log.Multiline=$true;$log.ReadOnly=$true;$log.ScrollBars='Vertical';$log.BackColor=[Drawing.Color]::White;$log.Font=New-Object Drawing.Font('Consolas',9)
$remove=Make-Control Button 24 488 220 35
$logs=Make-Control Button 257 488 215 35
$help=Make-Control Button 485 488 242 35
function Refresh-Buttons {
 $busy=($null -ne $script:job);$present=$false;$exists=$false
 try{$p=$path.Text.Trim().Trim('"');$exists=($p -and (Test-Path -LiteralPath (Join-Path $p 'HalfGrip.exe') -PathType Leaf));$present=Is-Installed $p}catch{}
 $install.Enabled=(!$busy -and $exists);$launch.Enabled=(!$busy -and $present);$remove.Enabled=(!$busy -and $present);$path.Enabled=!$busy;$browse.Enabled=!$busy;$lang.Enabled=!$busy
 if(!$busy){if($present){$status.Text=T 'VR mod detected. Ready to launch or update.' 'VR-мод найден. Можно запустить или обновить.'}elseif($exists){$status.Text=T 'Game found. Ready to install.' 'Игра найдена. Можно установить мод.'}else{$status.Text=T 'Choose the installed game folder.' 'Выберите папку установленной игры.'}}
}
function Update-Language {
 $lang.Text=if($script:ru){'EN'}else{'RU'}
 $subtitle.Text=T 'Unofficial VR modification • 1.0.0 • Windows x64' 'Неофициальная VR-модификация • 1.0.0 • Windows x64'
 $folderLabel.Text=T '1. Game installation folder' '1. Папка установленной игры'
 $browse.Text=T 'Browse…' 'Обзор…';$install.Text=T '2. Install / update mod' '2. Установить / обновить мод';$launch.Text=T '3. Launch VR' '3. Запустить VR'
 $info.Text=T 'Half Grip Demo 0.419 • Connect your headset and select VDXR. Internet is needed for initial dependency downloads.' 'Half Grip Demo 0.419 • Подключите шлем, выберите VDXR. Интернет нужен для первой загрузки зависимостей.'
 $remove.Text=T 'Remove mod' 'Удалить мод';$logs.Text=T 'Installer logs' 'Журнал установки';$help.Text=T 'User guide' 'Инструкция'
 Refresh-Buttons
}
$timer=New-Object Windows.Forms.Timer;$timer.Interval=350
$timer.Add_Tick({
 if($null -eq $script:job){return}
 try{
  $lines=@();foreach($f in @('setup-output.log','setup-errors.log')){$full=Join-Path $root $f;if(Test-Path -LiteralPath $full){$lines+=@(Get-Content -LiteralPath $full -Tail 55 -ErrorAction SilentlyContinue)}}
  $txt=$lines -join "`r`n";if($log.Text -ne $txt){$log.Text=$txt;$log.SelectionStart=$log.TextLength;$log.ScrollToCaret()}
  if($script:job.HasExited){$code=$script:job.ExitCode;$script:job.Dispose();$script:job=$null;$timer.Stop();$progress.Style='Blocks';$progress.Value=0;Refresh-Buttons
    if($code -eq 0 -and (Is-Installed $path.Text.Trim().Trim('"'))){$progress.Value=100;$status.Text=T 'Installed successfully. Press Launch VR.' 'Мод установлен. Нажмите «Запустить VR».';[void][Windows.Forms.MessageBox]::Show($form,(T 'Installation completed. Connect the headset and launch VR.' 'Установка завершена. Подключите шлем и запустите VR.'),'Half Grip VR')}
    else{$status.Text=T 'Installation failed. See the installer log.' 'Установка не удалась. Проверьте журнал.';Error-Box ((T 'Installation failed. Exit code: ' 'Установка не удалась. Код: ')+$code+"`r`n"+(T 'See the log. If access is denied, use a writable Steam library or run setup as administrator.' 'Посмотрите журнал. При отказе в доступе используйте доступную папку Steam или запустите установщик от администратора.'))}
  }
 }catch{$log.AppendText("`r`n"+$_.Exception.Message)}
})
$browse.Add_Click({$d=New-Object Windows.Forms.FolderBrowserDialog;$d.Description=T 'Select folder containing HalfGrip.exe' 'Выберите папку с HalfGrip.exe';$d.ShowNewFolderButton=$false;if(Test-Path -LiteralPath $path.Text -PathType Container){$d.SelectedPath=$path.Text};if($d.ShowDialog($form) -eq [Windows.Forms.DialogResult]::OK){$path.Text=$d.SelectedPath;Save-State};$d.Dispose()})
$path.Add_TextChanged({Refresh-Buttons})
$lang.Add_Click({$script:ru=!$script:ru;Update-Language;Save-State})
$install.Add_Click({
 try{
  $p=Check-Game;$path.Text=$p
  if(!(Ask (T 'Install the VR mod? The installer may download BepInEx 5.4.23.3 and Khronos OpenXR Loader 1.1.47 from their official GitHub releases. Existing mod files and configuration will be backed up.' 'Установить VR-модификацию? При необходимости установщик скачает BepInEx 5.4.23.3 и Khronos OpenXR Loader 1.1.47 из официальных релизов GitHub. Существующие файлы мода и настройки будут сохранены в резервной копии.'))){return}
  Save-State;$log.Clear();$progress.Style='Marquee';$progress.MarqueeAnimationSpeed=25;$status.Text=T 'Installing… please wait.' 'Установка… подождите.'
  # EncodedCommand avoids problems with spaces and apostrophes in folder paths.
  $file=(Join-Path $root 'Install.ps1').Replace("'","''");$q=$p.Replace("'","''")
  $cmd="`$global:LASTEXITCODE=0; `$ErrorActionPreference='Stop'; try { & '$file' -GamePath '$q' -Prebuilt -GuiConsent";if($script:ru){$cmd+=' -RussianDefault'};$cmd+='; exit $LASTEXITCODE } catch { Write-Error $_; exit 1 }'
  $encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($cmd))
  $shell=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
  $script:job=Start-Process -FilePath $shell -ArgumentList @('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-EncodedCommand',$encoded) -WindowStyle Hidden -RedirectStandardOutput (Join-Path $root 'setup-output.log') -RedirectStandardError (Join-Path $root 'setup-errors.log') -PassThru
  Refresh-Buttons;$timer.Start()
 }catch{$progress.Style='Blocks';Refresh-Buttons;Error-Box $_.Exception.Message}
})
$launch.Add_Click({
 try{
  $p=Check-Game
  if(!(Is-Installed $p)){throw (T 'Install the mod first.' 'Сначала установите мод.')}
  foreach($n in @('HalfGripVR.dll','HalfGripXR.dll')){if((Get-FileHash -LiteralPath (Join-Path $p "BepInEx\plugins\HalfGripVR\$n") -Algorithm SHA256).Hash -ne [string]$manifest.files.PSObject.Properties[$n].Value){throw (T 'Different mod version detected. Install or update first.' 'Обнаружена другая версия мода. Сначала установите или обновите мод.')}}
  $runtime=$env:XR_RUNTIME_JSON;if(!$runtime){$runtime=(Get-ItemProperty 'HKLM:\SOFTWARE\Khronos\OpenXR\1' -ErrorAction SilentlyContinue).ActiveRuntime}
  if(!$runtime -or !(Test-Path -LiteralPath $runtime -PathType Leaf)){throw (T 'No active OpenXR Runtime. Connect your headset and select VDXR in Virtual Desktop Streamer.' 'Не найден активный OpenXR Runtime. Подключите шлем и выберите VDXR в Virtual Desktop Streamer.')}
  if($runtime -notmatch 'virtualdesktop|virtual.desktop|vdxr'){if(!(Ask ((T 'VDXR is recommended. The current runtime is experimental or untested. Continue?' 'Рекомендуется VDXR. Текущий Runtime экспериментальный или непроверенный. Продолжить?')+"`r`n"+$runtime))){return}}
  Save-State;Start-Process -FilePath (Join-Path $p 'HalfGrip.exe') -WorkingDirectory $p -ArgumentList '-force-d3d11','-force-gfx-direct','-screen-fullscreen','0';$status.Text=T 'Game launched.' 'Игра запущена.'
 }catch{Error-Box $_.Exception.Message}
})
$remove.Add_Click({
 try{$p=Check-Game $false;if(!(Ask (T 'Remove the three VR mod DLLs? Game saves, configuration and BepInEx will remain.' 'Удалить три DLL VR-мода? Сохранения, настройки и BepInEx останутся.'))){return};$plugin=Join-Path $p 'BepInEx\plugins\HalfGripVR';foreach($n in @('HalfGripVR.dll','HalfGripXR.dll','openxr_loader.dll')){$f=Join-Path $plugin $n;if(Test-Path -LiteralPath $f){Remove-Item -LiteralPath $f -Force}};Refresh-Buttons;$status.Text=T 'VR mod removed. Settings preserved.' 'VR-мод удалён. Настройки сохранены.'}catch{Error-Box $_.Exception.Message}
})
$logs.Add_Click({try{Start-Process -FilePath (Join-Path $env:SystemRoot 'explorer.exe') -ArgumentList ('"'+$root+'"')}catch{Error-Box $_.Exception.Message}})
$help.Add_Click({try{$guide=if($script:ru){'README_RU.md'}else{'README_EN.md'};Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\notepad.exe') -ArgumentList ('"'+(Join-Path $root $guide)+'"')}catch{Error-Box $_.Exception.Message}})
$form.Add_FormClosing({param($sender,$e) if($null -ne $script:job){$e.Cancel=$true;[void][Windows.Forms.MessageBox]::Show($form,(T 'Please wait for installation to finish.' 'Дождитесь окончания установки.'),'Half Grip VR')}else{try{Save-State}catch{}}})
try{$path.Text=Find-Game;Update-Language;[void]$form.ShowDialog()}finally{$timer.Dispose();$form.Dispose()}
