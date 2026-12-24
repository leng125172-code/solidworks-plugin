$ErrorActionPreference='Stop'
cd $PSScriptRoot
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public class W {
 public delegate bool Callback(IntPtr h,IntPtr l);
 [DllImport("user32.dll")] public static extern bool EnumWindows(Callback c,IntPtr l);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
 [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h,StringBuilder sb,int n);
 [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
}
'@
$target=(Get-Content result.json -Raw|ConvertFrom-Json).process
$counts=@{visible=0;disabled=0;dialogs=0;COM=$false}
[void][W]::EnumWindows({param($h,$l)
  $owner=0
  [void][W]::GetWindowThreadProcessId($h,[ref]$owner)
  if($owner -eq $target -and [W]::IsWindowVisible($h)){
   $counts.visible++
   if(![W]::IsWindowEnabled($h)){$counts.disabled++}
   $sb=New-Object Text.StringBuilder 128
   [void][W]::GetClassName($h,$sb,128)
   if($sb.ToString() -eq '#32770'){$counts.dialogs++}
  }
  return $true
},[IntPtr]::Zero)
try {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path 'bin\Release\net48\SWOfflineProbe.dll').Path)
    $probeSession=[SWOffline.CadSession]::new($target)
    $counts.COM=($probeSession.GetProcessID() -eq $target)
    $probeSession.Dispose()
} catch {}
$counts|ConvertTo-Json|Set-Content check.json
