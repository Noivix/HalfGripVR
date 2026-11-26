//go:build windows

// Single-file launcher for the Half Grip VR installer. No third-party Go dependencies.
package main

import (
 "archive/zip"
 "bytes"
 "crypto/sha256"
 _ "embed"
 "fmt"
 "io"
 "os"
 "os/exec"
 "path/filepath"
 "strings"
 "syscall"
 "unsafe"
)

//go:embed payload.zip
var payload []byte

var user32 = syscall.NewLazyDLL("user32.dll")
var kernel32 = syscall.NewLazyDLL("kernel32.dll")
var messageBox = user32.NewProc("MessageBoxW")
var createMutex = kernel32.NewProc("CreateMutexW")
var closeHandle = kernel32.NewProc("CloseHandle")

func message(text string, flags uintptr) {
 p,_:=syscall.UTF16PtrFromString(text); t,_:=syscall.UTF16PtrFromString("Half Grip VR | Setup 1.0.0")
 messageBox.Call(0,uintptr(unsafe.Pointer(p)),uintptr(unsafe.Pointer(t)),flags)
}

func run() error {
 name,_:=syscall.UTF16PtrFromString("Local\\Noivi.HalfGripVR.Setup")
 handle,_,err:=createMutex.Call(0,0,uintptr(unsafe.Pointer(name)))
 if handle==0 {return fmt.Errorf("Cannot create installer lock: %v",err)}
 defer closeHandle.Call(handle)
 if err==syscall.Errno(183) {message("The installer is already open.\nУстановщик уже открыт.",0x40);return nil}
 cache,err:=os.UserCacheDir();if err!=nil{return err}
 digest:=sha256.Sum256(payload)
 root:=filepath.Join(cache,"HalfGripVR","Setup-1.0.0-"+fmt.Sprintf("%x",digest[:6]))
 if err=os.MkdirAll(root,0700);err!=nil{return err}
 zr,err:=zip.NewReader(bytes.NewReader(payload),int64(len(payload)));if err!=nil{return err}
 for _,f:=range zr.File {
  name:=filepath.FromSlash(f.Name)
  dest:=filepath.Join(root,name)
  rel,err:=filepath.Rel(root,dest)
  if err!=nil||filepath.IsAbs(name)||rel==".."||strings.HasPrefix(rel,".."+string(filepath.Separator))||strings.Contains(name,":")||f.Mode()&os.ModeSymlink!=0{return fmt.Errorf("Invalid embedded path: %s",f.Name)}
  if f.FileInfo().IsDir(){if err=os.MkdirAll(dest,0700);err!=nil{return err};continue}
  if err=os.MkdirAll(filepath.Dir(dest),0700);err!=nil{return err}
  r,err:=f.Open();if err!=nil{return err}
  data,err:=io.ReadAll(r);r.Close();if err!=nil{return err}
  // Replace only files shipped inside this executable; keep cache, settings and logs.
  if err=os.WriteFile(dest,data,0600);err!=nil{return err}
 }
 shell:=filepath.Join(os.Getenv("SystemRoot"),"System32","WindowsPowerShell","v1.0","powershell.exe")
 if _,err=os.Stat(shell);err!=nil{return fmt.Errorf("Windows PowerShell 5.1 was not found: %w",err)}
 cmd:=exec.Command(shell,"-NoProfile","-STA","-ExecutionPolicy","Bypass","-File",filepath.Join(root,"SetupGUI.ps1"))
 cmd.Dir=root;cmd.SysProcAttr=&syscall.SysProcAttr{HideWindow:true,CreationFlags:0x08000000}
 startupLog,err:=os.Create(filepath.Join(root,"setup-ui.log"));if err!=nil{return err};defer startupLog.Close()
 cmd.Stdout=startupLog;cmd.Stderr=startupLog
 if err=cmd.Run();err!=nil{return fmt.Errorf("Installer window failed: %v\nLog: %s",err,filepath.Join(root,"setup-ui.log"))}
 return nil
}
func main(){if err:=run();err!=nil{message(err.Error(),0x10);os.Exit(1)}}
